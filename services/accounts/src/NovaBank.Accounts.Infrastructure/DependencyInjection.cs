using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Infrastructure.Persistence;
using NovaBank.Accounts.Infrastructure.Persistence.Queries;
using NovaBank.Accounts.Infrastructure.Persistence.Repositories;

namespace NovaBank.Accounts.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "AccountsDb";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' não configurada.");

        services.AddDbContext<AccountsDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql.EnableRetryOnFailure(maxRetryCount: 3))
            .UseSnakeCaseNamingConvention()); // HolderName → holder_name (padrão do PostgreSQL)

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AccountsDbContext>());
        services.AddScoped<IAccountRepository, AccountRepository>();
        services.AddScoped<IAccountNumberGenerator, AccountNumberGenerator>();
        services.AddScoped<IAccountQueries, AccountQueries>();

        return services;
    }
}
