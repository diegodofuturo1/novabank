using System.Text.Json.Nodes;
using NJsonSchema;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Transfers.Domain.Transfers;
using NovaBank.Transfers.Infrastructure.Messaging;

namespace NovaBank.Transfers.UnitTests.Contracts;

/// <summary>
/// Teste de CONTRATO: o JSON que vai para o Kafka precisa obedecer ao JSON Schema publicado.
/// Se alguém renomear uma propriedade do evento (quebrando os consumidores), este teste falha
/// ANTES do deploy, e não em produção, no serviço de outro time.
/// </summary>
public sealed class TransferRequestedContractTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<JsonSchema> LoadSchemaAsync() =>
        JsonSchema.FromFileAsync(Path.Combine(AppContext.BaseDirectory, "Schemas", "transfers.requested.v1.schema.json"), Ct);

    private static (Transfer Transfer, string Payload) MapToOutbox(string? correlationId = "corr-12345678")
    {
        var transfer = TestData.NewTransfer(amount: 150.75m);
        var message = TransferEventMapper.ToOutbox(transfer.DomainEvents.Single(), correlationId);
        return (transfer, message.Payload);
    }

    [Fact]
    public async Task Payload_ObedeceAoSchemaV1()
    {
        var schema = await LoadSchemaAsync();
        var (_, payload) = MapToOutbox();

        schema.Validate(payload).Should().BeEmpty();
    }

    [Fact]
    public async Task Payload_SemCorrelationId_TambemEValido()
    {
        var schema = await LoadSchemaAsync();
        var (_, payload) = MapToOutbox(correlationId: null);

        schema.Validate(payload).Should().BeEmpty();
    }

    [Fact]
    public async Task Schema_RecusaPropriedadeDesconhecida()
    {
        // Prova que o schema é estrito (additionalProperties: false): ele pega mudanças acidentais
        var schema = await LoadSchemaAsync();
        var json = JsonNode.Parse(MapToOutbox().Payload)!;
        json["data"]!["valor"] = 10;

        schema.Validate(json.ToJsonString()).Should().NotBeEmpty();
    }

    [Fact]
    public void Mapper_PreencheEnvelopeChaveETopico()
    {
        var transfer = TestData.NewTransfer();
        var domainEvent = (TransferRequested)transfer.DomainEvents.Single();

        var message = TransferEventMapper.ToOutbox(domainEvent, "corr-12345678");
        var envelope = EventSerializer.Deserialize<TransferRequestedV1>(message.Payload)!;

        message.Topic.Should().Be(Topics.TransfersRequested);
        message.Key.Should().Be(TestData.Source.ToString(), "a chave de partição é a conta de origem (ordem por conta)");
        message.Id.Should().Be(domainEvent.EventId);
        envelope.Id.Should().Be(domainEvent.EventId);
        envelope.Type.Should().Be("transfers.requested");
        envelope.Version.Should().Be(1);
        envelope.CorrelationId.Should().Be("corr-12345678");
        envelope.Data.Should().Be(new TransferRequestedV1(
            transfer.Id, TestData.Source, TestData.Destination, 150.75m, "BRL", "user-ana", "52998224725"));
    }
}
