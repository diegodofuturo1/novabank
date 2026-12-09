using Microsoft.AspNetCore.Hosting;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NovaBank.Testing;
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
        builder.UseSetting("Auth:Authority", TestTokens.Issuer);
        builder.UseSetting("Auth:Audience", TestTokens.Audience);

        // Os tokens vêm do emissor de teste (mesmas regras de validação, outra chave)
        builder.ConfigureTestServices(services =>
        {
            services.UseTestTokens();
            // Igual ao Development: erro de binding vira exceção (passa pelo GlobalExceptionHandler).
            // Sem isto, os testes não enxergariam como a API responde a JSON mal formado em dev.
            services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        });
    }

    /// <summary>Cliente HTTP que envia "Authorization: Bearer {token}" em toda requisição.</summary>
    public HttpClient CreateClient(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Cliente autenticado como um cliente novo (CPF aleatório, papel customer).</summary>
    public (HttpClient Client, string Cpf) CreateCustomer()
    {
        var cpf = CpfGenerator.Next();
        return (CreateClient(TestTokens.Customer(cpf)), cpf);
    }
}

/// <summary>Todos os testes da coleção compartilham a mesma API e o mesmo container (sobe uma vez só).</summary>
[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<AccountsApiFactory>
{
    public const string Name = "api";
}
