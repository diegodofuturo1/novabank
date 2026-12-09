using System.Net;
using System.Net.Http.Json;
using Confluent.Kafka;
using NJsonSchema;
using NovaBank.Accounts.Application.Accounts;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Testing;

namespace NovaBank.Accounts.IntegrationTests;

/// <summary>
/// O "livro-razão" publicado para o extrato (Fase 4.3): toda alteração de conta gravada vira evento em
/// accounts.events, pelo outbox, no formato do contrato.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AccountLedgerEventsTests(AccountsApiFactory factory)
{
    private const string BaseUrl = "/api/v1/accounts";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(HttpClient Client, string Cpf, AccountResponse Account)> OpenAccountAsync(string correlationId)
    {
        var (client, cpf) = factory.CreateCustomer();
        client.DefaultRequestHeaders.Add("X-Correlation-Id", correlationId);
        var created = await client.PostAsJsonAsync(BaseUrl, new { cpf, holderName = "Cliente Livro" }, Ct);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        return (client, cpf, (await created.Content.ReadFromJsonAsync<AccountResponse>(Ct))!);
    }

    /// <summary>Lê accounts.events até achar <paramref name="count"/> mensagens da conta (chave = id da conta).</summary>
    private List<ConsumeResult<string, string>> EventsOf(Guid accountId, int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        IReadOnlyList<ConsumeResult<string, string>> found = [];
        while (found.Count < count && DateTime.UtcNow < deadline)
        {
            found = factory.Kafka.ConsumeFor(Topics.AccountsEvents, m => m.Message.Key == accountId.ToString(), TimeSpan.FromSeconds(2));
        }

        found.Should().HaveCount(count);
        return [.. found];
    }

    private static async Task ShouldMatchSchemaAsync(ConsumeResult<string, string> message, string eventType)
    {
        var schema = await JsonSchema.FromFileAsync(ContractSchemas.PathOf(eventType), Ct);
        schema.Validate(message.Message.Value).Should().BeEmpty();
    }

    [Fact]
    public async Task AberturaDepositoESaque_PublicamOLivroRazaoEmOrdem()
    {
        var (client, cpf, account) = await OpenAccountAsync("corr-ledger-0001");
        (await client.PostAsJsonAsync($"{BaseUrl}/{account.Id}/deposits", new { amount = 100m }, Ct)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync($"{BaseUrl}/{account.Id}/withdrawals", new { amount = 30.25m }, Ct)).EnsureSuccessStatusCode();

        var events = EventsOf(account.Id, 3);

        // Mesma chave → mesma partição → a ordem de leitura é a ordem em que aconteceram
        var opened = EventSerializer.Deserialize<AccountOpenedV1>(events[0].Message.Value)!;
        opened.Type.Should().Be(AccountOpenedV1.EventType);
        opened.Data.Should().Be(new AccountOpenedV1(account.Id, "0001", account.Number, "Cliente Livro", cpf, "BRL", opened.Data.OpenedAt));
        opened.CorrelationId.Should().Be("corr-ledger-0001", "o id da requisição HTTP vai para o evento");

        var deposit = EventSerializer.Deserialize<AccountEntryPostedV1>(events[1].Message.Value)!.Data;
        var withdrawal = EventSerializer.Deserialize<AccountEntryPostedV1>(events[2].Message.Value)!.Data;
        (deposit.Kind, deposit.Amount, deposit.BalanceAfter).Should().Be((EntryKinds.Deposit, 100m, 100m));
        (withdrawal.Kind, withdrawal.Amount, withdrawal.BalanceAfter).Should().Be((EntryKinds.Withdrawal, 30.25m, 69.75m));

        await ShouldMatchSchemaAsync(events[0], AccountOpenedV1.EventType);
        await ShouldMatchSchemaAsync(events[1], AccountEntryPostedV1.EventType);
        await ShouldMatchSchemaAsync(events[2], AccountEntryPostedV1.EventType);
    }

    [Fact]
    public async Task OperacaoRecusada_NaoPublicaNada()
    {
        var (client, _, account) = await OpenAccountAsync("corr-ledger-0002");

        var response = await client.PostAsJsonAsync($"{BaseUrl}/{account.Id}/withdrawals", new { amount = 10m }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        EventsOf(account.Id, 1).Single().Message.Value.Should().Contain(AccountOpenedV1.EventType, "só a abertura");
    }

    [Fact]
    public async Task Transferencia_PublicaSaidaNaOrigemEEntradaNoDestino()
    {
        var (ana, anaCpf, source) = await OpenAccountAsync("corr-ledger-0003");
        var (_, _, destination) = await OpenAccountAsync("corr-ledger-0004");
        (await ana.PostAsJsonAsync($"{BaseUrl}/{source.Id}/deposits", new { amount = 200m }, Ct)).EnsureSuccessStatusCode();

        var transferId = Guid.NewGuid();
        await factory.Kafka.PublishAsync(Topics.TransfersApproved, source.Id.ToString(), new EventEnvelope<TransferApprovedV1>(
            EventIds.Derive(transferId, TransferApprovedV1.EventType), TransferApprovedV1.EventType, 1, DateTimeOffset.UtcNow,
            "corr-ledger-saga",
            new TransferApprovedV1(transferId, source.Id, destination.Id, 75m, "BRL", "user-ana", anaCpf)));

        var outgoing = EventSerializer.Deserialize<AccountEntryPostedV1>(EventsOf(source.Id, 3)[2].Message.Value)!;
        var incoming = EventSerializer.Deserialize<AccountEntryPostedV1>(EventsOf(destination.Id, 2)[1].Message.Value)!;

        outgoing.Data.Should().Be(new AccountEntryPostedV1(
            source.Id, EntryKinds.TransferOut, 75m, 125m, "BRL", transferId, destination.Id, destination.Number, outgoing.Data.PostedAt));
        incoming.Data.Should().Be(new AccountEntryPostedV1(
            destination.Id, EntryKinds.TransferIn, 75m, 75m, "BRL", transferId, source.Id, source.Number, incoming.Data.PostedAt));
        outgoing.CorrelationId.Should().Be("corr-ledger-saga", "no consumidor, o id vem da mensagem (CorrelationContext)");
    }
}
