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
/// O passo da saga que mexe no dinheiro, com Kafka e PostgreSQL reais: o teste faz o papel do Fraud Worker
/// (publica transfers.approved) e confere saldos e o evento de desfecho publicado pelo outbox.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class TransferSagaTests(AccountsApiFactory factory)
{
    private const string BaseUrl = "/api/v1/accounts";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(HttpClient Client, string Cpf, Guid AccountId)> OpenAccountAsync(decimal deposit)
    {
        var (client, cpf) = factory.CreateCustomer();
        var created = await client.PostAsJsonAsync(BaseUrl, new { cpf, holderName = "Cliente Teste" }, Ct);
        var account = (await created.Content.ReadFromJsonAsync<AccountResponse>(Ct))!;
        if (deposit > 0)
        {
            (await client.PostAsJsonAsync($"{BaseUrl}/{account.Id}/deposits", new { amount = deposit }, Ct))
                .StatusCode.Should().Be(HttpStatusCode.OK);
        }

        return (client, cpf, account.Id);
    }

    private static async Task<decimal> BalanceAsync(HttpClient owner, Guid accountId) =>
        (await owner.GetFromJsonAsync<AccountResponse>($"{BaseUrl}/{accountId}", Ct))!.Balance;

    private static EventEnvelope<TransferApprovedV1> Approved(Guid source, Guid destination, decimal amount, string requesterCpf)
    {
        var transferId = Guid.NewGuid();
        return new EventEnvelope<TransferApprovedV1>(
            EventIds.Derive(transferId, TransferApprovedV1.EventType),
            TransferApprovedV1.EventType,
            1,
            DateTimeOffset.UtcNow,
            "corr-saga-accounts",
            new TransferApprovedV1(transferId, source, destination, amount, "BRL", "user-x", requesterCpf));
    }

    private Task PublishAsync(EventEnvelope<TransferApprovedV1> envelope) =>
        factory.Kafka.PublishAsync(Topics.TransfersApproved, envelope.Data.SourceAccountId.ToString(), envelope);

    private static Func<ConsumeResult<string, string>, bool> Of(Guid transferId) =>
        m => m.Message.Value.Contains(transferId.ToString(), StringComparison.Ordinal);

    [Fact]
    public async Task Aprovada_DebitaCreditaEPublicaCompleted()
    {
        var (ana, anaCpf, source) = await OpenAccountAsync(deposit: 500);
        var (bruno, _, destination) = await OpenAccountAsync(deposit: 0);
        var approved = Approved(source, destination, 120.25m, anaCpf);

        await PublishAsync(approved);
        var message = factory.Kafka.ConsumeUntil(Topics.TransfersCompleted, Of(approved.Data.TransferId));

        (await BalanceAsync(ana, source)).Should().Be(379.75m);
        (await BalanceAsync(bruno, destination)).Should().Be(120.25m);

        var completed = EventSerializer.Deserialize<TransferCompletedV1>(message.Message.Value)!;
        completed.Id.Should().Be(EventIds.Derive(approved.Data.TransferId, TransferCompletedV1.EventType));
        completed.CorrelationId.Should().Be("corr-saga-accounts", "o correlation id atravessa a saga inteira");
        message.Message.Key.Should().Be(source.ToString());
        var schema = await JsonSchema.FromFileAsync(ContractSchemas.PathOf(TransferCompletedV1.EventType), Ct);
        schema.Validate(message.Message.Value).Should().BeEmpty();
    }

    [Fact]
    public async Task MesmaMensagemDuasVezes_DebitaUmaVezSo()
    {
        var (ana, anaCpf, source) = await OpenAccountAsync(deposit: 100);
        var (_, _, destination) = await OpenAccountAsync(deposit: 0);
        var approved = Approved(source, destination, 30m, anaCpf);

        await PublishAsync(approved);
        await PublishAsync(approved); // at-least-once: a cópia chega
        var outcomes = factory.Kafka.ConsumeFor(Topics.TransfersCompleted, Of(approved.Data.TransferId), TimeSpan.FromSeconds(6));

        (await BalanceAsync(ana, source)).Should().Be(70m, "o Inbox descartou a cópia");
        outcomes.Should().ContainSingle("a cópia nem chegou a gerar outro desfecho");
    }

    [Fact]
    public async Task SaldoInsuficiente_PublicaRejectedSemMoverDinheiro()
    {
        var (ana, anaCpf, source) = await OpenAccountAsync(deposit: 10);
        var (bruno, _, destination) = await OpenAccountAsync(deposit: 0);
        var approved = Approved(source, destination, 10.01m, anaCpf);

        await PublishAsync(approved);
        var message = factory.Kafka.ConsumeUntil(Topics.TransfersRejected, Of(approved.Data.TransferId));

        var rejected = EventSerializer.Deserialize<TransferRejectedV1>(message.Message.Value)!;
        rejected.Data.Stage.Should().Be(RejectionStages.Accounts);
        rejected.Data.ReasonCode.Should().Be("account.insufficient_funds");
        (await BalanceAsync(ana, source)).Should().Be(10m);
        (await BalanceAsync(bruno, destination)).Should().Be(0m);
        var schema = await JsonSchema.FromFileAsync(ContractSchemas.PathOf(TransferRejectedV1.EventType), Ct);
        schema.Validate(message.Message.Value).Should().BeEmpty();
    }

    [Fact]
    public async Task QuemPediuNaoEOTitular_Recusa()
    {
        var (ana, _, source) = await OpenAccountAsync(deposit: 100);
        var (_, brunoCpf, destination) = await OpenAccountAsync(deposit: 0);
        // Bruno tenta tirar dinheiro da conta da Ana (o CPF do token dele vai no evento)
        var approved = Approved(source, destination, 50m, brunoCpf);

        await PublishAsync(approved);
        var message = factory.Kafka.ConsumeUntil(Topics.TransfersRejected, Of(approved.Data.TransferId));

        EventSerializer.Deserialize<TransferRejectedV1>(message.Message.Value)!.Data.ReasonCode
            .Should().Be("transfer.not_account_holder");
        (await BalanceAsync(ana, source)).Should().Be(100m);
    }

    [Fact]
    public async Task VariasTransferenciasSimultaneasDaMesmaConta_NenhumaFicaNegativa()
    {
        var (ana, anaCpf, source) = await OpenAccountAsync(deposit: 100);
        var (_, _, destination) = await OpenAccountAsync(deposit: 0);
        var transfers = Enumerable.Range(0, 5).Select(_ => Approved(source, destination, 30m, anaCpf)).ToList();

        await Task.WhenAll(transfers.Select(PublishAsync));
        var ids = transfers.Select(t => t.Data.TransferId.ToString()).ToHashSet();
        bool Mine(ConsumeResult<string, string> m) => ids.Any(id => m.Message.Value.Contains(id, StringComparison.Ordinal));
        var completed = factory.Kafka.ConsumeFor(Topics.TransfersCompleted, Mine, TimeSpan.FromSeconds(8));
        var rejected = factory.Kafka.ConsumeFor(Topics.TransfersRejected, Mine, TimeSpan.FromSeconds(2));

        completed.Should().HaveCount(3, "100 só paga 3 × 30");
        rejected.Should().HaveCount(2, "sobram 10, que não pagam outra de 30");
        (await BalanceAsync(ana, source)).Should().Be(10m);
    }
}
