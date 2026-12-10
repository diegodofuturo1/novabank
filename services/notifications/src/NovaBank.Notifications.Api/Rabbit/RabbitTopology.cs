using System.Globalization;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace NovaBank.Notifications.Api.Rabbit;

/// <summary>Seção "RabbitMq" do appsettings.</summary>
public sealed class RabbitSettings
{
    public const string SectionName = "RabbitMq";

    public static readonly int[] DefaultDelaysMs = [1000, 5000, 30000];

    /// <summary>
    /// Esperas entre as tentativas (do appsettings). Esgotadas, a mensagem vai para a DLQ. [1s, 5s, 30s] = 4 tentativas.
    /// SEM valor inicial de propósito: o binder de configuração ACRESCENTA os itens do appsettings a um array que
    /// já tem valores ([1000, 5000, 30000] + [100, 100] viraria 5 esperas). O padrão fica em <see cref="Delays"/>.
    /// </summary>
    public int[] RetryDelaysMs { get; set; } = [];

    /// <summary>As esperas efetivas: as configuradas ou, se nenhuma, o padrão.</summary>
    public IReadOnlyList<int> Delays => RetryDelaysMs.Length > 0 ? RetryDelaysMs : DefaultDelaysMs;

    /// <summary>Quantas mensagens o RabbitMQ entrega a um consumidor antes de receber os acks (QoS).</summary>
    public ushort Prefetch { get; set; } = 10;
}

/// <summary>
/// Desenho das filas (topologia). Para cada fila de trabalho W:
/// <code>
///  exchange "notifications" (direct) ──routing key──► W               ◄── consumidor (worker)
///                                                     │ falhou
///                                                     ▼
///                       W.retry.1000ms  (TTL 1s, sem consumidor) ──expira──► volta para W
///                       W.retry.5000ms  (TTL 5s)                 ──expira──► volta para W
///                       W.retry.30000ms (TTL 30s)                ──expira──► volta para W
///                                                     │ falhou na última
///                                                     ▼
///                       W.dlq  (dead letter queue: fica parada até alguém reprocessar)
/// </code>
/// O "retry com espera" usa dois recursos nativos do RabbitMQ: TTL (a mensagem expira depois de N ms)
/// e dead-letter-exchange (para onde vai a mensagem que expirou). Uma fila por espera, e não um TTL por
/// mensagem numa fila só: o RabbitMQ só confere o TTL de quem está na FRENTE da fila, então uma mensagem
/// de 30s travaria as de 1s atrás dela (head-of-line blocking).
/// </summary>
public static class RabbitTopology
{
    public const string Exchange = "notifications";

    /// <summary>Filas de trabalho: nome da fila → routing key.</summary>
    public static readonly IReadOnlyDictionary<string, string> WorkQueues = new Dictionary<string, string>
    {
        [EmailQueue] = EmailRoutingKey,
        [PushQueue] = PushRoutingKey,
    };

    public const string EmailQueue = "notifications.email";
    public const string EmailRoutingKey = "email";
    public const string PushQueue = "notifications.push";
    public const string PushRoutingKey = "push";

    public static string RetryQueue(string workQueue, int delayMs) =>
        $"{workQueue}.retry.{delayMs.ToString(CultureInfo.InvariantCulture)}ms";

    public static string DeadLetterQueue(string workQueue) => $"{workQueue}.dlq";

    /// <summary>Declara tudo. Declarar o que já existe (com os mesmos argumentos) não faz nada: roda a cada subida.</summary>
    public static async Task DeclareAsync(IChannel channel, RabbitSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(channel);
        ArgumentNullException.ThrowIfNull(settings);

        // durable: exchange e filas sobrevivem a um restart do RabbitMQ (as mensagens persistentes também)
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: cancellationToken);

        foreach (var (queue, routingKey) in WorkQueues)
        {
            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            await channel.QueueBindAsync(queue, Exchange, routingKey, cancellationToken: cancellationToken);

            foreach (var delay in settings.Delays)
            {
                await channel.QueueDeclareAsync(RetryQueue(queue, delay), durable: true, exclusive: false, autoDelete: false,
                    arguments: new Dictionary<string, object?>
                    {
                        ["x-message-ttl"] = delay,
                        ["x-dead-letter-exchange"] = string.Empty, // exchange padrão: entrega na fila de mesmo nome da routing key
                        ["x-dead-letter-routing-key"] = queue,
                    },
                    cancellationToken: cancellationToken);
            }

            await channel.QueueDeclareAsync(DeadLetterQueue(queue), durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        }
    }
}

/// <summary>Uma conexão por processo (é cara: TCP + handshake). Canais são leves e criados por uso.</summary>
public sealed class RabbitConnection(IConfiguration configuration) : IAsyncDisposable
{
    public const string ConnectionStringName = "RabbitMq";

    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;

    public bool IsOpen => _connection?.IsOpen == true;

    public async Task<IConnection> GetAsync(CancellationToken cancellationToken)
    {
        if (_connection is not null)
        {
            return _connection;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            if (_connection is null)
            {
                var uri = configuration.GetConnectionString(ConnectionStringName);
                if (string.IsNullOrWhiteSpace(uri))
                {
                    throw new InvalidOperationException($"Connection string '{ConnectionStringName}' não configurada.");
                }

                var factory = new ConnectionFactory
                {
                    Uri = new Uri(uri),
                    ClientProvidedName = "novabank-notifications", // aparece no painel do RabbitMQ
                    AutomaticRecoveryEnabled = true,               // reconecta e recria os consumidores sozinho
                };
                _connection = await factory.CreateConnectionAsync(cancellationToken);
            }

            return _connection;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            // Best-effort, como o fechamento dos canais: com o broker lento ou já fora do ar, esperar sem prazo (ou
            // deixar a exceção escapar) faria o host falhar ao parar. O Dispose abaixo derruba o socket de qualquer jeito.
            try
            {
                await _connection.CloseAsync(TimeSpan.FromSeconds(5));
            }
            catch (Exception ex) when (ex is OperationCanceledException or RabbitMQ.Client.Exceptions.RabbitMQClientException or ObjectDisposedException)
            {
                // nada a fazer: a conexão vai ser descartada
            }

            _connection.Dispose();
        }

        _lock.Dispose();
    }
}

/// <summary>Declara a topologia na subida (antes dos consumidores começarem).</summary>
internal sealed class RabbitTopologyInitializer(RabbitConnection connection, IOptions<RabbitSettings> settings) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var conn = await connection.GetAsync(cancellationToken);
        await using var channel = await conn.CreateChannelAsync(cancellationToken: cancellationToken);
        await RabbitTopology.DeclareAsync(channel, settings.Value, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
