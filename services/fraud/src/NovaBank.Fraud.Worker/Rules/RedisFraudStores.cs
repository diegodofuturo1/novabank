using System.Text.Json;
using StackExchange.Redis;

namespace NovaBank.Fraud.Worker.Rules;

internal sealed class RedisFraudCounters(IConnectionMultiplexer redis) : IFraudCounters
{
    public async Task<long> IncrementAsync(string key, long by, TimeSpan ttl, CancellationToken cancellationToken)
    {
        var db = redis.GetDatabase();
        var total = await db.StringIncrementAsync(key, by);
        // A validade só é definida na criação (NX): somar de novo não estende a janela
        await db.KeyExpireAsync(key, ttl, ExpireWhen.HasNoExpiry);
        return total;
    }
}

/// <summary>
/// Guarda a decisão de cada transferência. Se a mesma mensagem chegar de novo (at-least-once), a decisão
/// é REPETIDA em vez de recalculada: recalcular contaria a transferência duas vezes nos limites
/// (e poderia até mudar a decisão).
/// </summary>
public interface IFraudDecisionStore
{
    Task<FraudVerdict?> GetAsync(Guid transferId, CancellationToken cancellationToken);

    Task SaveAsync(Guid transferId, FraudVerdict verdict, CancellationToken cancellationToken);
}

internal sealed class RedisFraudDecisionStore(IConnectionMultiplexer redis) : IFraudDecisionStore
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    public async Task<FraudVerdict?> GetAsync(Guid transferId, CancellationToken cancellationToken)
    {
        var value = await redis.GetDatabase().StringGetAsync(Key(transferId));
        return value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<FraudVerdict>(value.ToString());
    }

    public Task SaveAsync(Guid transferId, FraudVerdict verdict, CancellationToken cancellationToken) =>
        redis.GetDatabase().StringSetAsync(Key(transferId), JsonSerializer.Serialize(verdict), Retention);

    private static string Key(Guid transferId) => $"fraud:decision:{transferId}";
}
