using System.Net;
using System.Net.Http.Json;
using NovaBank.Testing;

namespace NovaBank.Gateway.Tests;

public sealed class GatewayTests(GatewayFactory factory) : IClassFixture<GatewayFactory>
{
    private const string AccountsUrl = "/api/v1/accounts";
    private const string AllowedOrigin = "https://app.novabank.example";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Authenticated() => factory.CreateClient(TestTokens.Customer("52998224725", $"u{Guid.NewGuid():N}"));

    // ------------------------------------------------------------------ Roteamento

    [Fact]
    public async Task ComToken_EncaminhaParaOServicoComTokenECorrelationId()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{AccountsUrl}/123?page=2");
        request.Headers.Add("X-Correlation-Id", "fluxo-abc-12345");

        var response = await Authenticated().SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var echo = await response.Content.ReadFromJsonAsync<EchoResponse>(Ct);
        echo!.Path.Should().Be($"{AccountsUrl}/123");
        echo.Authorization.Should().StartWith("Bearer ");        // o serviço valida o token de novo
        echo.CorrelationId.Should().Be("fluxo-abc-12345");      // mesmo id nos logs dos dois lados
        response.Headers.GetValues("X-Correlation-Id").Should().ContainSingle("fluxo-abc-12345");
    }

    [Fact]
    public async Task Transferencias_EncaminhaParaOServicoComIdempotencyKey()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/transfers")
        {
            Content = JsonContent.Create(new { amount = 10 }),
        };
        request.Headers.Add("Idempotency-Key", "chave-gateway-0001");

        var response = await Authenticated().SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var echo = await response.Content.ReadFromJsonAsync<EchoResponse>(Ct);
        echo!.Path.Should().Be("/api/v1/transfers");
        echo.IdempotencyKey.Should().Be("chave-gateway-0001");
    }

    [Fact]
    public async Task Extrato_EncaminhaComAQueryString()
    {
        var response = await Authenticated().GetAsync("/api/v1/statements/conta-1?pageSize=10&cursor=abc", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var echo = await response.Content.ReadFromJsonAsync<EchoResponse>(Ct);
        echo!.Path.Should().Be("/api/v1/statements/conta-1");
        echo.Query.Should().Be("?pageSize=10&cursor=abc");
    }

    [Fact]
    public async Task Hub_TokenNaQueryString_EAceitoSoNasRotasDeHub()
    {
        // WebSocket no navegador não manda header: o cliente SignalR põe o token em ?access_token=
        var token = Uri.EscapeDataString(TestTokens.Customer("52998224725", $"u{Guid.NewGuid():N}"));
        var anonymous = factory.CreateClient();

        var hub = await anonymous.PostAsync($"/hubs/notifications/negotiate?negotiateVersion=1&access_token={token}", null, Ct);
        var api = await anonymous.GetAsync($"/api/v1/notifications?access_token={token}", Ct);

        hub.StatusCode.Should().Be(HttpStatusCode.OK);
        (await hub.Content.ReadFromJsonAsync<EchoResponse>(Ct))!.Path.Should().Be("/hubs/notifications/negotiate");
        api.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "fora de /hubs, token na URL vazaria em logs e no Referer");
    }

    [Fact]
    public async Task SemCorrelationId_GatewayCriaUmEEnviaAoServico()
    {
        var response = await Authenticated().GetAsync(AccountsUrl, Ct);

        var echo = await response.Content.ReadFromJsonAsync<EchoResponse>(Ct);
        Guid.TryParse(echo!.CorrelationId, out _).Should().BeTrue();
        response.Headers.GetValues("X-Correlation-Id").Single().Should().Be(echo.CorrelationId);
    }

    [Fact]
    public async Task RotaDesconhecida_Retorna404SemChegarAoServico()
    {
        var response = await Authenticated().GetAsync("/api/v1/admin/secret", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ------------------------------------------------------------------ Autenticação

    [Fact]
    public async Task SemToken_Retorna401NoGateway()
    {
        var response = await factory.CreateClient().GetAsync(AccountsUrl, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    [Fact]
    public async Task TokenFalsificado_Retorna401()
    {
        var token = TestTokens.Create("ana", "52998224725", ["customer"], forged: true);

        var response = await factory.CreateClient(token).GetAsync(AccountsUrl, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task HealthCheck_EhPublico()
    {
        var response = await factory.CreateClient().GetAsync("/health/live", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ------------------------------------------------------------------ CORS

    [Fact]
    public async Task Preflight_DeOrigemPermitida_LiberaMetodoEHeaders()
    {
        var response = await Preflight(AllowedOrigin);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().ContainSingle(AllowedOrigin);
        string.Join(',', response.Headers.GetValues("Access-Control-Allow-Headers")).ToLowerInvariant()
            .Should().Contain("authorization").And.Contain("idempotency-key");
    }

    [Fact]
    public async Task Preflight_DeOrigemDesconhecida_NaoRecebeLiberacao()
    {
        var response = await Preflight("https://site-malicioso.example");

        response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
    }

    // ------------------------------------------------------------------ Headers

    [Fact]
    public async Task Respostas_TrazemHeadersDeSeguranca()
    {
        var response = await factory.CreateClient().GetAsync(AccountsUrl, Ct);

        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle("nosniff");
        response.Headers.GetValues("X-Frame-Options").Should().ContainSingle("DENY");
        response.Headers.GetValues("Referrer-Policy").Should().ContainSingle("no-referrer");
        response.Headers.Contains("Server").Should().BeFalse();
    }

    private Task<HttpResponseMessage> Preflight(string origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, AccountsUrl);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,idempotency-key");
        return factory.CreateClient().SendAsync(request, Ct);
    }
}
