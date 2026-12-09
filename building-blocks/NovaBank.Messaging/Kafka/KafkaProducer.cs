using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Options;
using NovaBank.Contracts;

namespace NovaBank.Messaging.Kafka;

/// <summary>Seção "Kafka" do appsettings.</summary>
public sealed class KafkaSettings
{
    public const string SectionName = "Kafka";

    public string BootstrapServers { get; set; } = "localhost:9092";
}

/// <summary>Publica mensagens já serializadas. Abstração mínima para o outbox (e para testes).</summary>
public interface IMessageProducer
{
    Task ProduceAsync(string topic, string key, string payload, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken);
}

/// <summary>
/// Produtor Kafka configurado para não perder nem duplicar no broker:
/// <list type="bullet">
/// <item><c>Acks = All</c>: só confirma quando todas as réplicas em sincronia gravaram.</item>
/// <item><c>EnableIdempotence</c>: se o produtor reenviar por timeout, o broker descarta a cópia
/// (cada mensagem tem número de sequência). Também garante a ordem dentro da partição.</item>
/// </list>
/// Singleton: o produtor é caro de criar e é thread-safe (mantém conexões e um buffer interno).
/// </summary>
public sealed class KafkaProducer : IMessageProducer, IDisposable
{
    private readonly IProducer<string, string> _producer;

    public KafkaProducer(IOptions<KafkaSettings> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _producer = new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = settings.Value.BootstrapServers,
            Acks = Acks.All,
            EnableIdempotence = true,
            MessageTimeoutMs = 30_000,
            LingerMs = 5,               // espera até 5 ms para agrupar mensagens num lote (throughput)
            ClientId = AppDomain.CurrentDomain.FriendlyName,
        }).Build();
    }

    public async Task ProduceAsync(
        string topic, string key, string payload, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(headers);
        var message = new Message<string, string> { Key = key, Value = payload, Headers = [] };
        foreach (var (name, value) in headers)
        {
            message.Headers.Add(name, Encoding.UTF8.GetBytes(value));
        }

        // Aguarda a confirmação do broker (DeliveryResult). Só depois o outbox marca como processada.
        await _producer.ProduceAsync(topic, message, cancellationToken);
    }

    public void Dispose()
    {
        // Envia o que ainda estiver no buffer antes de fechar
        _producer.Flush(TimeSpan.FromSeconds(5));
        _producer.Dispose();
    }
}

public static class MessageProducerExtensions
{
    /// <summary>
    /// Publica um envelope com os headers padrão do NovaBank (os mesmos do outbox).
    /// Para serviços SEM banco (ex.: Fraud Worker), que não têm outbox: publicam direto e só avançam o offset
    /// da mensagem de entrada depois da confirmação do broker.
    /// </summary>
    public static Task ProduceEventAsync<T>(
        this IMessageProducer producer, string topic, string key, EventEnvelope<T> envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(producer);
        ArgumentNullException.ThrowIfNull(envelope);
        var headers = new Dictionary<string, string>
        {
            ["message-id"] = envelope.Id.ToString(),
            ["event-type"] = envelope.Type,
        };
        if (envelope.CorrelationId is not null)
        {
            headers["correlation-id"] = envelope.CorrelationId;
        }

        return producer.ProduceAsync(topic, key, EventSerializer.Serialize(envelope), headers, cancellationToken);
    }
}
