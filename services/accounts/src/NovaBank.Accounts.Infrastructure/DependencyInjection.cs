using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Infrastructure.Messaging;
using NovaBank.Accounts.Infrastructure.Persistence;
using NovaBank.Accounts.Infrastructure.Persistence.Queries;
using NovaBank.Accounts.Infrastructure.Persistence.Repositories;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging;

namespace NovaBank.Accounts.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "AccountsDb";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' não configurada.");

        // Correlation id fora de requisições HTTP (consumidores); a API registra o seu, que lê o header
        services.TryAddSingleton<ICorrelationIdProvider, AmbientCorrelationIdProvider>();
        services.AddSingleton<AccountEventsOutboxInterceptor>();

        services.AddDbContext<AccountsDbContext>((sp, options) => options
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 3))
            .UseSnakeCaseNamingConvention() // HolderName → holder_name (padrão do PostgreSQL)
            .AddInterceptors(sp.GetRequiredService<AccountEventsOutboxInterceptor>())); // livro-razão → outbox

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AccountsDbContext>());
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IAccountNumberGenerator, AccountNumberGenerator>();
        services.AddScoped<IAccountQueries, AccountQueries>();

        // Saga de transferência: consome transfers.approved e publica o desfecho pelo outbox
        services.AddScoped<ITransferOutcomePublisher, TransferOutcomePublisher>();
        services.AddOutboxPublishing<AccountsDbContext>(configuration);
        services.AddKafkaConsumer<TransferApprovedV1, TransferApprovedConsumer>(
            configuration, Topics.TransfersApproved, groupId: "accounts-transfer-executor");

        return services;
    }
}
