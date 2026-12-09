using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NovaBank.Contracts;

namespace NovaBank.Messaging.Kafka;

/// <summary>Reage a um evento de integração. Uma instância por mensagem (escopo de DI próprio).</summary>
public interface IIntegrationEventConsumer<T>
    where T : class
{
    Task HandleAsync(EventEnvelope<T> envelope, CancellationToken cancellationToken);
}

/// <summary>Seção "Kafka:Consumer" do appsettings.</summary>
public sealed class KafkaConsumerSettings
{
    public const string SectionName = "Kafka:Consumer";

    /// <summary>Tentativas por mensagem antes de mandá-la para o dead letter.</summary>
    public int MaxAttempts { get; set; } = 5;

    /// <summary>Espera antes da 2ª tentativa; dobra a cada falha (backoff exponencial).</summary>
    public int RetryBaseDelayMs { get; set; } = 200;
}

/// <summary>
/// Consumidor Kafka genérico: lê um tópico, desserializa o envelope e chama o handler num escopo de DI novo.
/// <list type="bullet">
///   <item><b>At-least-once:</b> o offset só é marcado DEPOIS que o handler termina. Se o processo cair no meio,
///   a mensagem é lida de novo (por isso os handlers usam Inbox).</item>
///   <item><b>Retry com backoff:</b> falhas temporárias (banco ocupado, conflito de concorrência) são tentadas
///   de novo, esperando 200ms, 400ms, 800ms...</item>
///   <item><b>Dead letter:</b> esgotadas as tentativas (ou se a mensagem nem desserializa), ela vai para o tópico
///   <see cref="Topics.DeadLetter"/> com o erro nos headers, e o consumo segue. Uma mensagem ruim não pode
///   travar a partição inteira.</item>
/// </list>
/// </summary>
public sealed partial class KafkaConsumerService<T>(
    string topic,
    string groupId,
    IServiceScopeFactory scopeFactory,
    IMessageProducer producer,
    IOptions<KafkaSettings> kafkaSettings,
    IOptions<KafkaConsumerSettings> consumerSettings,
    ILogger<KafkaConsumerService<T>> logger) : BackgroundService
    where T : class
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Consume() é bloqueante: sai da thread de inicialização do host para não travar a subida da aplicação
        await Task.Yield();

        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = kafkaSettings.Value.BootstrapServers,
            GroupId = groupId,
            AutoOffsetReset = AutoOffsetReset.Earliest, // grupo novo começa do início do tópico (nada se perde)
            EnableAutoCommit = true,                     // commit periódico em background...
            EnableAutoOffsetStore = false,               // ...mas só dos offsets que NÓS marcamos como processados
            ClientId = $"{groupId}-{Environment.MachineName}",
        }).Build();

        consumer.Subscribe(topic);
        LogStarted(topic, groupId);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string> result;
                try
                {
                    result = consumer.Consume(stoppingToken);
                }
                catch (ConsumeException ex)
                {
                    // Ex.: tópico ainda não existe, broker reiniciando. Espera e tenta de novo.
                    LogConsumeError(ex, topic, ex.Error.Reason);
                    await Task.Delay(1000, stoppingToken);
                    continue;
                }

                await ProcessAsync(result, stoppingToken);
                consumer.StoreOffset(result); // processada (ou enviada ao dead letter): pode avançar
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // desligando
        }
        finally
        {
            consumer.Close(); // sai do grupo de forma limpa e faz o commit final dos offsets
        }
    }

    private async Task ProcessAsync(ConsumeResult<string, string> result, CancellationToken stoppingToken)
    {
        EventEnvelope<T>? envelope;
        try
        {
            envelope = EventSerializer.Deserialize<T>(result.Message.Value);
            if (envelope is null || envelope.Data is null)
            {
                throw new InvalidOperationException("Envelope sem dados.");
            }
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or NotSupportedException)
        {
            // Mensagem "envenenada": tentar de novo não adianta
            await SendToDeadLetterAsync(result, ex, attempts: 0, stoppingToken);
            return;
        }

        // Eventos gerados pelo handler herdam o correlation id da mensagem (ver CorrelationContext)
        using var correlation = CorrelationContext.Begin(envelope.CorrelationId);
        using var scope = logger.BeginScope(new Dictionary<string, object>
        {
            ["CorrelationId"] = envelope.CorrelationId ?? string.Empty,
            ["MessageId"] = envelope.Id,
            ["Topic"] = topic,
        });

        var settings = consumerSettings.Value;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var serviceScope = scopeFactory.CreateAsyncScope();
                var handler = serviceScope.ServiceProvider.GetRequiredService<IIntegrationEventConsumer<T>>();
                await handler.HandleAsync(envelope!, stoppingToken);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                if (attempt >= settings.MaxAttempts)
                {
                    await SendToDeadLetterAsync(result, ex, attempt, stoppingToken);
                    return;
                }

                var delay = TimeSpan.FromMilliseconds(settings.RetryBaseDelayMs * Math.Pow(2, attempt - 1));
                LogRetry(ex, envelope.Id, attempt, delay.TotalMilliseconds);
                await Task.Delay(delay, stoppingToken);
            }
        }
    }

    private async Task SendToDeadLetterAsync(ConsumeResult<string, string> result, Exception error, int attempts, CancellationToken cancellationToken)
    {
        LogDeadLetter(error, topic, result.Partition.Value, result.Offset.Value, attempts);

        var headers = result.Message.Headers?
            .GroupBy(h => h.Key)
            .ToDictionary(g => g.Key, g => Encoding.UTF8.GetString(g.Last().GetValueBytes()))
            ?? [];
        headers["dlt-original-topic"] = topic;
        headers["dlt-original-partition"] = result.Partition.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        headers["dlt-original-offset"] = result.Offset.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        headers["dlt-consumer-group"] = groupId;
        headers["dlt-error"] = error.Message.Length > 500 ? error.Message[..500] : error.Message;

        // Se nem o dead letter funcionar, a exceção sobe: o offset NÃO avança e o serviço tenta de novo depois.
        await producer.ProduceAsync(Topics.DeadLetter, result.Message.Key ?? string.Empty, result.Message.Value ?? string.Empty, headers, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Consumidor Kafka iniciado: tópico {Topic}, grupo {GroupId}")]
    private partial void LogStarted(string topic, string groupId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Erro ao consumir {Topic}: {Reason}")]
    private partial void LogConsumeError(Exception exception, string topic, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Falha ao processar {MessageId} (tentativa {Attempt}); nova tentativa em {DelayMs} ms")]
    private partial void LogRetry(Exception exception, Guid messageId, int attempt, double delayMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Mensagem de {Topic} [{Partition}@{Offset}] enviada ao dead letter após {Attempts} tentativa(s)")]
    private partial void LogDeadLetter(Exception exception, string topic, int partition, long offset, int attempts);
}
