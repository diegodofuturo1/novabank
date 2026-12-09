using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NJsonSchema;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Testing;
using NovaBank.Transfers.Infrastructure.Persistence;

namespace NovaBank.Transfers.IntegrationTests;

[Collection(ApiTestGroup.Name)]
public sealed class TransfersApiTests(TransfersApiFactory factory)
{
    private const string Route = "/api/v1/transfers";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static object Body(decimal amount = 150.75m, Guid? source = null) =>
        new { sourceAccountId = source ?? Guid.NewGuid(), destinationAccountId = Guid.NewGuid(), amount };

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, object body, string? key, string? correlationId = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Route) { Content = JsonContent.Create(body) };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (correlationId is not null)
        {
            request.Headers.Add("X-Correlation-Id", correlationId);
        }

        return client.SendAsync(request, Ct);
    }

    private static string NewKey() => Guid.NewGuid().ToString();

    private async Task<int> CountTransfersAsync(string key)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TransfersDbContext>();
        return await db.Transfers.CountAsync(t => t.IdempotencyKey == key, Ct);
    }

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    // ------------------------------------------------------------------ Fluxo feliz

    [Fact]
    public async Task Post_PedidoValido_Retorna202ComLocationEStatusRequested()
    {
        var client = factory.CreateCustomer();

        var response = await PostAsync(client, Body(), NewKey());

        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("status").GetString().Should().Be("Requested");
        body.GetProperty("amount").GetDecimal().Should().Be(150.75m);
        var id = body.GetProperty("id").GetGuid();
        response.Headers.Location!.ToString().Should().Be($"{Route}/{id}");

        var get = await client.GetAsync(response.Headers.Location, Ct);
        get.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Post_EventoChegaAoKafka_ComChaveHeadersECorrelationIdEObedeceAoSchema()
    {
        var client = factory.CreateCustomer();
        var source = Guid.NewGuid();
        const string correlationId = "corr-it-0001-outbox";

        var response = await PostAsync(client, Body(source: source), NewKey(), correlationId);
        var transferId = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        // O publicador do outbox roda em background: espera a mensagem aparecer no tópico
        var message = factory.Kafka.ConsumeUntil(
            Topics.TransfersRequested,
            m => m.Message.Key == source.ToString(),
            TimeSpan.FromSeconds(30));

        var envelope = EventSerializer.Deserialize<TransferRequestedV1>(message.Message.Value)!;
        envelope.Data.TransferId.Should().Be(transferId);
        envelope.Data.Amount.Should().Be(150.75m);
        envelope.CorrelationId.Should().Be(correlationId, "o mesmo id liga o log HTTP ao evento");

        string Header(string name) => Encoding.UTF8.GetString(message.Message.Headers.GetLastBytes(name));
        Header("message-id").Should().Be(envelope.Id.ToString());
        Header("event-type").Should().Be("transfers.requested");
        Header("correlation-id").Should().Be(correlationId);

        var schema = await JsonSchema.FromFileAsync(
            Path.Combine(AppContext.BaseDirectory, "Schemas", "transfers.requested.v1.schema.json"), Ct);
        schema.Validate(message.Message.Value).Should().BeEmpty();

        // A linha do outbox foi marcada como processada (não será publicada de novo)
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TransfersDbContext>();
        var outbox = await db.OutboxMessages.SingleAsync(m => m.Id == envelope.Id, Ct);
        outbox.ProcessedAt.Should().NotBeNull();
        outbox.Attempts.Should().Be(0);
    }

    // ------------------------------------------------------------------ Idempotência

    [Fact]
    public async Task Post_SemIdempotencyKey_Retorna400()
    {
        var response = await PostAsync(factory.CreateCustomer(), Body(), key: null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(response)).Should().Be("idempotency.key_required");
    }

    [Theory]
    [InlineData("curta")]
    [InlineData("tem espaço no meio")]
    public async Task Post_IdempotencyKeyMalFormada_Retorna400(string key)
    {
        var response = await PostAsync(factory.CreateCustomer(), Body(), key);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(response)).Should().Be("idempotency.key_invalid");
    }

    [Fact]
    public async Task Post_JsonMalFormado_Retorna400ENaoPrendeAChave()
    {
        var client = factory.CreateCustomer();
        var key = NewKey();
        var request = new HttpRequestMessage(HttpMethod.Post, Route)
        {
            Content = new StringContent("{ \"amount\": 10 ", Encoding.UTF8, "application/json"),
            Headers = { { "Idempotency-Key", key } },
        };

        var response = await client.SendAsync(request, Ct);
        var retry = await PostAsync(client, Body(), key);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ProblemCodeAsync(response)).Should().Be("bad_request");
        retry.StatusCode.Should().Be(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Post_RepetidoComMesmaChave_DevolveAMesmaRespostaSemCriarOutra()
    {
        var client = factory.CreateCustomer();
        var key = NewKey();
        var body = Body();

        var first = await PostAsync(client, body, key);
        var second = await PostAsync(client, body, key);

        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.Headers.GetValues("Idempotent-Replayed").Should().Equal("true");
        first.Headers.Contains("Idempotent-Replayed").Should().BeFalse();
        second.Headers.Location.Should().Be(first.Headers.Location);
        (await second.Content.ReadAsStringAsync(Ct)).Should().Be(await first.Content.ReadAsStringAsync(Ct));
        (await CountTransfersAsync(key)).Should().Be(1);
    }

    [Fact]
    public async Task Post_MesmaChaveComOutroCorpo_Retorna422()
    {
        var client = factory.CreateCustomer();
        var key = NewKey();

        await PostAsync(client, Body(amount: 10), key);
        var response = await PostAsync(client, Body(amount: 20), key);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ProblemCodeAsync(response)).Should().Be("idempotency.key_reused");
        (await CountTransfersAsync(key)).Should().Be(1);
    }

    [Fact]
    public async Task Post_RequisicoesSimultaneasComMesmaChave_CriamUmaUnicaTransferencia()
    {
        var client = factory.CreateCustomer();
        var key = NewKey();
        var body = Body();

        // Simula o "duplo clique" / retentativas agressivas: 8 requisições ao mesmo tempo
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PostAsync(client, body, key)));

        responses.Select(r => r.StatusCode).Should().OnlyContain(s => s == HttpStatusCode.Accepted || s == HttpStatusCode.Conflict);
        responses.Should().Contain(r => r.StatusCode == HttpStatusCode.Accepted);
        responses.Where(r => r.StatusCode == HttpStatusCode.Conflict)
            .Should().OnlyContain(r => r.Headers.RetryAfter != null, "409 diz ao cliente quando tentar de novo");
        (await CountTransfersAsync(key)).Should().Be(1);
    }

    [Fact]
    public async Task Post_ErroDeValidacao_LiberaAChaveParaNovaTentativa()
    {
        var client = factory.CreateCustomer();
        var key = NewKey();

        var invalid = await PostAsync(client, Body(amount: 0), key);
        var corrected = await PostAsync(client, Body(amount: 5), key);

        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        corrected.StatusCode.Should().Be(HttpStatusCode.Accepted, "erros que lançam exceção não ficam gravados na chave");
    }

    [Fact]
    public async Task Post_MesmaChaveDeUsuariosDiferentes_NaoColide()
    {
        var key = NewKey();

        var ana = await PostAsync(factory.CreateClient(TestTokens.Customer("52998224725", "ana")), Body(), key);
        var bruno = await PostAsync(factory.CreateClient(TestTokens.Customer("11144477735", "bruno")), Body(amount: 1), key);

        ana.StatusCode.Should().Be(HttpStatusCode.Accepted);
        bruno.StatusCode.Should().Be(HttpStatusCode.Accepted);
        (await CountTransfersAsync(key)).Should().Be(2);
    }

    [Fact]
    public async Task Post_RedisFora_FalhaAbertaEOBancoSeguraADuplicata()
    {
        // Mesma API, mas com o Redis apontando para uma porta onde não há nada
        await using var withoutRedis = factory.WithWebHostBuilder(builder => builder.UseSetting(
            "ConnectionStrings:Redis", "127.0.0.1:1,connectTimeout=300,asyncTimeout=500,syncTimeout=500"));
        var client = withoutRedis.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", TestTokens.Customer("52998224725"));
        var key = NewKey();
        var body = Body();

        var first = await PostAsync(client, body, key);
        var second = await PostAsync(client, body, key);

        first.StatusCode.Should().Be(HttpStatusCode.Accepted, "Redis fora não pode derrubar as transferências");
        second.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.Headers.Contains("Idempotent-Replayed").Should().BeFalse("sem Redis, quem respondeu foi o banco");
        (await second.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid()
            .Should().Be((await first.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
        (await CountTransfersAsync(key)).Should().Be(1);
    }
}
