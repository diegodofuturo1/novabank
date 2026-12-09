using System.Text;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using NovaBank.Contracts;

namespace NovaBank.Testing;

/// <summary>
/// Utilitários de Kafka para testes de integração: criar tópicos, publicar eventos (fazendo o papel de
/// outro serviço) e ler um tópico até encontrar a mensagem esperada.
/// </summary>
public sealed class KafkaTestClient(string bootstrapServers)
{
    /// <summary>Todos os tópicos da saga, como o kafka-init do compose cria.</summary>
    public static readonly string[] AllTopics =
    [
        Topics.TransfersRequested, Topics.TransfersApproved, Topics.TransfersCompleted,
        Topics.TransfersRejected, Topics.AccountsEvents, Topics.DeadLetter,
    ];

    public async Task CreateTopicsAsync(params string[] topics)
    {
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = bootstrapServers }).Build();
        await admin.CreateTopicsAsync(topics.Select(t => new TopicSpecification { Name = t, NumPartitions = 3, ReplicationFactor = 1 }));
    }

    /// <summary>Publica um envelope com os headers padrão (como o outbox faria).</summary>
    public async Task PublishAsync<T>(string topic, string key, EventEnvelope<T> envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        await PublishRawAsync(topic, key, EventSerializer.Serialize(envelope), new Headers
        {
            { "message-id", Encoding.UTF8.GetBytes(envelope.Id.ToString()) },
            { "event-type", Encoding.UTF8.GetBytes(envelope.Type) },
        });
    }

    /// <summary>Publica bytes quaisquer (ex.: uma mensagem corrompida, para testar o dead letter).</summary>
    public async Task PublishRawAsync(string topic, string key, string value, Headers? headers = null)
    {
        using var producer = new ProducerBuilder<string, string>(new ProducerConfig { BootstrapServers = bootstrapServers }).Build();
        await producer.ProduceAsync(topic, new Message<string, string> { Key = key, Value = value, Headers = headers ?? [] });
    }

    /// <summary>Lê o tópico desde o início até achar a mensagem esperada (ou estoura o tempo).</summary>
    public ConsumeResult<string, string> ConsumeUntil(string topic, Func<ConsumeResult<string, string>, bool> match, TimeSpan? timeout = null) =>
        ConsumeAll(topic, match, timeout ?? TimeSpan.FromSeconds(30), stopAtFirst: true).Single();

    /// <summary>
    /// Lê o tópico inteiro por <paramref name="duration"/> e devolve as mensagens que combinam.
    /// Útil para provar que algo NÃO foi publicado duas vezes.
    /// </summary>
    public IReadOnlyList<ConsumeResult<string, string>> ConsumeFor(string topic, Func<ConsumeResult<string, string>, bool> match, TimeSpan duration) =>
        ConsumeAll(topic, match, duration, stopAtFirst: false);

    private List<ConsumeResult<string, string>> ConsumeAll(
        string topic, Func<ConsumeResult<string, string>, bool> match, TimeSpan timeout, bool stopAtFirst)
    {
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId = $"test-{Guid.NewGuid()}",
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        }).Build();
        consumer.Subscribe(topic);

        var found = new List<ConsumeResult<string, string>>();
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var result = consumer.Consume(TimeSpan.FromMilliseconds(300));
            if (result is not null && match(result))
            {
                found.Add(result);
                if (stopAtFirst)
                {
                    break;
                }
            }
        }

        consumer.Close();
        if (stopAtFirst && found.Count == 0)
        {
            throw new TimeoutException($"Nenhuma mensagem esperada chegou em '{topic}' em {timeout.TotalSeconds}s.");
        }

        return found;
    }

    public static string Header(ConsumeResult<string, string> result, string name)
    {
        ArgumentNullException.ThrowIfNull(result);
        return Encoding.UTF8.GetString(result.Message.Headers.GetLastBytes(name));
    }
}

/// <summary>Valida JSON contra os schemas de NovaBank.Contracts/Schemas (copiados para a pasta de saída).</summary>
public static class ContractSchemas
{
    public static string PathOf(string eventType) =>
        Path.Combine(AppContext.BaseDirectory, "Schemas", $"{eventType}.v1.schema.json");
}
