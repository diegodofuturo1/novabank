using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging;
using NovaBank.Transfers.Application.Abstractions;
using NovaBank.Transfers.Infrastructure.Idempotency;
using NovaBank.Transfers.Infrastructure.Messaging;
using NovaBank.Transfers.Infrastructure.Persistence;
using StackExchange.Redis;

namespace NovaBank.Transfers.Infrastructure;

public static class DependencyInjection
{
    public const string DatabaseConnectionName = "TransfersDb";
    public const string RedisConnectionName = "Redis";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(DatabaseConnectionName)
            ?? throw new InvalidOperationException($"Connection string '{DatabaseConnectionName}' não configurada.");
        var redisConnection = configuration.GetConnectionString(RedisConnectionName)
            ?? throw new InvalidOperationException($"Connection string '{RedisConnectionName}' não configurada.");

        services.AddDbContext<TransfersDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 3))
            .UseSnakeCaseNamingConvention());

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<TransfersDbContext>());
        services.AddScoped<ITransferRepository, TransferRepository>();

        // Redis: UMA conexão multiplexada para o processo inteiro (é thread-safe e cara de criar).
        // AbortOnConnectFail=false: a API sobe mesmo com o Redis fora e reconecta sozinha depois.
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(redisConnection);
            options.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(options);
        });
        services.Configure<IdempotencySettings>(configuration.GetSection(IdempotencySettings.SectionName));
        services.AddSingleton<IIdempotencyStore, RedisIdempotencyStore>();

        // Kafka + publicador do outbox (BackgroundService)
        services.AddOutboxPublishing<TransfersDbContext>(configuration);

        // Fim da saga: aplica o desfecho (concluída/recusada) no status da transferência
        services.AddKafkaConsumer<TransferCompletedV1, TransferCompletedConsumer>(
            configuration, Topics.TransfersCompleted, groupId: "transfers-apply-completed");
        services.AddKafkaConsumer<TransferRejectedV1, TransferRejectedConsumer>(
            configuration, Topics.TransfersRejected, groupId: "transfers-apply-rejected");

        return services;
    }
}
