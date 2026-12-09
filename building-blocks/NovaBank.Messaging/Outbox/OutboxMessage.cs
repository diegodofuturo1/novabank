using Microsoft.EntityFrameworkCore;
using NovaBank.Contracts;

namespace NovaBank.Messaging.Outbox;

/// <summary>
/// Uma mensagem esperando para ir ao Kafka.
///
/// O problema que o Outbox resolve ("dual write"): gravar no banco E publicar no Kafka são duas operações
/// em sistemas diferentes, sem transação entre eles. Se o processo cair entre uma e outra, ou o dado existe
/// sem o evento (ninguém fica sabendo da transferência) ou o evento existe sem o dado (fantasma).
///
/// A solução: o evento é gravado como uma LINHA nesta tabela, na MESMA transação do dado de negócio.
/// Ou os dois são gravados, ou nenhum. Depois um processo em background (<see cref="OutboxPublisher{TContext}"/>)
/// lê as linhas pendentes e publica. Se cair no meio, tenta de novo: a garantia é "pelo menos uma vez".
/// </summary>
public sealed class OutboxMessage
{
    private OutboxMessage()
    {
    }

    public Guid Id { get; private init; }

    public string Topic { get; private init; } = string.Empty;

    /// <summary>Chave de partição no Kafka: mensagens com a mesma chave mantêm a ordem.</summary>
    public string Key { get; private init; } = string.Empty;

    public string Type { get; private init; } = string.Empty;

    /// <summary>Envelope serializado em JSON (o que vai no corpo da mensagem).</summary>
    public string Payload { get; private init; } = string.Empty;

    public string? CorrelationId { get; private init; }

    public DateTimeOffset OccurredAt { get; private init; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public int Attempts { get; private set; }

    public string? LastError { get; private set; }

    public static OutboxMessage From<T>(string topic, string key, EventEnvelope<T> envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        return new OutboxMessage
        {
            Id = envelope.Id,
            Topic = topic,
            Key = key,
            Type = envelope.Type,
            Payload = EventSerializer.Serialize(envelope),
            CorrelationId = envelope.CorrelationId,
            OccurredAt = envelope.OccurredAt,
        };
    }

    public void MarkProcessed(DateTimeOffset now) => ProcessedAt = now;

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error.Length > 2000 ? error[..2000] : error;
    }
}

public static class OutboxModelBuilderExtensions
{
    public const string TableName = "outbox_messages";

    /// <summary>Mapeia a tabela do outbox. Chame no OnModelCreating do DbContext do serviço.</summary>
    public static ModelBuilder AddOutbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            // Nomes explícitos: o SQL do publisher (FOR UPDATE SKIP LOCKED) depende deles
            entity.ToTable(TableName);
            entity.HasKey(m => m.Id);
            entity.Property(m => m.Id).HasColumnName("id");
            entity.Property(m => m.Topic).HasColumnName("topic").HasMaxLength(200);
            entity.Property(m => m.Key).HasColumnName("key").HasMaxLength(200);
            entity.Property(m => m.Type).HasColumnName("type").HasMaxLength(200);
            entity.Property(m => m.Payload).HasColumnName("payload").HasColumnType("jsonb");
            entity.Property(m => m.CorrelationId).HasColumnName("correlation_id").HasMaxLength(64);
            entity.Property(m => m.OccurredAt).HasColumnName("occurred_at");
            entity.Property(m => m.ProcessedAt).HasColumnName("processed_at");
            entity.Property(m => m.Attempts).HasColumnName("attempts");
            entity.Property(m => m.LastError).HasColumnName("last_error").HasMaxLength(2000);

            // Índice parcial: só as pendentes. A consulta do publisher fica rápida mesmo com milhões de linhas antigas.
            entity.HasIndex(m => m.OccurredAt)
                .HasDatabaseName("ix_outbox_messages_pending")
                .HasFilter("processed_at IS NULL");
        });
        return modelBuilder;
    }
}
