using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging.Outbox;
using NovaBank.SharedKernel.Domain;
using NovaBank.Transfers.Domain.Transfers;

namespace NovaBank.Transfers.Infrastructure.Messaging;

/// <summary>
/// Traduz eventos de DOMÍNIO (internos, podem mudar à vontade) em eventos de INTEGRAÇÃO
/// (contrato público e versionado, em NovaBank.Contracts). Separar os dois deixa o domínio evoluir
/// sem quebrar os consumidores.
/// </summary>
public static class TransferEventMapper
{
    public static OutboxMessage ToOutbox(IDomainEvent domainEvent, string? correlationId) => domainEvent switch
    {
        TransferRequested e => OutboxMessage.From(
            Topics.TransfersRequested,
            key: e.SourceAccountId.ToString(), // mesma conta de origem → mesma partição → ordem garantida
            new EventEnvelope<TransferRequestedV1>(
                e.EventId,
                TransferRequestedV1.EventType,
                TransferRequestedV1.Version,
                e.OccurredAt,
                correlationId,
                new TransferRequestedV1(
                    e.TransferId,
                    e.SourceAccountId,
                    e.DestinationAccountId,
                    e.Amount,
                    e.Currency,
                    e.RequestedBy,
                    e.RequesterCpf))),

        _ => throw new NotSupportedException($"Evento de domínio sem mapeamento para integração: {domainEvent.GetType().Name}"),
    };
}
