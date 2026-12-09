using Microsoft.Extensions.Options;
using NovaBank.Contracts.Events;

namespace NovaBank.Fraud.Worker.Rules;

/// <summary>Seção "Fraud" do appsettings: os limites das regras.</summary>
public sealed class FraudSettings
{
    public const string SectionName = "Fraud";

    /// <summary>Valor máximo de UMA transferência.</summary>
    public decimal MaxAmountPerTransfer { get; set; } = 5_000m;

    /// <summary>Quantas transferências uma conta pode pedir dentro da janela de tempo.</summary>
    public int MaxTransfersPerWindow { get; set; } = 5;

    public int VelocityWindowSeconds { get; set; } = 60;

    /// <summary>Soma máxima transferida por conta num dia (UTC).</summary>
    public decimal DailyLimit { get; set; } = 20_000m;
}

/// <summary>Resultado de uma regra: passa, ou recusa com um motivo.</summary>
public sealed record FraudVerdict(bool Approved, string? Code = null, string? Reason = null)
{
    public static readonly FraudVerdict Pass = new(true);

    public static FraudVerdict Reject(string code, string reason) => new(false, code, reason);

    /// <summary>
    /// "R$ 5.000,00" sem depender da cultura do servidor: a imagem chiseled roda sem dados de cultura
    /// (globalization invariant) e "{valor:N2}" sairia "5,000.00" no container e "5.000,00" no Windows.
    /// </summary>
    public static string Brl(decimal amount) =>
        "R$ " + amount.ToString("N2", new System.Globalization.NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "." });
}

/// <summary>
/// Padrão <b>Strategy</b>: cada regra é uma classe com a mesma interface. Uma regra nova é uma classe nova,
/// registrada na DI, sem alterar o motor (o "O" do SOLID: aberto para extensão, fechado para modificação).
/// </summary>
public interface IFraudRule
{
    Task<FraudVerdict> EvaluateAsync(TransferRequestedV1 transfer, CancellationToken cancellationToken);
}

/// <summary>Contadores com expiração (Redis em produção, memória nos testes de unidade).</summary>
public interface IFraudCounters
{
    /// <summary>Soma <paramref name="by"/> ao contador e devolve o novo total. Cria com a validade informada.</summary>
    Task<long> IncrementAsync(string key, long by, TimeSpan ttl, CancellationToken cancellationToken);
}

/// <summary>Regra sem estado: valor acima do limite por transferência.</summary>
public sealed class MaxAmountRule(IOptions<FraudSettings> settings) : IFraudRule
{
    public Task<FraudVerdict> EvaluateAsync(TransferRequestedV1 transfer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        var limit = settings.Value.MaxAmountPerTransfer;
        return Task.FromResult(transfer.Amount > limit
            ? FraudVerdict.Reject("fraud.amount_above_limit", $"O valor ultrapassa o limite de {FraudVerdict.Brl(limit)} por transferência.")
            : FraudVerdict.Pass);
    }
}

/// <summary>
/// Velocidade: muitas transferências da mesma conta em pouco tempo é um sinal clássico de conta invadida.
/// Janela FIXA: a chave inclui o número da janela (ex.: minuto 29.000.123), e expira sozinha.
/// Conta TENTATIVAS: um golpista testando várias vezes também é bloqueado.
/// </summary>
public sealed class VelocityRule(IFraudCounters counters, IOptions<FraudSettings> settings, TimeProvider clock) : IFraudRule
{
    public async Task<FraudVerdict> EvaluateAsync(TransferRequestedV1 transfer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        var window = settings.Value.VelocityWindowSeconds;
        var windowIndex = clock.GetUtcNow().ToUnixTimeSeconds() / window;
        var count = await counters.IncrementAsync(
            $"fraud:velocity:{transfer.SourceAccountId}:{windowIndex}", 1, TimeSpan.FromSeconds(window * 2), cancellationToken);

        return count > settings.Value.MaxTransfersPerWindow
            ? FraudVerdict.Reject("fraud.too_many_transfers", "Muitas transferências em pouco tempo. Aguarde um instante.")
            : FraudVerdict.Pass;
    }
}

/// <summary>
/// Limite diário por conta. Soma em CENTAVOS (inteiro: o INCRBY do Redis é atômico e não tem erro de arredondamento).
/// Se estourar, desfaz a soma: uma transferência recusada não consome o limite.
/// </summary>
public sealed class DailyLimitRule(IFraudCounters counters, IOptions<FraudSettings> settings, TimeProvider clock) : IFraudRule
{
    public async Task<FraudVerdict> EvaluateAsync(TransferRequestedV1 transfer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        var key = $"fraud:daily:{transfer.SourceAccountId}:{clock.GetUtcNow():yyyyMMdd}";
        var cents = (long)(transfer.Amount * 100);
        var total = await counters.IncrementAsync(key, cents, TimeSpan.FromDays(2), cancellationToken);

        if (total <= (long)(settings.Value.DailyLimit * 100))
        {
            return FraudVerdict.Pass;
        }

        await counters.IncrementAsync(key, -cents, TimeSpan.FromDays(2), cancellationToken);
        return FraudVerdict.Reject("fraud.daily_limit_exceeded", $"Limite diário de {FraudVerdict.Brl(settings.Value.DailyLimit)} atingido.");
    }
}

/// <summary>
/// Motor: aplica as regras NA ORDEM de registro e para na primeira recusa.
/// A ordem importa: regras sem estado primeiro (baratas), e o limite diário por último, para só
/// consumir o limite quando todas as outras já aprovaram.
/// </summary>
public sealed class FraudEngine(IEnumerable<IFraudRule> rules)
{
    public async Task<FraudVerdict> EvaluateAsync(TransferRequestedV1 transfer, CancellationToken cancellationToken)
    {
        foreach (var rule in rules)
        {
            var verdict = await rule.EvaluateAsync(transfer, cancellationToken);
            if (!verdict.Approved)
            {
                return verdict;
            }
        }

        return FraudVerdict.Pass;
    }
}
