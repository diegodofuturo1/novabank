using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NovaBank.Testing;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace NovaBank.Transfers.IntegrationTests;

/// <summary>
/// Sobe a Transfers API em memória com as TRÊS dependências reais em containers descartáveis:
/// PostgreSQL (dados + outbox), Redis (idempotência) e Kafka (eventos). Testamos o fluxo inteiro:
/// HTTP → banco → outbox → Kafka.
/// </summary>
public sealed class TransfersApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("transfers")
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder("redis:7.4-alpine").Build();

    private readonly KafkaContainer _kafka = new KafkaBuilder("apache/kafka:4.0.0").Build();

    public string KafkaBootstrapServers => _kafka.GetBootstrapAddress();

    public KafkaTestClient Kafka { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        // Os três sobem em paralelo: bem mais rápido que um depois do outro
        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync(), _kafka.StartAsync());

        // Como no compose (kafka-init), os tópicos são criados explicitamente, com várias partições
        Kafka = new KafkaTestClient(KafkaBootstrapServers);
        await Kafka.CreateTopicsAsync(KafkaTestClient.AllTopics);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Task.WhenAll(_postgres.DisposeAsync().AsTask(), _redis.DisposeAsync().AsTask(), _kafka.DisposeAsync().AsTask());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:TransfersDb", _postgres.GetConnectionString());
        builder.UseSetting("ConnectionStrings:Redis", _redis.GetConnectionString());
        builder.UseSetting("Kafka:BootstrapServers", KafkaBootstrapServers);
        builder.UseSetting("Outbox:PollingIntervalMs", "200");
        builder.UseSetting("Kafka:Consumer:MaxAttempts", "2");
        builder.UseSetting("Kafka:Consumer:RetryBaseDelayMs", "50");
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
        builder.UseSetting("Auth:Authority", TestTokens.Issuer);
        builder.UseSetting("Auth:Audience", TestTokens.Audience);

        builder.ConfigureTestServices(services =>
        {
            services.UseTestTokens();
            // Igual ao Development: erro de binding vira exceção (passa pelo GlobalExceptionHandler).
            // Sem isto, os testes não enxergariam como a API responde a JSON mal formado em dev.
            services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        });
    }

    /// <summary>Cliente HTTP que envia "Authorization: Bearer {token}". O mesmo token = o mesmo usuário (sub).</summary>
    public HttpClient CreateClient(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public HttpClient CreateCustomer() => CreateClient(TestTokens.Customer("52998224725"));
}

[CollectionDefinition(Name)]
public sealed class ApiTestGroup : ICollectionFixture<TransfersApiFactory>
{
    public const string Name = "api";
}
