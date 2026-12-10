using Microsoft.Extensions.Options;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Fraud.Worker.Rules;

namespace NovaBank.Fraud.Tests;

public sealed class FraudRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 30, TimeSpan.Zero);
    private readonly InMemoryCounters _counters = new();
    private readonly IOptions<FraudSettings> _settings = Options.Create(new FraudSettings
    {
        MaxAmountPerTransfer = 5_000m,
        MaxTransfersPerWindow = 3,
        VelocityWindowSeconds = 60,
        DailyLimit = 10_000m,
    });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TransferRequestedV1 Transfer(decimal amount, Guid? source = null) =>
        new(Guid.NewGuid(), source ?? Guid.NewGuid(), Guid.NewGuid(), amount, "BRL", "user-ana", "52998224725");

    private FraudEngine Engine(DateTimeOffset? now = null)
    {
        var clock = new FixedClock(now ?? Now);
        return new FraudEngine([
            new MaxAmountRule(_settings),
            new VelocityRule(_counters, _settings, clock),
            new DailyLimitRule(_counters, _settings, clock),
        ]);
    }

    [Fact]
    public async Task ValorNormal_Aprova()
    {
        (await Engine().EvaluateAsync(Transfer(100), Ct)).Approved.Should().BeTrue();
    }

    [Fact]
    public async Task AcimaDoLimitePorTransferencia_Recusa()
    {
        var verdict = await Engine().EvaluateAsync(Transfer(5_000.01m), Ct);

        verdict.Approved.Should().BeFalse();
        verdict.Code.Should().Be("fraud.amount_above_limit");
        verdict.Reason.Should().Be("O valor ultrapassa o limite de R$ 5.000,00 por transferência.", "formato brasileiro em qualquer servidor");
    }

    [Fact]
    public async Task ExatamenteNoLimite_Aprova()
    {
        (await Engine().EvaluateAsync(Transfer(5_000m), Ct)).Approved.Should().BeTrue();
    }

    [Fact]
    public async Task MuitasTransferenciasNaMesmaJanela_RecusaAQuarta()
    {
        var source = Guid.NewGuid();
        var engine = Engine();

        for (var i = 0; i < 3; i++)
        {
            (await engine.EvaluateAsync(Transfer(10, source), Ct)).Approved.Should().BeTrue();
        }

        var fourth = await engine.EvaluateAsync(Transfer(10, source), Ct);
        fourth.Code.Should().Be("fraud.too_many_transfers");
        fourth.Reason.Should().Be("Muitas transferências em pouco tempo. Aguarde um instante.");
    }

    // Os testes acima usavam um relógio parado. O teste de mutação mostrou que trocar "segundos / janela" por
    // "segundos * janela" passava: com isso cada SEGUNDO viraria uma janela, e a regra nunca dispararia.
    [Fact]
    public async Task Velocidade_TempoPassandoDentroDaMesmaJanela_ContaJunto()
    {
        var source = Guid.NewGuid();

        // Now = 12:00:30; a janela de 60 s vai de 12:00:00 a 12:00:59
        foreach (var offset in new[] { 0, 10, 20 })
        {
            (await Engine(Now.AddSeconds(offset)).EvaluateAsync(Transfer(10, source), Ct)).Approved.Should().BeTrue();
        }

        var fourth = await Engine(Now.AddSeconds(29)).EvaluateAsync(Transfer(10, source), Ct);
        fourth.Code.Should().Be("fraud.too_many_transfers");
    }

    // No Redis, a chave expira sozinha pelo TTL. Se expirasse antes de a janela acabar, a contagem zeraria no meio
    // dela (o teste de mutação trocou "janela * 2" por "janela / 2" e nada percebeu).
    [Fact]
    public async Task Velocidade_ChaveDuraPeloMenosAJanelaInteira()
    {
        await Engine().EvaluateAsync(Transfer(10), Ct);

        _counters.Ttls.Single(t => t.Key.StartsWith("fraud:velocity:", StringComparison.Ordinal)).Value
            .Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task Velocidade_NovaJanelaZeraAContagem()
    {
        var source = Guid.NewGuid();
        for (var i = 0; i < 4; i++)
        {
            await Engine().EvaluateAsync(Transfer(10, source), Ct);
        }

        var nextMinute = await Engine(Now.AddSeconds(60)).EvaluateAsync(Transfer(10, source), Ct);

        nextMinute.Approved.Should().BeTrue();
    }

    [Fact]
    public async Task Velocidade_ContaPorContaDeOrigem()
    {
        var engine = Engine();
        for (var i = 0; i < 3; i++)
        {
            await engine.EvaluateAsync(Transfer(10), Ct); // contas diferentes
        }

        (await engine.EvaluateAsync(Transfer(10), Ct)).Approved.Should().BeTrue();
    }

    [Fact]
    public async Task LimiteDiario_SomaAsTransferenciasERecusaAQueEstoura()
    {
        var source = Guid.NewGuid();
        var engine = Engine();

        (await engine.EvaluateAsync(Transfer(4_000, source), Ct)).Approved.Should().BeTrue();
        (await engine.EvaluateAsync(Transfer(4_000, source), Ct)).Approved.Should().BeTrue();
        var third = await engine.EvaluateAsync(Transfer(4_000, source), Ct);

        third.Code.Should().Be("fraud.daily_limit_exceeded");
        third.Reason.Should().Be("Limite diário de R$ 10.000,00 atingido.");
    }

    // O limite é POR CONTA. Encontrado pelo teste de mutação: com a chave do contador vazia (a mesma para todo
    // mundo), todas as contas dividiriam um único limite, e nenhum teste percebia.
    [Fact]
    public async Task LimiteDiario_ContaPorContaDeOrigem()
    {
        var engine = Engine();
        var first = Guid.NewGuid();
        await engine.EvaluateAsync(Transfer(4_000, first), Ct);
        await engine.EvaluateAsync(Transfer(4_000, first), Ct); // a 1ª conta usou 8.000 dos 10.000

        // Outra conta: 4.000 cabe no limite DELA (somado à 1ª, daria 12.000)
        (await engine.EvaluateAsync(Transfer(4_000, Guid.NewGuid()), Ct)).Approved.Should().BeTrue();
    }

    [Fact]
    public async Task LimiteDiario_DiaSeguinteZeraAContagem()
    {
        var source = Guid.NewGuid();
        await Engine().EvaluateAsync(Transfer(4_000, source), Ct);
        await Engine().EvaluateAsync(Transfer(4_000, source), Ct);

        (await Engine(Now.AddDays(1)).EvaluateAsync(Transfer(4_000, source), Ct)).Approved.Should().BeTrue();
    }

    [Fact]
    public async Task Regras_TransferenciaNula_LancaExcecao()
    {
        var clock = new FixedClock(Now);
        IFraudRule[] rules =
        [
            new MaxAmountRule(_settings),
            new VelocityRule(_counters, _settings, clock),
            new DailyLimitRule(_counters, _settings, clock),
        ];

        foreach (var rule in rules)
        {
            await FluentActions.Awaiting(() => rule.EvaluateAsync(null!, Ct)).Should().ThrowAsync<ArgumentNullException>();
        }
    }

    [Fact]
    public async Task LimiteDiario_RecusaNaoConsomeOLimite()
    {
        var source = Guid.NewGuid();
        var engine = Engine();
        await engine.EvaluateAsync(Transfer(4_000, source), Ct);
        await engine.EvaluateAsync(Transfer(4_000, source), Ct);
        await engine.EvaluateAsync(Transfer(4_000, source), Ct); // recusada: 12.000 > 10.000

        // Sobram 2.000: a recusada foi desfeita do contador.
        // (No minuto seguinte, para a regra de velocidade, de 3 por minuto aqui, não interferir.)
        (await Engine(Now.AddSeconds(60)).EvaluateAsync(Transfer(2_000, source), Ct)).Approved.Should().BeTrue();
    }

    [Fact]
    public async Task OrdemDasRegras_ValorAltoNaoConsomeVelocidade()
    {
        var source = Guid.NewGuid();
        var engine = Engine();
        for (var i = 0; i < 5; i++)
        {
            await engine.EvaluateAsync(Transfer(9_999, source), Ct); // recusadas pela 1ª regra
        }

        (await engine.EvaluateAsync(Transfer(10, source), Ct)).Approved.Should().BeTrue();
    }

    [Fact]
    public void EventIds_MesmaEntradaMesmoId_EntradasDiferentesIdsDiferentes()
    {
        var transferId = Guid.NewGuid();

        var a = EventIds.Derive(transferId, "transfers.approved");
        var b = EventIds.Derive(transferId, "transfers.approved");
        var c = EventIds.Derive(transferId, "transfers.rejected");

        a.Should().Be(b);
        a.Should().NotBe(c);
        a.Version.Should().Be(5);
    }

    private sealed class InMemoryCounters : IFraudCounters
    {
        private readonly Dictionary<string, long> _values = [];

        /// <summary>A validade pedida para cada chave (no Redis, ela faz a contagem zerar sozinha).</summary>
        public Dictionary<string, TimeSpan> Ttls { get; } = [];

        public Task<long> IncrementAsync(string key, long by, TimeSpan ttl, CancellationToken cancellationToken)
        {
            Ttls.TryAdd(key, ttl);
            _values[key] = _values.GetValueOrDefault(key) + by;
            return Task.FromResult(_values[key]);
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
