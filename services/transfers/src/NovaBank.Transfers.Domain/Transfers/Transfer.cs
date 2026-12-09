using NovaBank.SharedKernel.Domain;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Transfers.Domain.Transfers;

public enum TransferStatus
{
    /// <summary>Pedido aceito e publicado. A saga (Fase 4.2) decide o resultado.</summary>
    Requested = 0,
    Completed = 1,
    Rejected = 2,
}

/// <summary>
/// Agregado Transferência. Nasce como <see cref="TransferStatus.Requested"/>: a API só REGISTRA o pedido
/// e responde 202 Accepted. Débito, crédito e antifraude acontecem depois, de forma assíncrona, nos serviços
/// que consomem o evento <see cref="TransferRequested"/>. Assim a Transfers API não precisa chamar a Accounts
/// de forma síncrona (sem acoplamento temporal: se a Accounts estiver fora, o pedido não se perde).
/// </summary>
public sealed class Transfer : AggregateRoot<Guid>
{
    public const string DefaultCurrency = "BRL";
    public const int IdempotencyKeyMaxLength = 100;

    private Transfer(Guid id)
        : base(id)
    {
    }

    public Guid SourceAccountId { get; private set; }

    public Guid DestinationAccountId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; } = DefaultCurrency;

    public TransferStatus Status { get; private set; }

    /// <summary>"sub" do token de quem pediu.</summary>
    public string RequestedBy { get; private set; } = string.Empty;

    /// <summary>CPF de quem pediu: a Accounts confere se é o titular da conta de origem.</summary>
    public string RequesterCpf { get; private set; } = string.Empty;

    /// <summary>Chave enviada pelo cliente. Única por usuário: a mesma chave nunca cria duas transferências.</summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; private set; }

    public static Result<Transfer> Request(
        Guid sourceAccountId,
        Guid destinationAccountId,
        decimal amount,
        string requestedBy,
        string requesterCpf,
        string idempotencyKey,
        DateTimeOffset now)
    {
        if (sourceAccountId == Guid.Empty || destinationAccountId == Guid.Empty)
        {
            return TransferErrors.AccountRequired;
        }

        if (sourceAccountId == destinationAccountId)
        {
            return TransferErrors.SameAccount;
        }

        if (amount <= 0 || decimal.Round(amount, 2) != amount)
        {
            return TransferErrors.InvalidAmount;
        }

        var transfer = new Transfer(Guid.CreateVersion7())
        {
            SourceAccountId = sourceAccountId,
            DestinationAccountId = destinationAccountId,
            Amount = amount,
            Status = TransferStatus.Requested,
            RequestedBy = requestedBy,
            RequesterCpf = requesterCpf,
            IdempotencyKey = idempotencyKey,
            RequestedAt = now,
        };

        transfer.Raise(new TransferRequested(
            transfer.Id, sourceAccountId, destinationAccountId, amount, transfer.Currency, requestedBy, requesterCpf, now));
        return transfer;
    }

    /// <summary>Mesmo pedido? Usado para detectar a mesma chave de idempotência com dados diferentes.</summary>
    public bool IsSameRequestAs(Guid sourceAccountId, Guid destinationAccountId, decimal amount) =>
        SourceAccountId == sourceAccountId && DestinationAccountId == destinationAccountId && Amount == amount;
}

/// <summary>Evento de domínio: vira o evento de integração transfers.requested (via outbox).</summary>
public sealed record TransferRequested(
    Guid TransferId,
    Guid SourceAccountId,
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    string RequestedBy,
    string RequesterCpf,
    DateTimeOffset OccurredAt) : DomainEvent(OccurredAt);

public static class TransferErrors
{
    public static readonly Error AccountRequired =
        Error.Validation("transfer.account_required", "Informe a conta de origem e a de destino.");

    public static readonly Error SameAccount =
        Error.Validation("transfer.same_account", "A conta de destino deve ser diferente da conta de origem.");

    public static readonly Error InvalidAmount =
        Error.Validation("transfer.invalid_amount", "O valor deve ser positivo e ter no máximo 2 casas decimais.");

    public static readonly Error RequesterWithoutCpf =
        Error.Forbidden("transfer.requester_without_cpf", "Seu usuário não tem CPF cadastrado para transferir.");

    public static readonly Error IdempotencyKeyReused =
        Error.BusinessRule("idempotency.key_reused", "Esta Idempotency-Key já foi usada com outros dados.");

    public static Error NotFound(Guid id) =>
        Error.NotFound("transfer.not_found", $"Transferência '{id}' não encontrada.");
}
