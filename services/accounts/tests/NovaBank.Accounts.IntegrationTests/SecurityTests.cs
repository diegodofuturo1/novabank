using System.Net;
using System.Net.Http.Json;
using NovaBank.Accounts.Application.Accounts;
using NovaBank.Testing;

namespace NovaBank.Accounts.IntegrationTests;

/// <summary>
/// Segurança ponta a ponta na API real (pipeline completo + PostgreSQL):
/// quem entra (autenticação), o que cada um enxerga e faz (autorização) e os headers de resposta.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class SecurityTests(AccountsApiFactory factory)
{
    private const string BaseUrl = "/api/v1/accounts";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---------------------------------------------------------------- Autenticação (401)

    [Fact]
    public async Task SemToken_Retorna401ComProblemDetails()
    {
        var response = await factory.CreateClient().GetAsync(BaseUrl, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().StartWith("Bearer");
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    public static TheoryData<string, string> TokensInvalidos => new()
    {
        { "expirado", TestTokens.Create("ana", CpfGenerator.Next(), ["customer"], expires: DateTime.UtcNow.AddMinutes(-5)) },
        { "assinatura falsa", TestTokens.Create("ana", CpfGenerator.Next(), ["customer"], forged: true) },
        { "outra audiência", TestTokens.Create("ana", CpfGenerator.Next(), ["customer"], audience: "outra-api") },
        { "não é JWT", "abc.def.ghi" },
    };

    [Theory]
    [MemberData(nameof(TokensInvalidos))]
    public async Task TokenInvalido_Retorna401(string caso, string token)
    {
        var response = await factory.CreateClient(token).GetAsync(BaseUrl, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, caso);
    }

    // ------------------------------------------------- Autorização por papel (403)

    [Fact]
    public async Task UsuarioSemPapelCustomer_NaoAbreConta()
    {
        var cpf = CpfGenerator.Next();
        var client = factory.CreateClient(TestTokens.Create("visitante", cpf, roles: []));

        var response = await client.PostAsJsonAsync(BaseUrl, new { cpf, holderName = "Sem Papel" }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ------------------------------------------- Autorização por recurso (BOLA/IDOR)

    [Fact]
    public async Task Cliente_NaoEnxergaContaDeOutroCliente()
    {
        var (ana, _) = await NewCustomerWithAccountAsync();
        var (bruno, contaDoBruno) = await NewCustomerWithAccountAsync();

        (await bruno.GetAsync($"{BaseUrl}/{contaDoBruno.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Ana troca o id na URL: para ela a conta "não existe" (não confirma que o id é válido)
        (await ana.GetAsync($"{BaseUrl}/{contaDoBruno.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var saque = await ana.PostAsJsonAsync($"{BaseUrl}/{contaDoBruno.Id}/withdrawals", new { amount = 1m }, Ct);
        saque.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cliente_NaoAbreContaNoCpfDeOutraPessoa()
    {
        var (client, _) = factory.CreateCustomer();

        var response = await client.PostAsJsonAsync(BaseUrl, new { cpf = CpfGenerator.Next(), holderName = "Outra Pessoa" }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await ProblemCodeShouldBe(response, "access.open_for_another_cpf");
    }

    [Fact]
    public async Task Cliente_ListagemSempreTrazSoAsProprias_EFiltroDeOutroCpfEh403()
    {
        var (ana, contaDaAna) = await NewCustomerWithAccountAsync();
        await NewCustomerWithAccountAsync();

        var page = await ana.GetFromJsonAsync<PagedResult<AccountResponse>>(BaseUrl, Ct);
        page!.Items.Should().ContainSingle().Which.Id.Should().Be(contaDaAna.Id);

        var outro = await ana.GetAsync($"{BaseUrl}?cpf={CpfGenerator.Next()}", Ct);
        outro.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await ProblemCodeShouldBe(outro, "access.list_another_cpf");
    }

    [Fact]
    public async Task Admin_EnxergaQualquerConta_MasNaoMovimentaContaAlheia()
    {
        var (_, contaDoCliente) = await NewCustomerWithAccountAsync();
        var admin = factory.CreateClient(TestTokens.Admin());

        (await admin.GetAsync($"{BaseUrl}/{contaDoCliente.Id}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        var deposito = await admin.PostAsJsonAsync($"{BaseUrl}/{contaDoCliente.Id}/deposits", new { amount = 10m }, Ct);
        deposito.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await ProblemCodeShouldBe(deposito, "access.not_owner");
    }

    // ---------------------------------------------------------------- Headers

    [Fact]
    public async Task Respostas_TrazemHeadersDeSegurancaECorrelationId()
    {
        var (client, _) = factory.CreateCustomer();
        using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl);
        request.Headers.Add("X-Correlation-Id", "teste-correlacao-123");

        var response = await client.SendAsync(request, Ct);

        response.Headers.GetValues("X-Correlation-Id").Should().ContainSingle("teste-correlacao-123");
        response.Headers.GetValues("X-Content-Type-Options").Should().ContainSingle("nosniff");
        response.Headers.GetValues("Content-Security-Policy").Single().Should().Contain("default-src 'none'");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
    }

    [Theory]
    [InlineData("curto")]                          // menor que 8 caracteres
    [InlineData("tem espaco; e <script>")]         // caracteres fora do permitido
    public async Task CorrelationIdForaDoFormato_EhSubstituidoPorUmNovo(string valorRecebido)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.TryAddWithoutValidation("X-Correlation-Id", valorRecebido);

        var response = await factory.CreateClient().SendAsync(request, Ct);

        var devolvido = response.Headers.GetValues("X-Correlation-Id").Single();
        devolvido.Should().NotBe(valorRecebido);
        Guid.TryParse(devolvido, out _).Should().BeTrue();
    }

    private async Task<(HttpClient Client, AccountResponse Account)> NewCustomerWithAccountAsync()
    {
        var (client, cpf) = factory.CreateCustomer();
        var response = await client.PostAsJsonAsync(BaseUrl, new { cpf, holderName = "Cliente" }, Ct);
        response.EnsureSuccessStatusCode();
        return (client, (await response.Content.ReadFromJsonAsync<AccountResponse>(Ct))!);
    }

    private static async Task ProblemCodeShouldBe(HttpResponseMessage response, string code)
    {
        var problem = await response.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>(Ct);
        problem!.Extensions["code"]!.ToString().Should().Be(code);
    }
}
