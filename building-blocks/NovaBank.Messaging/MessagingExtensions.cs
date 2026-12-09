using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NovaBank.Messaging.Kafka;
using NovaBank.Messaging.Outbox;

namespace NovaBank.Messaging;

public static class MessagingExtensions
{
    /// <summary>Produtor Kafka (singleton) + publisher do outbox do <typeparamref name="TContext"/>.</summary>
    public static IServiceCollection AddOutboxPublishing<TContext>(this IServiceCollection services, IConfiguration configuration)
        where TContext : DbContext
    {
        services.Configure<KafkaSettings>(configuration.GetSection(KafkaSettings.SectionName));
        services.Configure<OutboxSettings>(configuration.GetSection(OutboxSettings.SectionName));
        services.AddSingleton<IMessageProducer, KafkaProducer>();
        services.AddSingleton<OutboxPublisher<TContext>>();
        services.AddHostedService(sp => sp.GetRequiredService<OutboxPublisher<TContext>>());
        services.AddSingleton(TimeProvider.System);
        return services;
    }
}
