using NovaBank.Contracts.Events;
using NovaBank.Testing;

namespace NovaBank.Fraud.Tests;

/// <summary>
/// Contrato de eventos, lado do CONSUMIDOR: este serviço entende toda mensagem que o JSON Schema permite?
/// (O produtor prova o outro lado: o que ele publica segue o schema.)
/// </summary>
public sealed class ConsumedEventsContractTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TransfersRequested_TodoExemploDoSchemaELidoSemPerderCampo() =>
        (await EventContracts.FieldsLostByConsumerAsync<TransferRequestedV1>(TransferRequestedV1.EventType, Ct)).Should().BeEmpty();
}
