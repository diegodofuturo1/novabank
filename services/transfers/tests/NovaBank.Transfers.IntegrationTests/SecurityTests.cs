using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NovaBank.Testing;

namespace NovaBank.Transfers.IntegrationTests;

/// <summary>Autenticação (401), papel (403) e autorização por recurso (404 para quem não é dono).</summary>
[Collection(ApiTestGroup.Name)]
public sealed class SecurityTests(TransfersApiFactory factory)
{
    private const string Route = "/api/v1/transfers";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static HttpRequestMessage Post() => new(HttpMethod.Post, Route)
    {
        Content = JsonContent.Create(new { sourceAccountId = Guid.NewGuid(), destinationAccountId = Guid.NewGuid(), amount = 10m }),
        Headers = { { "Idempotency-Key", Guid.NewGuid().ToString() } },
    };

    private static async Task<string> CreateTransferAsync(HttpClient owner)
    {
        var response = await owner.SendAsync(Post(), Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        return response.Headers.Location!.ToString();
    }

    [Fact]
    public async Task SemToken_Retorna401()
    {
        var response = await factory.CreateClient().SendAsync(Post(), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task TokenFalsificado_Retorna401()
    {
        var client = factory.CreateClient(TestTokens.Create("x", "52998224725", ["customer"], forged: true));

        var response = await client.SendAsync(Post(), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SemPapelCustomer_Retorna403()
    {
        var client = factory.CreateClient(TestTokens.Create("x", "52998224725", roles: []));

        var response = await client.SendAsync(Post(), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ClienteSemCpf_Retorna403()
    {
        var client = factory.CreateClient(TestTokens.Create("x", cpf: null, ["customer"]));

        var response = await client.SendAsync(Post(), Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        json.RootElement.GetProperty("code").GetString().Should().Be("transfer.requester_without_cpf");
    }

    [Fact]
    public async Task OutroClienteConsultando_Retorna404()
    {
        var location = await CreateTransferAsync(factory.CreateClient(TestTokens.Customer("52998224725", "ana")));

        var response = await factory.CreateClient(TestTokens.Customer("11144477735", "bruno")).GetAsync(location, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound, "não revela nem que a transferência existe (anti-BOLA)");
    }

    [Fact]
    public async Task AdminConsultando_Retorna200()
    {
        var location = await CreateTransferAsync(factory.CreateClient(TestTokens.Customer("52998224725", "ana")));

        var response = await factory.CreateClient(TestTokens.Admin()).GetAsync(location, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task HealthLive_EPublico()
    {
        var response = await factory.CreateClient().GetAsync("/health/live", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
