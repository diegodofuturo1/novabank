using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Infrastructure.Persistence;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging.Outbox;

namespace NovaBank.Accounts.Infrastructure.Messaging;

/// <summary>
/// Grava o desfecho da transferência no outbox (mesma transação dos saldos). O id do evento é DETERMINÍSTICO:
/// se esta mensagem for processada de novo e publicada duas vezes, as cópias terão o mesmo id
/// e o Inbox da Transfers descarta a segunda.
/// </summary>
internal sealed class TransferOutcomePublisher(AccountsDbContext db, TimeProvider clock) : ITransferOutcomePublisher
{
    public void Completed(TransferExecution transfer)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        Add(transfer, TransferCompletedV1.EventType, TransferCompletedV1.Version, new TransferCompletedV1(
            transfer.TransferId,
            transfer.SourceAccountId,
            transfer.DestinationAccountId,
            transfer.Amount,
            transfer.Currency,
            transfer.RequestedBy));
    }

    public void Rejected(TransferExecution transfer, string reasonCode, string reason)
    {
        ArgumentNullException.ThrowIfNull(transfer);
        Add(transfer, TransferRejectedV1.EventType, TransferRejectedV1.Version, new TransferRejectedV1(
            transfer.TransferId,
            transfer.SourceAccountId,
            transfer.DestinationAccountId,
            transfer.Amount,
            transfer.Currency,
            transfer.RequestedBy,
            RejectionStages.Accounts,
            reasonCode,
            reason));
    }

    private void Add<T>(TransferExecution transfer, string type, int version, T data) =>
        db.OutboxMessages.Add(OutboxMessage.From(
            topic: type,
            key: transfer.SourceAccountId.ToString(),
            new EventEnvelope<T>(EventIds.Derive(transfer.TransferId, type), type, version, clock.GetUtcNow(), transfer.CorrelationId, data)));
}
