using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NovaBank.Accounts.Application.Accounts;
using NovaBank.Testing;

namespace NovaBank.Accounts.IntegrationTests;

/// <summary>Fluxos de negócio da API, cada teste autenticado como um cliente novo (CPF próprio).</summary>
[Collection(ApiTestGroup.Name)]
public sealed class AccountsApiTests
{
    private const string BaseUrl = "/api/v1/accounts";
    private readonly AccountsApiFactory _factory;
    private readonly HttpClient _client;
    private readonly string _cpf;

    public AccountsApiTests(AccountsApiFactory factory)
    {
        _factory = factory;
        (_client, _cpf) = factory.CreateCustomer();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FluxoCompleto_AbrirDepositarSacarConsultar()
    {
        var created = await _client.PostAsJsonAsync(BaseUrl, new { cpf = _cpf, holderName = "Ana Souza" }, Ct);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var account = await Read<AccountResponse>(created);
        created.Headers.Location!.ToString().Should().EndWith($"{BaseUrl}/{account.Id}");
        account.Balance.Should().Be(0);
        account.HolderCpf.Should().StartWith("***.");

        var deposit = await _client.PostAsJsonAsync($"{BaseUrl}/{account.Id}/deposits", new { amount = 1500.00m }, Ct);
        deposit.StatusCode.Should().Be(HttpStatusCode.OK);

        var withdraw = await _client.PostAsJsonAsync($"{BaseUrl}/{account.Id}/withdrawals", new { amount = 200.50m }, Ct);
        (await Read<BalanceResponse>(withdraw)).Balance.Should().Be(1299.50m);

        var fetched = await _client.GetFromJsonAsync<AccountResponse>($"{BaseUrl}/{account.Id}", Ct);
        fetched!.Balance.Should().Be(1299.50m);
        fetched.Number.Should().MatchRegex(@"^\d{8}-\d$");
    }

    [Fact]
    public async Task AbrirConta_ComCpfDuplicado_Retorna409()
    {
        await _client.PostAsJsonAsync(BaseUrl, new { cpf = _cpf, holderName = "Primeira" }, Ct);

        var response = await _client.PostAsJsonAsync(BaseUrl, new { cpf = _cpf, holderName = "Segunda" }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ReadProblem(response)).Extensions["code"]!.ToString().Should().Be("account.cpf_already_has_account");
    }

    [Fact]
    public async Task AbrirConta_ComCamposVazios_Retorna400ComErrosPorCampo()
    {
        var response = await _client.PostAsJsonAsync(BaseUrl, new { cpf = "", holderName = "" }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(Ct);
        problem!.Errors.Keys.Should().BeEquivalentTo("cpf", "holderName");
    }

    [Fact]
    public async Task Sacar_SemSaldo_Retorna422()
    {
        var account = await OpenAccountAsync();

        var response = await _client.PostAsJsonAsync($"{BaseUrl}/{account.Id}/withdrawals", new { amount = 1m }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ReadProblem(response)).Extensions["code"]!.ToString().Should().Be("account.insufficient_funds");
    }

    [Fact]
    public async Task ConsultarConta_Inexistente_Retorna404()
    {
        var response = await _client.GetAsync($"{BaseUrl}/{Guid.NewGuid()}", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Listar_AdminFiltrandoPorCpfFormatado_RetornaSomenteAConta()
    {
        var admin = _factory.CreateClient(TestTokens.Admin());
        var cpf = CpfGenerator.Next();
        await admin.PostAsJsonAsync(BaseUrl, new { cpf, holderName = "Cliente A" }, Ct);
        await admin.PostAsJsonAsync(BaseUrl, new { cpf = CpfGenerator.Next(), holderName = "Cliente B" }, Ct);
        var formatted = $"{cpf[..3]}.{cpf[3..6]}.{cpf[6..9]}-{cpf[9..]}";

        var page = await admin.GetFromJsonAsync<PagedResult<AccountResponse>>($"{BaseUrl}?cpf={formatted}", Ct);

        page!.TotalCount.Should().Be(1);
        page.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task SaquesSimultaneos_ConcorrenciaOtimistaImpedeSaldoNegativo()
    {
        var account = await OpenAccountAsync();
        await _client.PostAsJsonAsync($"{BaseUrl}/{account.Id}/deposits", new { amount = 100m }, Ct);

        // 10 saques de 100 ao mesmo tempo: no máximo UM pode ser aprovado.
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            _client.PostAsJsonAsync($"{BaseUrl}/{account.Id}/withdrawals", new { amount = 100m }, Ct)));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        responses.Where(r => r.StatusCode != HttpStatusCode.OK)
            .Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict || r.StatusCode == HttpStatusCode.UnprocessableEntity);

        var final = await _client.GetFromJsonAsync<AccountResponse>($"{BaseUrl}/{account.Id}", Ct);
        final!.Balance.Should().Be(0);
    }

    [Theory]
    [InlineData("""{ "amount": "100" }""")]  // número como texto: o contrato é estrito (JsonNumberHandling.Strict)
    [InlineData("""{ "amount": 10 """)]      // JSON malformado
    public async Task Deposito_ComCorpoInvalido_Retorna400(string body)
    {
        var account = await OpenAccountAsync();

        using var content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        var response = await _client.PostAsync($"{BaseUrl}/{account.Id}/deposits", content, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthChecks_SaoPublicosERetornamHealthy(string url)
    {
        var response = await _factory.CreateClient().GetAsync(url, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Be("Healthy");
    }

    [Fact]
    public async Task BuscarDestinatario_DeOutroCliente_RetornaSoIdENomeMascarado()
    {
        var (otherClient, otherCpf) = _factory.CreateCustomer();
        var created = await otherClient.PostAsJsonAsync(BaseUrl, new { cpf = otherCpf, holderName = "Bruno Lima Santos" }, Ct);
        var recipient = await Read<AccountResponse>(created);

        // Sem hífen também vale: o usuário digita como quiser
        var response = await _client.GetAsync(
            $"{BaseUrl}/recipient?branch={recipient.Branch}&number={recipient.Number.Replace("-", "", StringComparison.Ordinal)}", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(Ct);
        body.Should().Contain(recipient.Id.ToString()).And.Contain("\"holderName\":\"Bruno L. S.\"");
        body.Should().NotContain("balance").And.NotContain("Cpf", "não expõe saldo nem CPF de terceiros");
    }

    [Fact]
    public async Task BuscarDestinatario_Inexistente_Retorna404()
    {
        var response = await _client.GetAsync($"{BaseUrl}/recipient?branch=0001&number=99999999-0", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ReadProblem(response)).Extensions["code"]!.ToString().Should().Be("account.recipient_not_found");
    }

    [Fact]
    public async Task BuscarDestinatario_DigitoVerificadorErrado_Retorna400()
    {
        var response = await _client.GetAsync($"{BaseUrl}/recipient?branch=0001&number=00000001-8", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<HttpValidationProblemDetails>(Ct);
        problem!.Errors.Keys.Should().Contain("number");
    }

    private async Task<AccountResponse> OpenAccountAsync()
    {
        var response = await _client.PostAsJsonAsync(BaseUrl, new { cpf = _cpf, holderName = "Cliente Teste" }, Ct);
        response.EnsureSuccessStatusCode();
        return await Read<AccountResponse>(response);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Ct))!;

    private static Task<ProblemDetails> ReadProblem(HttpResponseMessage response) => Read<ProblemDetails>(response);
}
