using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Fraud.Worker.Messaging;
using NovaBank.Fraud.Worker.Rules;
using NovaBank.Messaging;
using StackExchange.Redis;

namespace NovaBank.Fraud.Worker;

public static class FraudWorkerExtensions
{
    public const string ConsumerGroup = "fraud-worker";

    /// <summary>Registra tudo do worker. Usado pelo Program e pelos testes de integração.</summary>
    public static IServiceCollection AddFraudWorker(this IServiceCollection services, IConfiguration configuration)
    {
        var redisConnection = configuration.GetConnectionString("Redis")
            ?? throw new InvalidOperationException("Connection string 'Redis' não configurada.");
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(redisConnection);
            options.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(options);
        });

        services.Configure<FraudSettings>(configuration.GetSection(FraudSettings.SectionName));
        services.AddSingleton<IFraudCounters, RedisFraudCounters>();
        services.AddSingleton<IFraudDecisionStore, RedisFraudDecisionStore>();
        services.AddSingleton(TimeProvider.System);

        // A ORDEM de registro é a ordem de avaliação (ver FraudEngine)
        services.AddSingleton<IFraudRule, MaxAmountRule>();
        services.AddSingleton<IFraudRule, VelocityRule>();
        services.AddSingleton<IFraudRule, DailyLimitRule>();
        services.AddSingleton<FraudEngine>();

        services.AddKafkaConsumer<TransferRequestedV1, FraudCheckConsumer>(configuration, Topics.TransfersRequested, ConsumerGroup);
        return services;
    }
}
