using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Testing;
using Testcontainers.Kafka;
using Testcontainers.MongoDb;

namespace NovaBank.Statement.Tests;

/// <summary>Statement API em memória com MongoDB e Kafka reais (containers descartáveis).</summary>
public sealed class StatementApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MongoDbContainer _mongo = new MongoDbBuilder("mongo:8.0").Build();

    private readonly KafkaContainer _kafka = new KafkaBuilder("apache/kafka:4.0.0").Build();

    public KafkaTestClient Kafka { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_mongo.StartAsync(), _kafka.StartAsync());
        Kafka = new KafkaTestClient(_kafka.GetBootstrapAddress());
        await Kafka.CreateTopicsAsync(KafkaTestClient.AllTopics);
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Task.WhenAll(_mongo.DisposeAsync().AsTask(), _kafka.DisposeAsync().AsTask());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // Sem nome de banco na string do container: o serviço usa o padrão "statement"
        builder.UseSetting("ConnectionStrings:StatementDb", _mongo.GetConnectionString());
        builder.UseSetting("Kafka:BootstrapServers", _kafka.GetBootstrapAddress());
        builder.UseSetting("Kafka:Consumer:MaxAttempts", "2");
        builder.UseSetting("Kafka:Consumer:RetryBaseDelayMs", "50");
        builder.UseSetting("Auth:Authority", TestTokens.Issuer);
        builder.UseSetting("Auth:Audience", TestTokens.Audience);

        builder.ConfigureTestServices(services =>
        {
            services.UseTestTokens();
            services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        });
    }

    public HttpClient CreateClient(string? token)
    {
        var client = CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }
}

[CollectionDefinition(Name)]
public sealed class StatementTestGroup : ICollectionFixture<StatementApiFactory>
{
    public const string Name = "statement";
}

/// <summary>
/// Fluxo completo do lado de leitura: o teste faz o papel da Accounts, publicando em accounts.events,
/// e lê o resultado pela API, como o frontend faria.
/// </summary>
[Collection(StatementTestGroup.Name)]
public sealed class StatementApiTests(StatementApiFactory factory)
{
    private const string AnaCpf = "52998224725";
    private const string BrunoCpf = "11144477735";

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Ana => factory.CreateClient(TestTokens.Customer(AnaCpf));

    private async Task<Guid> OpenAccountAsync(string cpf = AnaCpf)
    {
        var accountId = Guid.CreateVersion7();
        await factory.Kafka.PublishAsync(Topics.AccountsEvents, accountId.ToString(), new EventEnvelope<AccountOpenedV1>(
            Guid.NewGuid(), AccountOpenedV1.EventType, 1, T0, "corr-statement",
            new AccountOpenedV1(accountId, "0001", "000001-9", "Ana Souza", cpf, "BRL", T0)));
        return accountId;
    }

    private Task<EventEnvelope<AccountEntryPostedV1>> PostAsync(
        Guid accountId, string kind, decimal amount, decimal balanceAfter, DateTimeOffset at, Guid? id = null, string? counterpart = null) =>
        PostAsync(accountId, new EventEnvelope<AccountEntryPostedV1>(
            id ?? Guid.CreateVersion7(), AccountEntryPostedV1.EventType, 1, at, "corr-statement",
            new AccountEntryPostedV1(accountId, kind, amount, balanceAfter, "BRL",
                counterpart is null ? null : Guid.NewGuid(), counterpart is null ? null : Guid.NewGuid(), counterpart, at)));

    private async Task<EventEnvelope<AccountEntryPostedV1>> PostAsync(Guid accountId, EventEnvelope<AccountEntryPostedV1> envelope)
    {
        await factory.Kafka.PublishAsync(Topics.AccountsEvents, accountId.ToString(), envelope);
        return envelope;
    }

    /// <summary>A projeção é assíncrona: consulta até aparecerem <paramref name="expected"/> lançamentos.</summary>
    private async Task<JsonElement> WaitForEntriesAsync(Guid accountId, int expected, string query = "pageSize=100")
    {
        for (var i = 0; i < 80; i++)
        {
            var response = await Ana.GetAsync($"/api/v1/statements/{accountId}?{query}", Ct);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
                if (body.GetProperty("items").GetArrayLength() >= expected)
                {
                    return body;
                }
            }

            await Task.Delay(250, Ct);
        }

        throw new TimeoutException($"O extrato não chegou a {expected} lançamento(s).");
    }

    [Fact]
    public async Task Extrato_ProjetaLancamentosDoMaisRecenteParaOMaisAntigo()
    {
        var account = await OpenAccountAsync();
        await PostAsync(account, EntryKinds.Deposit, 100m, 100m, T0.AddMinutes(1));
        await PostAsync(account, EntryKinds.TransferOut, 30.50m, 69.50m, T0.AddMinutes(2), counterpart: "000002-7");
        await PostAsync(account, EntryKinds.Withdrawal, 9.50m, 60m, T0.AddMinutes(3));

        var statement = await WaitForEntriesAsync(account, 3);

        statement.GetProperty("account").GetProperty("number").GetString().Should().Be("000001-9");
        statement.GetProperty("account").TryGetProperty("holderCpf", out _).Should().BeFalse("o CPF só serve para autorizar");
        statement.GetProperty("balance").GetDecimal().Should().Be(60m);
        var items = statement.GetProperty("items").EnumerateArray().ToList();
        items.Select(i => i.GetProperty("description").GetString()).Should().Equal(
            "Saque", "Transferência enviada para a conta 000002-7", "Depósito");
        items.Select(i => i.GetProperty("direction").GetString()).Should().Equal("debit", "debit", "credit");
        items[1].GetProperty("balanceAfter").GetDecimal().Should().Be(69.50m);
        statement.GetProperty("nextCursor").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task MensagemRepetida_ApareceUmaVezSo()
    {
        var account = await OpenAccountAsync();
        var deposit = await PostAsync(account, EntryKinds.Deposit, 50m, 50m, T0.AddMinutes(1));
        await PostAsync(account, deposit); // o Kafka entregou de novo (at-least-once)
        await PostAsync(account, EntryKinds.Deposit, 25m, 75m, T0.AddMinutes(2));

        var statement = await WaitForEntriesAsync(account, 2);
        await Task.Delay(500, Ct); // tempo para uma eventual duplicata aparecer

        (await WaitForEntriesAsync(account, 2)).GetProperty("items").GetArrayLength().Should().Be(2);
        statement.GetProperty("balance").GetDecimal().Should().Be(75m);
    }

    [Fact]
    public async Task Paginacao_PorCursor_PercorreTudoSemRepetir()
    {
        var account = await OpenAccountAsync();
        // 25 lançamentos, sendo 5 no MESMO instante (o desempate pelo id não pode pular nem repetir nenhum)
        for (var i = 1; i <= 25; i++)
        {
            var at = i <= 5 ? T0.AddMinutes(1) : T0.AddMinutes(i);
            await PostAsync(account, EntryKinds.Deposit, 1m, i, at);
        }

        await WaitForEntriesAsync(account, 25);

        var seen = new List<Guid>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var url = $"/api/v1/statements/{account}?pageSize=10" + (cursor is null ? string.Empty : $"&cursor={cursor}");
            var page = await Ana.GetFromJsonAsync<JsonElement>(url, Ct);
            seen.AddRange(page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()));
            cursor = page.GetProperty("nextCursor").GetString();
            pages++;
        }
        while (cursor is not null);

        pages.Should().Be(3);
        seen.Should().HaveCount(25).And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Filtros_DirecaoTipoEPeriodo()
    {
        var account = await OpenAccountAsync();
        await PostAsync(account, EntryKinds.Deposit, 100m, 100m, T0.AddDays(1));
        await PostAsync(account, EntryKinds.TransferIn, 50m, 150m, T0.AddDays(2), counterpart: "000003-5");
        await PostAsync(account, EntryKinds.Withdrawal, 20m, 130m, T0.AddDays(3));
        await WaitForEntriesAsync(account, 3);

        var debits = await Ana.GetFromJsonAsync<JsonElement>($"/api/v1/statements/{account}?direction=debit", Ct);
        var received = await Ana.GetFromJsonAsync<JsonElement>($"/api/v1/statements/{account}?kind=transfer_in", Ct);
        var period = await Ana.GetFromJsonAsync<JsonElement>(
            $"/api/v1/statements/{account}?from={Uri.EscapeDataString(T0.AddDays(1).ToString("O"))}&to={Uri.EscapeDataString(T0.AddDays(2).ToString("O"))}", Ct);

        debits.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kind").GetString()).Should().Equal("withdrawal");
        received.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kind").GetString()).Should().Equal("transfer_in");
        period.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kind").GetString()).Should().Equal("deposit");
        debits.GetProperty("balance").GetDecimal().Should().Be(130m, "o saldo não depende do filtro");
    }

    [Fact]
    public async Task OutroCliente_RecebeNotFound_AdminEnxerga()
    {
        var account = await OpenAccountAsync();
        await PostAsync(account, EntryKinds.Deposit, 10m, 10m, T0.AddMinutes(1));
        await WaitForEntriesAsync(account, 1);

        var bruno = await factory.CreateClient(TestTokens.Customer(BrunoCpf)).GetAsync($"/api/v1/statements/{account}", Ct);
        var admin = await factory.CreateClient(TestTokens.Admin()).GetAsync($"/api/v1/statements/{account}", Ct);
        var unknown = await Ana.GetAsync($"/api/v1/statements/{Guid.NewGuid()}", Ct);
        var anonymous = await factory.CreateClient(token: null).GetAsync($"/api/v1/statements/{account}", Ct);

        bruno.StatusCode.Should().Be(HttpStatusCode.NotFound);
        admin.StatusCode.Should().Be(HttpStatusCode.OK);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task FiltroInvalido_Retorna400ComErroPorCampo()
    {
        var account = await OpenAccountAsync();

        var response = await Ana.GetAsync($"/api/v1/statements/{account}?direction=sideways&pageSize=500", Ct);
        var malformed = await Ana.GetAsync($"/api/v1/statements/{account}?pageSize=abc", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("errors");
        errors.TryGetProperty("direction", out _).Should().BeTrue();
        errors.TryGetProperty("pageSize", out _).Should().BeTrue();
        malformed.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task EventoDeTipoDesconhecido_EIgnorado_LancamentoInvalido_VaiParaODeadLetter()
    {
        var account = await OpenAccountAsync();
        // Tolerant reader: a Accounts passou a publicar algo novo que o extrato ainda não conhece
        await factory.Kafka.PublishAsync(Topics.AccountsEvents, account.ToString(), new EventEnvelope<object>(
            Guid.NewGuid(), "accounts.blocked", 1, T0, null, new { accountId = account }));
        // Lançamento com um tipo que o contrato não tem: não dá para mostrar certo
        var bad = await PostAsync(account, "pix_agendado", 1m, 1m, T0.AddMinutes(1));
        await PostAsync(account, EntryKinds.Deposit, 10m, 10m, T0.AddMinutes(2));

        var statement = await WaitForEntriesAsync(account, 1);

        statement.GetProperty("items").EnumerateArray().Single().GetProperty("kind").GetString().Should().Be("deposit");
        var dead = factory.Kafka.ConsumeUntil(Topics.DeadLetter, m => m.Message.Value.Contains(bad.Id.ToString(), StringComparison.Ordinal));
        KafkaTestClient.Header(dead, "dlt-consumer-group").Should().Be("statement-projector");
    }
}
