using MediatR;
using Microsoft.Extensions.Logging;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Application.Accounts.ExecuteTransfer;
using NovaBank.Accounts.Infrastructure.Persistence;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging.Inbox;
using NovaBank.Messaging.Kafka;

namespace NovaBank.Accounts.Infrastructure.Messaging;

/// <summary>
/// Adaptador de entrada (como um endpoint HTTP, só que para o Kafka): traduz o evento em comando.
/// O Inbox fica aqui, na borda: a Application não precisa saber que mensagens podem repetir.
/// </summary>
internal sealed partial class TransferApprovedConsumer(
    AccountsDbContext db,
    ISender sender,
    TimeProvider clock,
    ILogger<TransferApprovedConsumer> logger) : IIntegrationEventConsumer<TransferApprovedV1>
{
    public const string Name = "accounts.execute-transfer";

    public async Task HandleAsync(EventEnvelope<TransferApprovedV1> envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        // Registra no inbox: só é gravado no SaveChanges do handler, junto com os saldos e o outbox
        if (!await db.TryRegisterInboxAsync(envelope.Id, Name, clock.GetUtcNow(), cancellationToken))
        {
            LogDuplicate(envelope.Id, envelope.Data.TransferId);
            return;
        }

        var data = envelope.Data;
        var result = await sender.Send(new ExecuteTransferCommand(new TransferExecution(
            data.TransferId,
            data.SourceAccountId,
            data.DestinationAccountId,
            data.Amount,
            data.Currency,
            data.RequestedBy,
            data.RequesterCpf,
            envelope.CorrelationId)), cancellationToken);

        LogOutcome(data.TransferId, result.Value.Completed, result.Value.ReasonCode);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Mensagem {MessageId} já processada (transferência {TransferId}): ignorada")]
    private partial void LogDuplicate(Guid messageId, Guid transferId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Transferência {TransferId} executada: concluída={Completed}, motivo={ReasonCode}")]
    private partial void LogOutcome(Guid transferId, bool completed, string? reasonCode);
}
