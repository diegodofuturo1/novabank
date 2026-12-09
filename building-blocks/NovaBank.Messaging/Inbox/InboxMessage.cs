using Microsoft.EntityFrameworkCore;

namespace NovaBank.Messaging.Inbox;

/// <summary>
/// Registro de uma mensagem JÁ processada por um consumidor (padrão Inbox / consumidor idempotente).
///
/// O Kafka entrega "pelo menos uma vez": depois de uma queda ou de um rebalanceamento, a mesma mensagem
/// pode chegar de novo. Se o consumidor debitasse duas vezes, seria um desastre. Por isso, na MESMA
/// transação em que aplica o efeito (ex.: débito), ele grava o id da mensagem aqui. Na repetição,
/// o id já existe e a mensagem é ignorada.
/// </summary>
public sealed class InboxMessage
{
    private InboxMessage()
    {
    }

    /// <summary>Id do envelope do evento.</summary>
    public Guid MessageId { get; private init; }

    /// <summary>Nome do consumidor: a mesma mensagem pode (e deve) ser processada por consumidores diferentes.</summary>
    public string Consumer { get; private init; } = string.Empty;

    public DateTimeOffset ProcessedAt { get; private init; }

    public static InboxMessage Create(Guid messageId, string consumer, DateTimeOffset now) =>
        new() { MessageId = messageId, Consumer = consumer, ProcessedAt = now };
}

public static class InboxExtensions
{
    public const string TableName = "inbox_messages";

    /// <summary>Mapeia a tabela do inbox. Chame no OnModelCreating do DbContext do serviço.</summary>
    public static ModelBuilder AddInbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<InboxMessage>(entity =>
        {
            entity.ToTable(TableName);
            // Chave composta: a garantia final contra duplicatas é a constraint do banco
            entity.HasKey(m => new { m.MessageId, m.Consumer });
            entity.Property(m => m.MessageId).HasColumnName("message_id");
            entity.Property(m => m.Consumer).HasColumnName("consumer").HasMaxLength(100);
            entity.Property(m => m.ProcessedAt).HasColumnName("processed_at");
        });
        return modelBuilder;
    }

    /// <summary>
    /// Registra a mensagem como processada (fica pendente até o SaveChanges, junto com o efeito).
    /// Retorna false se ela já foi processada: o consumidor deve ignorá-la.
    /// Se duas cópias correrem em paralelo, a chave primária faz uma delas falhar no SaveChanges;
    /// na nova tentativa ela encontra o registro e é ignorada.
    /// </summary>
    public static async Task<bool> TryRegisterInboxAsync(
        this DbContext db, Guid messageId, string consumer, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var inbox = db.Set<InboxMessage>();
        if (await inbox.AnyAsync(m => m.MessageId == messageId && m.Consumer == consumer, cancellationToken))
        {
            return false;
        }

        inbox.Add(InboxMessage.Create(messageId, consumer, now));
        return true;
    }
}
