using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;

namespace NovaBank.Accounts.IntegrationTests;

/// <summary>
/// Sobe a API inteira em memória (WebApplicationFactory) apontando para um PostgreSQL REAL
/// criado pelo Testcontainers num container Docker descartável. Nada de banco em memória "fake":
/// testamos SQL, migrations, constraints e concorrência de verdade.
/// </summary>
public sealed class AccountsApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("accounts")
        .Build();

    public async ValueTask InitializeAsync() => await _postgres.StartAsync();

    public override async ValueTask DisposeAsync()
    {
        await _postgres.DisposeAsync();
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:AccountsDb", _postgres.GetConnectionString());
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
    }
}

/// <summary>Todos os testes da coleção compartilham a mesma API e o mesmo container (sobe uma vez só).</summary>
[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<AccountsApiFactory>
{
    public const string Name = "api";
}
