using Microsoft.Extensions.Logging;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Fraud.Worker.Rules;
using NovaBank.Messaging.Kafka;

namespace NovaBank.Fraud.Worker.Messaging;

/// <summary>
/// Primeiro passo da saga: transfers.requested → (regras) → transfers.approved ou transfers.rejected.
///
/// Sem banco, sem outbox: publica direto no Kafka e só DEPOIS o consumidor avança o offset.
/// Se cair entre publicar e avançar, a mensagem volta; a decisão guardada é repetida e o evento republicado
/// tem o MESMO id (determinístico), que o Inbox do próximo serviço descarta.
///
/// Redis fora do ar = exceção = nova tentativa (e dead letter, se persistir). Aqui é <b>fail-closed</b>:
/// aprovar sem checar fraude seria pior do que atrasar a transferência.
/// </summary>
internal sealed partial class FraudCheckConsumer(
    FraudEngine engine,
    IFraudDecisionStore decisions,
    IMessageProducer producer,
    TimeProvider clock,
    ILogger<FraudCheckConsumer> logger) : IIntegrationEventConsumer<TransferRequestedV1>
{
    public async Task HandleAsync(EventEnvelope<TransferRequestedV1> envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var transfer = envelope.Data;

        var verdict = await decisions.GetAsync(transfer.TransferId, cancellationToken);
        if (verdict is null)
        {
            verdict = await engine.EvaluateAsync(transfer, cancellationToken);
            await decisions.SaveAsync(transfer.TransferId, verdict, cancellationToken);
        }

        var key = transfer.SourceAccountId.ToString();
        if (verdict.Approved)
        {
            await producer.ProduceEventAsync(Topics.TransfersApproved, key, Envelope(envelope, TransferApprovedV1.EventType,
                TransferApprovedV1.Version, new TransferApprovedV1(
                    transfer.TransferId,
                    transfer.SourceAccountId,
                    transfer.DestinationAccountId,
                    transfer.Amount,
                    transfer.Currency,
                    transfer.RequestedBy,
                    transfer.RequesterCpf)), cancellationToken);
            LogApproved(transfer.TransferId);
        }
        else
        {
            await producer.ProduceEventAsync(Topics.TransfersRejected, key, Envelope(envelope, TransferRejectedV1.EventType,
                TransferRejectedV1.Version, new TransferRejectedV1(
                    transfer.TransferId,
                    transfer.SourceAccountId,
                    transfer.DestinationAccountId,
                    transfer.Amount,
                    transfer.Currency,
                    transfer.RequestedBy,
                    RejectionStages.Fraud,
                    verdict.Code!,
                    verdict.Reason!)), cancellationToken);
            LogRejected(transfer.TransferId, verdict.Code!);
        }
    }

    private EventEnvelope<T> Envelope<T>(EventEnvelope<TransferRequestedV1> cause, string type, int version, T data) =>
        new(EventIds.Derive(cause.Data.TransferId, type), type, version, clock.GetUtcNow(), cause.CorrelationId, data);

    [LoggerMessage(Level = LogLevel.Information, Message = "Transferência {TransferId} aprovada pelo antifraude")]
    private partial void LogApproved(Guid transferId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Transferência {TransferId} recusada pelo antifraude: {Code}")]
    private partial void LogRejected(Guid transferId, string code);
}
