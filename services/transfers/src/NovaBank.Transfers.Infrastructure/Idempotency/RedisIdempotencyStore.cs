using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NovaBank.Transfers.Application.Abstractions;
using StackExchange.Redis;

namespace NovaBank.Transfers.Infrastructure.Idempotency;

public sealed class IdempotencySettings
{
    public const string SectionName = "Idempotency";

    /// <summary>Quanto tempo a chave fica "em processamento" (se o processo morrer, a trava expira sozinha).</summary>
    public int ProcessingTtlSeconds { get; init; } = 30;

    /// <summary>Quanto tempo a resposta fica guardada para ser repetida (janela de retentativa do cliente).</summary>
    public int ResponseTtlHours { get; init; } = 24;
}

/// <summary>
/// Idempotência no Redis, em dois estados por chave:
/// <list type="number">
///   <item><b>processing</b>: gravado com SET NX (atômico: só UMA requisição consegue) e TTL curto.</item>
///   <item><b>completed</b>: a resposta pronta, guardada por 24h para ser devolvida de novo.</item>
/// </list>
/// Se o Redis cair, o store "falha aberto": deixa a requisição seguir e o índice único do banco
/// segura a duplicata. Indisponibilidade do cache não pode derrubar as transferências.
/// </summary>
internal sealed partial class RedisIdempotencyStore(
    IConnectionMultiplexer redis,
    IOptions<IdempotencySettings> settings,
    ILogger<RedisIdempotencyStore> logger) : IIdempotencyStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private TimeSpan ProcessingTtl => TimeSpan.FromSeconds(settings.Value.ProcessingTtlSeconds);

    private TimeSpan ResponseTtl => TimeSpan.FromHours(settings.Value.ResponseTtlHours);

    public async Task<IdempotencyAttempt> TryBeginAsync(string key, string requestHash, CancellationToken cancellationToken)
    {
        try
        {
            var db = redis.GetDatabase();
            var processing = JsonSerializer.Serialize(new Entry(Processing, requestHash, null), Json);

            // Duas tentativas: entre o SET NX falhar e o GET, a chave pode ter expirado
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (await db.StringSetAsync(key, processing, ProcessingTtl, When.NotExists))
                {
                    return new IdempotencyAttempt(IdempotencyState.Acquired);
                }

                var current = await db.StringGetAsync(key);
                if (current.IsNullOrEmpty)
                {
                    continue;
                }

                var entry = JsonSerializer.Deserialize<Entry>(current.ToString(), Json)!;
                return entry.State == Completed
                    ? new IdempotencyAttempt(IdempotencyState.Completed, entry.RequestHash, entry.Response)
                    : new IdempotencyAttempt(IdempotencyState.InProgress, entry.RequestHash);
            }

            return new IdempotencyAttempt(IdempotencyState.Acquired);
        }
        catch (RedisException ex)
        {
            LogUnavailable(ex, "TryBegin");
            return new IdempotencyAttempt(IdempotencyState.Acquired); // fail-open: o banco garante
        }
    }

    public async Task CompleteAsync(string key, IdempotencyRecord response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        try
        {
            var completed = JsonSerializer.Serialize(new Entry(Completed, response.RequestHash, response), Json);
            await redis.GetDatabase().StringSetAsync(key, completed, ResponseTtl);
        }
        catch (RedisException ex)
        {
            LogUnavailable(ex, "Complete");
        }
    }

    public async Task ReleaseAsync(string key, CancellationToken cancellationToken)
    {
        try
        {
            await redis.GetDatabase().KeyDeleteAsync(key);
        }
        catch (RedisException ex)
        {
            LogUnavailable(ex, "Release");
        }
    }

    private const string Processing = "processing";
    private const string Completed = "completed";

    private sealed record Entry(string State, string RequestHash, IdempotencyRecord? Response);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Redis indisponível em {Operation}: seguindo sem cache de idempotência (o banco garante)")]
    private partial void LogUnavailable(Exception exception, string operation);
}
