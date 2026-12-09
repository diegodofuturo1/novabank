using System.Text.Json.Serialization;
using FluentValidation;
using NovaBank.SharedKernel.Results;
using NovaBank.Transfers.Application.Abstractions;
using NovaBank.Transfers.Domain.Transfers;

namespace NovaBank.Transfers.Application.Transfers;

public sealed record TransferResponse(
    Guid Id,
    Guid SourceAccountId,
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    [property: JsonConverter(typeof(JsonStringEnumConverter<TransferStatus>))] TransferStatus Status,
    DateTimeOffset RequestedAt,
    DateTimeOffset? ProcessedAt,
    string? RejectionCode,
    string? RejectionReason)
{
    public static TransferResponse From(Transfer transfer) => new(
        transfer.Id,
        transfer.SourceAccountId,
        transfer.DestinationAccountId,
        transfer.Amount,
        transfer.Currency,
        transfer.Status,
        transfer.RequestedAt,
        transfer.ProcessedAt,
        transfer.RejectionCode,
        transfer.RejectionReason);
}

// ------------------------------------------------------------------ Pedir transferência

public sealed record RequestTransferCommand(
    Guid SourceAccountId, Guid DestinationAccountId, decimal Amount, string IdempotencyKey);

public sealed class RequestTransferValidator : AbstractValidator<RequestTransferCommand>
{
    public RequestTransferValidator()
    {
        RuleFor(x => x.SourceAccountId).NotEmpty();
        RuleFor(x => x.DestinationAccountId).NotEmpty().NotEqual(x => x.SourceAccountId)
            .WithMessage("A conta de destino deve ser diferente da conta de origem.");
        RuleFor(x => x.Amount).GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(Transfer.IdempotencyKeyMaxLength);
    }
}

/// <summary>
/// Registra o pedido e o evento numa única transação (outbox). Não chama nenhum outro serviço.
/// Idempotente também no banco: se a chave já existe para este usuário, devolve a transferência existente.
/// </summary>
public sealed class RequestTransferHandler(
    ITransferRepository transfers,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IValidator<RequestTransferCommand> validator,
    TimeProvider clock)
{
    public async Task<Result<TransferResponse>> HandleAsync(RequestTransferCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        await validator.ValidateAndThrowAsync(command, cancellationToken);

        if (currentUser.UserId is null || currentUser.Cpf is null)
        {
            return TransferErrors.RequesterWithoutCpf;
        }

        // Segunda linha de defesa da idempotência (a primeira é o Redis, na API): o banco sabe a verdade
        var existing = await transfers.FindByIdempotencyKeyAsync(currentUser.UserId, command.IdempotencyKey, cancellationToken);
        if (existing is not null)
        {
            return existing.IsSameRequestAs(command.SourceAccountId, command.DestinationAccountId, command.Amount)
                ? TransferResponse.From(existing)
                : TransferErrors.IdempotencyKeyReused;
        }

        var transfer = Transfer.Request(
            command.SourceAccountId,
            command.DestinationAccountId,
            command.Amount,
            currentUser.UserId,
            currentUser.Cpf,
            command.IdempotencyKey,
            clock.GetUtcNow());
        if (transfer.IsFailure)
        {
            return transfer.Error;
        }

        transfers.Add(transfer.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken); // transferência + evento no outbox, juntos
        return TransferResponse.From(transfer.Value);
    }
}

// ------------------------------------------------------------------ Consultar

/// <summary>Só quem pediu (ou um admin) enxerga a transferência. Para os demais: 404.</summary>
public sealed class GetTransferHandler(ITransferRepository transfers, ICurrentUser currentUser)
{
    public async Task<Result<TransferResponse>> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var transfer = await transfers.GetByIdAsync(id, cancellationToken);
        var visible = transfer is not null && (currentUser.IsAdmin || transfer.RequestedBy == currentUser.UserId);
        return visible ? TransferResponse.From(transfer!) : TransferErrors.NotFound(id);
    }
}

// ------------------------------------------------------------------ Desfecho da saga

/// <summary>O que a saga decidiu (vem dos eventos transfers.completed e transfers.rejected).</summary>
public sealed record TransferOutcome(Guid TransferId, bool Completed, string? Stage = null, string? Code = null, string? Reason = null)
{
    public static TransferOutcome Success(Guid transferId) => new(transferId, true);

    public static TransferOutcome Rejection(Guid transferId, string stage, string code, string reason) =>
        new(transferId, false, stage, code, reason);
}

/// <summary>
/// Último passo da saga: grava o status final. Erros aqui são TÉCNICOS (transferência inexistente, transição
/// contraditória) e viram exceção: o consumidor tenta de novo e, persistindo, manda ao dead letter para análise.
/// </summary>
public sealed class ApplyTransferOutcomeHandler(ITransferRepository transfers, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public async Task HandleAsync(TransferOutcome outcome, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        var transfer = await transfers.GetByIdAsync(outcome.TransferId, cancellationToken)
            ?? throw new InvalidOperationException(TransferErrors.NotFound(outcome.TransferId).Message);

        var now = clock.GetUtcNow();
        var result = outcome.Completed
            ? transfer.Complete(now)
            : transfer.Reject(outcome.Stage!, outcome.Code!, outcome.Reason!, now);
        if (result.IsFailure)
        {
            throw new InvalidOperationException(result.Error.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
