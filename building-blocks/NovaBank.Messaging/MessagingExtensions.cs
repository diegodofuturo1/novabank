using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NovaBank.Messaging.Kafka;
using NovaBank.Messaging.Outbox;

namespace NovaBank.Messaging;

public static class MessagingExtensions
{
    /// <summary>Produtor Kafka (singleton). Seguro chamar mais de uma vez.</summary>
    public static IServiceCollection AddKafkaProducer(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<KafkaSettings>(configuration.GetSection(KafkaSettings.SectionName));
        services.TryAddSingleton<IMessageProducer, KafkaProducer>();
        services.TryAddSingleton(TimeProvider.System);
        return services;
    }

    /// <summary>Produtor Kafka + publisher do outbox do <typeparamref name="TContext"/>.</summary>
    public static IServiceCollection AddOutboxPublishing<TContext>(this IServiceCollection services, IConfiguration configuration)
        where TContext : DbContext
    {
        services.AddKafkaProducer(configuration);
        services.Configure<OutboxSettings>(configuration.GetSection(OutboxSettings.SectionName));
        services.AddSingleton<OutboxPublisher<TContext>>();
        services.AddHostedService(sp => sp.GetRequiredService<OutboxPublisher<TContext>>());
        return services;
    }

    /// <summary>
    /// Consome <paramref name="topic"/> no grupo <paramref name="groupId"/>, entregando cada evento ao
    /// <typeparamref name="THandler"/>. Consumidores de grupos diferentes recebem TODAS as mensagens;
    /// réplicas do mesmo grupo DIVIDEM as partições entre si.
    /// </summary>
    public static IServiceCollection AddKafkaConsumer<TEvent, THandler>(
        this IServiceCollection services, IConfiguration configuration, string topic, string groupId)
        where TEvent : class
        where THandler : class, IIntegrationEventConsumer<TEvent>
    {
        services.AddKafkaProducer(configuration); // o dead letter usa o produtor
        services.Configure<KafkaConsumerSettings>(configuration.GetSection(KafkaConsumerSettings.SectionName));
        services.AddScoped<IIntegrationEventConsumer<TEvent>, THandler>();

        // Registro direto (e não AddHostedService) para permitir vários consumidores do mesmo tipo de evento
        services.AddSingleton<IHostedService>(sp => new KafkaConsumerService<TEvent>(
            topic,
            groupId,
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IMessageProducer>(),
            sp.GetRequiredService<IOptions<KafkaSettings>>(),
            sp.GetRequiredService<IOptions<KafkaConsumerSettings>>(),
            sp.GetRequiredService<ILogger<KafkaConsumerService<TEvent>>>()));
        return services;
    }
}
