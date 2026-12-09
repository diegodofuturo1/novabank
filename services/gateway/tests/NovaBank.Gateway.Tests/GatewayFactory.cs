using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NovaBank.Testing;

namespace NovaBank.Gateway.Tests;

/// <summary>O que o serviço falso recebeu do gateway.</summary>
public sealed record EchoResponse(string Path, string? CorrelationId, string? Authorization, string? ForwardedFor, string? IdempotencyKey, string? Query = null);

/// <summary>
/// Gateway real em memória + um "serviço de contas" falso rodando no Kestrel (porta livre).
/// O falso só devolve o que recebeu: assim o teste vê exatamente o que o gateway encaminhou.
/// </summary>
public sealed class GatewayFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private WebApplication? _backend;

    /// <summary>Tamanho do balde de rate limit (os testes de limite criam uma factory com valor baixo).</summary>
    public int TokenLimit { get; init; } = 1000;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _backend = builder.Build();
        _backend.Map("/{**path}", (HttpContext context) => Results.Json(new EchoResponse(
            context.Request.Path,
            context.Request.Headers["X-Correlation-Id"].FirstOrDefault(),
            context.Request.Headers.Authorization.FirstOrDefault(),
            context.Request.Headers["X-Forwarded-For"].FirstOrDefault(),
            context.Request.Headers["Idempotency-Key"].FirstOrDefault(),
            context.Request.QueryString.Value)));
        await _backend.StartAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        if (_backend is not null)
        {
            await _backend.DisposeAsync();
        }

        await base.DisposeAsync();
    }

    private string BackendAddress => _backend!.Services.GetRequiredService<IServer>()
        .Features.Get<IServerAddressesFeature>()!.Addresses.First();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Auth:Authority", TestTokens.Issuer);
        builder.UseSetting("Auth:Audience", TestTokens.Audience);
        builder.UseSetting("Cors:AllowedOrigins:0", "https://app.novabank.example");
        builder.UseSetting("RateLimiting:TokenLimit", TokenLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("RateLimiting:TokensPerPeriod", "1");
        builder.UseSetting("RateLimiting:ReplenishmentPeriodSeconds", "60");
        builder.UseSetting("ReverseProxy:Clusters:accounts:Destinations:primary:Address", BackendAddress);
        builder.UseSetting("ReverseProxy:Clusters:transfers:Destinations:primary:Address", BackendAddress);
        builder.UseSetting("ReverseProxy:Clusters:statement:Destinations:primary:Address", BackendAddress);
        builder.UseSetting("ReverseProxy:Clusters:notifications:Destinations:primary:Address", BackendAddress);
        builder.ConfigureTestServices(services => services.UseTestTokens());
    }

    public HttpClient CreateClient(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
