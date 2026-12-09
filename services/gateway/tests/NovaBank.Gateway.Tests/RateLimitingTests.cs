using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using NovaBank.Testing;

namespace NovaBank.Gateway.Tests;

/// <summary>Balde de 3 fichas que quase não recarrega: a 4ª requisição seguida é barrada.</summary>
public sealed class RateLimitingTests : IAsyncLifetime
{
    private readonly GatewayFactory _factory = new() { TokenLimit = 3 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _factory.InitializeAsync();

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task AcimaDoLimite_Retorna429ComRetryAfter()
    {
        var client = _factory.CreateClient(TestTokens.Customer("52998224725", "apressado"));

        for (var i = 0; i < 3; i++)
        {
            (await client.GetAsync("/api/v1/accounts", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var blocked = await client.GetAsync("/api/v1/accounts", Ct);

        blocked.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        blocked.Headers.RetryAfter.Should().NotBeNull();
        var problem = await blocked.Content.ReadFromJsonAsync<ProblemDetails>(Ct);
        problem!.Extensions["code"]!.ToString().Should().Be("gateway.rate_limited");
    }

    [Fact]
    public async Task LimiteEhPorUsuario_OutroUsuarioNaoEhAfetado()
    {
        var abusivo = _factory.CreateClient(TestTokens.Customer("52998224725", "robo"));
        for (var i = 0; i < 4; i++)
        {
            await abusivo.GetAsync("/api/v1/accounts", Ct);
        }

        var outro = _factory.CreateClient(TestTokens.Customer("11144477735", "pessoa"));

        (await outro.GetAsync("/api/v1/accounts", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
