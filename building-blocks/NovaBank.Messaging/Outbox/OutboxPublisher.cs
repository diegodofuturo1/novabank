using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NovaBank.Messaging.Kafka;

namespace NovaBank.Messaging.Outbox;

/// <summary>Seção "Outbox" do appsettings.</summary>
public sealed class OutboxSettings
{
    public const string SectionName = "Outbox";

    public int BatchSize { get; set; } = 50;

    /// <summary>Espera entre buscas quando não há nada pendente.</summary>
    public int PollingIntervalMs { get; set; } = 1000;

    /// <summary>
    /// Depois de tantas falhas a mensagem sai da fila (fica na tabela com last_error) e exige análise.
    /// Sem esse limite, uma mensagem "envenenada" (ex.: grande demais) bloquearia todas as outras para sempre.
    /// </summary>
    public int MaxAttempts { get; set; } = 10;
}

/// <summary>
/// Processo em background que esvazia o outbox: lê lotes pendentes, publica no Kafka e marca como processados.
///
/// <c>FOR UPDATE SKIP LOCKED</c> permite rodar várias réplicas do serviço: cada uma trava as linhas que pegou,
/// e as outras pulam essas linhas em vez de esperar. Ninguém publica a mesma linha ao mesmo tempo.
///
/// Se uma publicação falha, o lote para ali (para não passar mensagens mais novas na frente das antigas)
/// e a linha é tentada de novo no próximo ciclo. Resultado: entrega "pelo menos uma vez", em ordem.
/// Os consumidores precisam ser idempotentes (Inbox, Fase 4.2).
/// </summary>
public sealed partial class OutboxPublisher<TContext>(
    IServiceScopeFactory scopeFactory,
    IMessageProducer producer,
    IOptions<OutboxSettings> settings,
    TimeProvider clock,
    ILogger<OutboxPublisher<TContext>> logger) : BackgroundService
    where TContext : DbContext
{
    // Constante (e não string interpolada): o EF trata {0} e {1} como parâmetros SQL, sem risco de injeção
    private const string PendingBatchSql =
        "SELECT * FROM " + OutboxModelBuilderExtensions.TableName +
        " WHERE processed_at IS NULL AND attempts < {0} ORDER BY occurred_at LIMIT {1} FOR UPDATE SKIP LOCKED";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        LogStarted(typeof(TContext).Name);
        while (!stoppingToken.IsCancellationRequested)
        {
            int published;
            try
            {
                published = await PublishBatchAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Banco fora do ar, por exemplo: registra e tenta no próximo ciclo, sem derrubar o serviço
                LogCycleFailed(ex);
                published = 0;
            }

            // Lote cheio: provavelmente há mais pendentes, então continua sem esperar
            if (published < settings.Value.BatchSize)
            {
                await Task.Delay(settings.Value.PollingIntervalMs, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>Publica um lote. Público para os testes conseguirem forçar um ciclo.</summary>
    public async Task<int> PublishBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var strategy = db.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            var batch = await db.Set<OutboxMessage>()
                .FromSqlRaw(PendingBatchSql, settings.Value.MaxAttempts, settings.Value.BatchSize)
                .ToListAsync(ct);

            var published = 0;
            foreach (var message in batch)
            {
                try
                {
                    var headers = new Dictionary<string, string>
                    {
                        ["message-id"] = message.Id.ToString(),
                        ["event-type"] = message.Type,
                    };
                    if (message.CorrelationId is not null)
                    {
                        headers["correlation-id"] = message.CorrelationId;
                    }

                    await producer.ProduceAsync(message.Topic, message.Key, message.Payload, headers, ct);
                    message.MarkProcessed(clock.GetUtcNow());
                    published++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    message.MarkFailed(ex.Message);
                    LogPublishFailed(ex, message.Id, message.Topic, message.Attempts);
                    if (message.Attempts >= settings.Value.MaxAttempts)
                    {
                        LogGaveUp(message.Id, message.Topic);
                    }

                    break; // preserva a ordem: não publica as mais novas na frente desta
                }
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            if (published > 0)
            {
                LogPublished(published);
            }

            return published;
        }, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox publisher iniciado para {Context}")]
    private partial void LogStarted(string context);

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox: {Count} mensagem(ns) publicada(s)")]
    private partial void LogPublished(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox: falha ao publicar {MessageId} em {Topic} (tentativa {Attempts})")]
    private partial void LogPublishFailed(Exception exception, Guid messageId, string topic, int attempts);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Outbox: {MessageId} ({Topic}) atingiu o máximo de tentativas e saiu da fila. Requer análise.")]
    private partial void LogGaveUp(Guid messageId, string topic);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox: ciclo falhou")]
    private partial void LogCycleFailed(Exception exception);
}
