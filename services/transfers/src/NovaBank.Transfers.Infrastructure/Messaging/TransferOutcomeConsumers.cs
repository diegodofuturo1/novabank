using Microsoft.Extensions.Logging;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging.Inbox;
using NovaBank.Messaging.Kafka;
using NovaBank.Transfers.Application.Transfers;
using NovaBank.Transfers.Infrastructure.Persistence;

namespace NovaBank.Transfers.Infrastructure.Messaging;

/// <summary>Fim feliz da saga: a Accounts moveu o dinheiro.</summary>
internal sealed partial class TransferCompletedConsumer(
    TransfersDbContext db, ApplyTransferOutcomeHandler handler, TimeProvider clock, ILogger<TransferCompletedConsumer> logger)
    : IIntegrationEventConsumer<TransferCompletedV1>
{
    public const string Name = "transfers.apply-completed";

    public async Task HandleAsync(EventEnvelope<TransferCompletedV1> envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (!await db.TryRegisterInboxAsync(envelope.Id, Name, clock.GetUtcNow(), cancellationToken))
        {
            return; // repetida: já aplicada
        }

        await handler.HandleAsync(TransferOutcome.Success(envelope.Data.TransferId), cancellationToken);
        LogCompleted(envelope.Data.TransferId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Transferência {TransferId} concluída")]
    private partial void LogCompleted(Guid transferId);
}

/// <summary>A saga recusou (antifraude ou Accounts).</summary>
internal sealed partial class TransferRejectedConsumer(
    TransfersDbContext db, ApplyTransferOutcomeHandler handler, TimeProvider clock, ILogger<TransferRejectedConsumer> logger)
    : IIntegrationEventConsumer<TransferRejectedV1>
{
    public const string Name = "transfers.apply-rejected";

    public async Task HandleAsync(EventEnvelope<TransferRejectedV1> envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        if (!await db.TryRegisterInboxAsync(envelope.Id, Name, clock.GetUtcNow(), cancellationToken))
        {
            return;
        }

        var data = envelope.Data;
        await handler.HandleAsync(TransferOutcome.Rejection(data.TransferId, data.Stage, data.ReasonCode, data.Reason), cancellationToken);
        LogRejected(data.TransferId, data.Stage, data.ReasonCode);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Transferência {TransferId} recusada por {Stage}: {ReasonCode}")]
    private partial void LogRejected(Guid transferId, string stage, string reasonCode);
}
