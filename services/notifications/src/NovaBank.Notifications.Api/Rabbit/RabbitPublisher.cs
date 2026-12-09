using System.Text.Json;
using NovaBank.Contracts;
using RabbitMQ.Client;

namespace NovaBank.Notifications.Api.Rabbit;

/// <summary>Envia comandos para as filas de trabalho.</summary>
public interface ICommandBus
{
    /// <param name="routingKey">Fila de destino (ver <see cref="RabbitTopology"/>).</param>
    /// <param name="command">O comando (vira JSON).</param>
    /// <param name="messageId">Id estável: quem consome pode usar para descartar repetições.</param>
    /// <param name="correlationId">Liga o comando ao evento/requisição de origem.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task SendAsync<T>(string routingKey, T command, string messageId, string? correlationId, CancellationToken cancellationToken);
}

/// <summary>
/// Publicação CONFIRMADA: o <c>await</c> só termina quando o RabbitMQ responde que gravou a mensagem
/// (publisher confirms). Sem confirmação, um "publish" pode se perder no caminho sem ninguém saber.
/// <c>mandatory: true</c>: se nenhuma fila recebe a mensagem (routing key errada), dá erro em vez de sumir.
/// </summary>
public sealed class RabbitPublisher(RabbitConnection connection) : ICommandBus, IAsyncDisposable
{
    public const string AttemptHeader = "x-attempt";
    public const string ErrorHeader = "x-error";

    // Canal não é thread-safe: um canal de publicação, usado um de cada vez
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IChannel? _channel;

    public Task SendAsync<T>(string routingKey, T command, string messageId, string? correlationId, CancellationToken cancellationToken) =>
        PublishAsync(
            RabbitTopology.Exchange,
            routingKey,
            JsonSerializer.SerializeToUtf8Bytes(command, EventSerializer.Options),
            new BasicProperties
            {
                MessageId = messageId,
                CorrelationId = correlationId,
                Type = typeof(T).Name,
                Headers = new Dictionary<string, object?> { [AttemptHeader] = 0 },
            },
            cancellationToken);

    /// <summary>Publica bytes já prontos (usado pelo retry, pela DLQ e pelo reprocessamento).</summary>
    public async Task PublishAsync(string exchange, string routingKey, ReadOnlyMemory<byte> body, BasicProperties properties, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(properties);
        properties.Persistent = true; // gravada em disco: sobrevive a um restart do RabbitMQ
        properties.ContentType = "application/json";

        await _lock.WaitAsync(cancellationToken);
        try
        {
            var channel = await GetChannelAsync(cancellationToken);
            await channel.BasicPublishAsync(exchange, routingKey, mandatory: true, properties, body, cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IChannel> GetChannelAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        var conn = await connection.GetAsync(cancellationToken);
        _channel = await conn.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        return _channel;
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        _lock.Dispose();
    }
}
