using NovaBank.Accounts.Domain.Common;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Domain.Accounts;

/// <summary>
/// Domain service: uma regra que envolve DOIS agregados (origem e destino) não cabe em nenhum deles sozinho.
///
/// Valida TUDO antes de alterar qualquer saldo. Se validasse e alterasse um de cada vez (debita a origem,
/// depois descobre que o destino está bloqueado), sobraria em memória uma conta já debitada, e qualquer
/// SaveChanges posterior gravaria esse débito "órfão". Aqui é tudo ou nada.
///
/// As duas contas vivem no mesmo banco, então débito e crédito vão na MESMA transação: a saga não precisa
/// de compensação para desfazer um débito sem crédito, porque esse estado intermediário nunca existe.
/// </summary>
public static class FundsTransfer
{
    public static Result Execute(Account source, Account destination, Money amount, Guid transferId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);

        if (source.Id == destination.Id)
        {
            return Result.Failure(TransferExecutionErrors.SameAccount);
        }

        if (source.Status != AccountStatus.Active)
        {
            return Result.Failure(AccountErrors.NotActive);
        }

        if (destination.Status != AccountStatus.Active)
        {
            return Result.Failure(TransferExecutionErrors.DestinationNotActive);
        }

        if (source.Balance.IsLessThan(amount))
        {
            return Result.Failure(AccountErrors.InsufficientFunds);
        }

        source.DebitTransfer(amount, transferId, destination, now);
        destination.CreditTransfer(amount, transferId, source, now);
        return Result.Success();
    }
}

/// <summary>Motivos de recusa de uma transferência na Accounts (viram o reasonCode do evento transfers.rejected).</summary>
// Stryker disable String : campos static readonly são inicializados uma vez por processo, antes de o mutante
// ser ativado (o Stryker não consegue testá-los). Os códigos e mensagens ficam protegidos pelo ErrorCatalogTests.
public static class TransferExecutionErrors
{
    public static readonly Error SourceNotFound =
        Error.NotFound("transfer.source_not_found", "A conta de origem não existe.");

    public static readonly Error DestinationNotFound =
        Error.NotFound("transfer.destination_not_found", "A conta de destino não existe.");

    public static readonly Error NotAccountHolder =
        Error.Forbidden("transfer.not_account_holder", "Você não é o titular da conta de origem.");

    public static readonly Error DestinationNotActive =
        Error.BusinessRule("transfer.destination_not_active", "A conta de destino não está ativa.");

    public static readonly Error SameAccount =
        Error.Validation("transfer.same_account", "A conta de destino deve ser diferente da conta de origem.");

    public static readonly Error InvalidAmount =
        Error.Validation("transfer.invalid_amount", "Valor de transferência inválido.");
}
