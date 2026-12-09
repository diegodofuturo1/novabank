using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging;
using NovaBank.Notifications.Api.Delivery;
using NovaBank.Notifications.Api.Dispatching;
using NovaBank.Notifications.Api.Persistence;
using NovaBank.Notifications.Api.Rabbit;

namespace NovaBank.Notifications.Api;

public static class NotificationsServiceExtensions
{
    public const string ConnectionStringName = "NotificationsDb";

    public static IServiceCollection AddNotifications(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' não configurada.");

        services.TryAddTimeProvider();
        services.AddDbContext<NotificationsDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 3))
            .UseSnakeCaseNamingConvention());
        services.AddScoped<ContactRegistry>();

        // RabbitMQ: conexão, topologia (antes dos workers!), publicador e workers
        services.Configure<RabbitSettings>(configuration.GetSection(RabbitSettings.SectionName));
        services.AddSingleton<RabbitConnection>();
        services.AddSingleton<RabbitPublisher>();
        services.AddSingleton<ICommandBus>(sp => sp.GetRequiredService<RabbitPublisher>());
        services.AddSingleton<DeadLetterAdmin>();
        services.AddHostedService<RabbitTopologyInitializer>();
        services.AddRabbitWorker<SendEmailCommand, SendEmailHandler>(RabbitTopology.EmailQueue);
        services.AddRabbitWorker<PushNotificationCommand, PushNotificationHandler>(RabbitTopology.PushQueue);

        // Entrega
        services.Configure<SmtpSettings>(configuration.GetSection(SmtpSettings.SectionName));
        services.AddSingleton<IEmailSender, MailKitEmailSender>();
        services.AddSignalR();
        services.AddSingleton<IUserIdProvider, SubjectUserIdProvider>();

        // Kafka → Dispatcher (um grupo por evento: cada um avança no seu ritmo)
        services.AddScoped<NotificationDispatcher>();
        services.AddKafkaConsumer<TransferCompletedV1, TransferCompletedNotifier>(
            configuration, Topics.TransfersCompleted, TransferCompletedNotifier.ConsumerGroup);
        services.AddKafkaConsumer<TransferRejectedV1, TransferRejectedNotifier>(
            configuration, Topics.TransfersRejected, TransferRejectedNotifier.ConsumerGroup);

        return services;
    }

    private static void TryAddTimeProvider(this IServiceCollection services)
    {
        if (services.All(s => s.ServiceType != typeof(TimeProvider)))
        {
            services.AddSingleton(TimeProvider.System);
        }
    }

    private static IServiceCollection AddRabbitWorker<TCommand, THandler>(this IServiceCollection services, string queue)
        where THandler : class, ICommandHandler<TCommand>
    {
        services.AddScoped<ICommandHandler<TCommand>, THandler>();
        services.AddSingleton<IHostedService>(sp => new RabbitConsumerService<TCommand>(
            queue,
            sp.GetRequiredService<RabbitConnection>(),
            sp.GetRequiredService<RabbitPublisher>(),
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IOptions<RabbitSettings>>(),
            sp.GetRequiredService<ILogger<RabbitConsumerService<TCommand>>>()));
        return services;
    }
}

/// <summary>Readiness: a conexão com o RabbitMQ está aberta?</summary>
internal sealed class RabbitHealthCheck(RabbitConnection connection) : Microsoft.Extensions.Diagnostics.HealthChecks.IHealthCheck
{
    public Task<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult> CheckHealthAsync(
        Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(connection.IsOpen
            ? Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy()
            : Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy("Sem conexão com o RabbitMQ."));
}
