using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging.Kafka;
using NovaBank.Notifications.Api.Delivery;
using NovaBank.Notifications.Api.Domain;
using NovaBank.Notifications.Api.Persistence;
using NovaBank.Notifications.Api.Rabbit;

namespace NovaBank.Notifications.Api.Dispatching;

/// <summary>
/// Dispatcher: transforma um EVENTO (fato, Kafka) em COMANDOS (tarefas, RabbitMQ).
///
/// Por que dois brokers? O Kafka é o "jornal" do sistema: guarda os fatos em ordem e cada serviço lê no seu
/// ritmo. O RabbitMQ é a "fila de tarefas": cada comando é um trabalho independente, com retry por mensagem,
/// DLQ e workers competindo. Mandar um e-mail que falhou de novo daqui a 30s, sem travar os outros,
/// é natural no RabbitMQ e desajeitado no Kafka (ADR-0003).
///
/// Garantia sem outbox: o offset do Kafka só avança DEPOIS que os comandos foram confirmados pelo RabbitMQ.
/// Se algo falhar no meio, o evento é lido de novo; a notificação tem id determinístico (não duplica) e os
/// comandos são reenviados. Os workers aguentam repetição (o e-mail confere se já saiu).
/// </summary>
public sealed class NotificationDispatcher(NotificationsDbContext db, ICommandBus bus, TimeProvider clock)
{
    public async Task DispatchAsync(
        Guid notificationId, string userId, string kind, string title, string message, Guid? transferId,
        string? correlationId, CancellationToken cancellationToken)
    {
        if (!await db.Notifications.AnyAsync(n => n.Id == notificationId, cancellationToken))
        {
            db.Notifications.Add(Notification.Create(notificationId, userId, kind, title, message, transferId, clock.GetUtcNow()));
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Outra cópia do mesmo evento gravou primeiro: segue para (re)enviar os comandos
            }
        }

        var id = notificationId.ToString();
        await bus.SendAsync(RabbitTopology.PushRoutingKey, new PushNotificationCommand(notificationId), $"{id}:push", correlationId, cancellationToken);
        await bus.SendAsync(RabbitTopology.EmailRoutingKey, new SendEmailCommand(notificationId), $"{id}:email", correlationId, cancellationToken);
    }

    /// <summary>"R$ 1.234,56" sem depender da cultura do servidor (a imagem chiseled não tem dados de cultura).</summary>
    internal static string Brl(decimal amount) =>
        "R$ " + amount.ToString("N2", new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "." });
}

/// <summary>Transferência concluída → avisa quem pediu.</summary>
internal sealed class TransferCompletedNotifier(NotificationDispatcher dispatcher) : IIntegrationEventConsumer<TransferCompletedV1>
{
    public const string ConsumerGroup = "notifications-transfer-completed";

    public Task HandleAsync(EventEnvelope<TransferCompletedV1> envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var t = envelope.Data;
        return dispatcher.DispatchAsync(
            EventIds.Derive(t.TransferId, "notifications." + NotificationKinds.TransferCompleted),
            t.RequestedBy,
            NotificationKinds.TransferCompleted,
            "Transferência concluída",
            $"Sua transferência de {NotificationDispatcher.Brl(t.Amount)} foi concluída.",
            t.TransferId,
            envelope.CorrelationId,
            cancellationToken);
    }
}

/// <summary>Transferência recusada → avisa quem pediu, com o motivo.</summary>
internal sealed class TransferRejectedNotifier(NotificationDispatcher dispatcher) : IIntegrationEventConsumer<TransferRejectedV1>
{
    public const string ConsumerGroup = "notifications-transfer-rejected";

    public Task HandleAsync(EventEnvelope<TransferRejectedV1> envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        var t = envelope.Data;
        return dispatcher.DispatchAsync(
            EventIds.Derive(t.TransferId, "notifications." + NotificationKinds.TransferRejected),
            t.RequestedBy,
            NotificationKinds.TransferRejected,
            "Transferência recusada",
            $"Sua transferência de {NotificationDispatcher.Brl(t.Amount)} foi recusada: {t.Reason}",
            t.TransferId,
            envelope.CorrelationId,
            cancellationToken);
    }
}
