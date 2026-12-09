using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NovaBank.Contracts;
using NovaBank.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace NovaBank.Notifications.Api.Rabbit;

/// <summary>Executa um comando. Uma instância por mensagem (escopo de DI próprio).</summary>
public interface ICommandHandler<in T>
{
    Task HandleAsync(T command, CancellationToken cancellationToken);
}

/// <summary>
/// Worker genérico de uma fila de trabalho.
/// <list type="bullet">
///   <item><b>Ack manual:</b> a mensagem só sai da fila quando o worker confirma (ack). Se o processo cair no
///   meio, o RabbitMQ a entrega de novo a outro consumidor.</item>
///   <item><b>Prefetch:</b> no máximo N mensagens "em mãos" por consumidor; com várias réplicas, o trabalho se
///   divide entre elas (consumo competitivo).</item>
///   <item><b>Retry com espera:</b> se falhar, a mensagem vai para a fila de espera da próxima tentativa
///   (1s, 5s, 30s) e volta sozinha quando o TTL expira.</item>
///   <item><b>DLQ:</b> esgotadas as tentativas (ou se nem dá para ler a mensagem), ela vai para W.dlq com o
///   erro nos headers, e fica lá até um admin reprocessar.</item>
/// </list>
/// Diferente do Kafka, aqui cada mensagem é independente: uma mensagem com erro não trava as outras.
/// </summary>
public sealed partial class RabbitConsumerService<T>(
    string queue,
    RabbitConnection connection,
    RabbitPublisher publisher,
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitSettings> settings,
    ILogger<RabbitConsumerService<T>> logger) : BackgroundService
{
    private IChannel? _channel;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var conn = await connection.GetAsync(stoppingToken);
        _channel = await conn.CreateChannelAsync(cancellationToken: stoppingToken);
        await _channel.BasicQosAsync(prefetchSize: 0, prefetchCount: settings.Value.Prefetch, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += (_, delivery) => OnReceivedAsync(delivery, stoppingToken);
        await _channel.BasicConsumeAsync(queue, autoAck: false, consumer, stoppingToken);
        LogStarted(queue);

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // desligando
        }
    }

    private async Task OnReceivedAsync(BasicDeliverEventArgs delivery, CancellationToken stoppingToken)
    {
        var channel = _channel!;
        var attempt = ReadAttempt(delivery.BasicProperties.Headers);
        using var correlation = CorrelationContext.Begin(delivery.BasicProperties.CorrelationId);

        try
        {
            T command;
            try
            {
                command = JsonSerializer.Deserialize<T>(delivery.Body.Span, EventSerializer.Options)
                    ?? throw new JsonException("Comando vazio.");
            }
            catch (JsonException ex)
            {
                // Mensagem ilegível: tentar de novo não adianta
                await ForwardAsync(delivery, RabbitTopology.DeadLetterQueue(queue), attempt, ex, stoppingToken);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
                return;
            }

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ICommandHandler<T>>().HandleAsync(command, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                var delays = settings.Value.Delays;
                if (attempt < delays.Count)
                {
                    LogRetry(ex, delivery.BasicProperties.MessageId, attempt + 1, delays[attempt]);
                    await ForwardAsync(delivery, RabbitTopology.RetryQueue(queue, delays[attempt]), attempt + 1, ex, stoppingToken);
                }
                else
                {
                    LogDeadLetter(ex, delivery.BasicProperties.MessageId, queue, attempt + 1);
                    await ForwardAsync(delivery, RabbitTopology.DeadLetterQueue(queue), attempt + 1, ex, stoppingToken);
                }
            }

            // Processada, ou já encaminhada (com confirmação) para retry/DLQ: pode tirar da fila
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Nem o encaminhamento funcionou (RabbitMQ instável): devolve para a fila, nada se perde
            LogRequeue(ex, delivery.BasicProperties.MessageId);
            await channel.BasicNackAsync(delivery.DeliveryTag, multiple: false, requeue: true, CancellationToken.None);
        }
    }

    /// <summary>Republica a mesma mensagem (corpo e ids) numa fila, pelo exchange padrão, com o nº da tentativa.</summary>
    private Task ForwardAsync(BasicDeliverEventArgs delivery, string targetQueue, int attempt, Exception error, CancellationToken cancellationToken)
    {
        var original = delivery.BasicProperties;
        var headers = original.Headers is null ? [] : new Dictionary<string, object?>(original.Headers);
        headers[RabbitPublisher.AttemptHeader] = attempt;
        headers[RabbitPublisher.ErrorHeader] = error.Message.Length > 500 ? error.Message[..500] : error.Message;

        return publisher.PublishAsync(string.Empty, targetQueue, delivery.Body.ToArray(), new BasicProperties
        {
            MessageId = original.MessageId,
            CorrelationId = original.CorrelationId,
            Type = original.Type,
            Headers = headers,
        }, cancellationToken);
    }

    /// <summary>Headers do AMQP chegam como int, long ou bytes, dependendo de quem publicou.</summary>
    internal static int ReadAttempt(IDictionary<string, object?>? headers) =>
        headers?.TryGetValue(RabbitPublisher.AttemptHeader, out var value) == true
            ? value switch
            {
                int i => i,
                long l => (int)l,
                byte[] bytes when int.TryParse(Encoding.UTF8.GetString(bytes), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => 0,
            }
            : 0;

    /// <summary>
    /// Fechar o canal no desligamento é cortesia, não garantia: mensagens sem ack voltam para a fila sozinhas quando
    /// o canal cai. Por isso uma falha aqui (canal já fechado pelo broker, prazo de desligamento esgotado com uma
    /// mensagem em processamento) vira log, e não exceção: senão o host inteiro "falha ao parar" e, no Kubernetes,
    /// o pod sai com erro a cada rolling update.
    /// </summary>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_channel is null)
        {
            return;
        }

        try
        {
            await _channel.CloseAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is OperationCanceledException or RabbitMQ.Client.Exceptions.RabbitMQClientException or ObjectDisposedException)
        {
            LogCloseFailed(ex, queue);
        }
        finally
        {
            await _channel.DisposeAsync();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Canal da fila {Queue} não fechou de forma limpa no desligamento; mensagens sem ack voltam para a fila")]
    private partial void LogCloseFailed(Exception exception, string queue);

    [LoggerMessage(Level = LogLevel.Information, Message = "Worker RabbitMQ iniciado: fila {Queue}")]
    private partial void LogStarted(string queue);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falha no comando {MessageId}; tentativa {Attempt} em {DelayMs} ms")]
    private partial void LogRetry(Exception exception, string? messageId, int attempt, int delayMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Comando {MessageId} enviado para a DLQ de {Queue} após {Attempts} tentativa(s)")]
    private partial void LogDeadLetter(Exception exception, string? messageId, string queue, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Não foi possível encaminhar {MessageId}; devolvida à fila")]
    private partial void LogRequeue(Exception exception, string? messageId);
}

public sealed record DeadLetterQueueInfo(string Queue, string DeadLetterQueue, uint Messages);

/// <summary>Operação da DLQ: quantas mensagens estão paradas e reprocessamento depois da correção do problema.</summary>
public sealed class DeadLetterAdmin(RabbitConnection connection, RabbitPublisher publisher)
{
    public async Task<IReadOnlyList<DeadLetterQueueInfo>> ListAsync(CancellationToken cancellationToken)
    {
        var conn = await connection.GetAsync(cancellationToken);
        await using var channel = await conn.CreateChannelAsync(cancellationToken: cancellationToken);
        var result = new List<DeadLetterQueueInfo>();
        foreach (var queue in RabbitTopology.WorkQueues.Keys)
        {
            var dlq = RabbitTopology.DeadLetterQueue(queue);
            var info = await channel.QueueDeclarePassiveAsync(dlq, cancellationToken); // só consulta, não cria
            result.Add(new DeadLetterQueueInfo(queue, dlq, info.MessageCount));
        }

        return result;
    }

    /// <summary>
    /// Move as mensagens da DLQ de volta para a fila de trabalho, com as tentativas zeradas.
    /// Cada uma só sai da DLQ (ack) depois que a cópia foi confirmada na fila de trabalho: nada se perde.
    /// </summary>
    public async Task<int> ReplayAsync(string workQueue, int max, CancellationToken cancellationToken)
    {
        var conn = await connection.GetAsync(cancellationToken);
        await using var channel = await conn.CreateChannelAsync(cancellationToken: cancellationToken);
        var replayed = 0;
        while (replayed < max)
        {
            var message = await channel.BasicGetAsync(RabbitTopology.DeadLetterQueue(workQueue), autoAck: false, cancellationToken);
            if (message is null)
            {
                break;
            }

            var headers = message.BasicProperties.Headers is null ? [] : new Dictionary<string, object?>(message.BasicProperties.Headers);
            headers[RabbitPublisher.AttemptHeader] = 0;
            headers["x-replayed-at"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            await publisher.PublishAsync(string.Empty, workQueue, message.Body.ToArray(), new BasicProperties
            {
                MessageId = message.BasicProperties.MessageId,
                CorrelationId = message.BasicProperties.CorrelationId,
                Type = message.BasicProperties.Type,
                Headers = headers,
            }, cancellationToken);
            await channel.BasicAckAsync(message.DeliveryTag, multiple: false, cancellationToken);
            replayed++;
        }

        return replayed;
    }
}
