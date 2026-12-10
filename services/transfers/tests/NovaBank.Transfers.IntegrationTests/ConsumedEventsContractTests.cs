using NovaBank.Contracts.Events;
using NovaBank.Testing;

namespace NovaBank.Transfers.IntegrationTests;

/// <summary>
/// Contrato de eventos, lado do CONSUMIDOR: este serviço entende toda mensagem que o JSON Schema permite?
/// (O produtor prova o outro lado: o que ele publica segue o schema.)
/// </summary>
public sealed class ConsumedEventsContractTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TransfersCompleted_TodoExemploDoSchemaELidoSemPerderCampo() =>
        (await EventContracts.FieldsLostByConsumerAsync<TransferCompletedV1>(TransferCompletedV1.EventType, Ct)).Should().BeEmpty();

    [Fact]
    public async Task TransfersRejected_TodoExemploDoSchemaELidoSemPerderCampo() =>
        (await EventContracts.FieldsLostByConsumerAsync<TransferRejectedV1>(TransferRejectedV1.EventType, Ct)).Should().BeEmpty();
}
