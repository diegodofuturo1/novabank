using NovaBank.Contracts.Events;
using NovaBank.Testing;

namespace NovaBank.Accounts.IntegrationTests;

/// <summary>
/// Contrato de eventos, lado do CONSUMIDOR: este serviço entende toda mensagem que o JSON Schema permite?
/// (O produtor prova o outro lado: o que ele publica segue o schema.)
/// </summary>
public sealed class ConsumedEventsContractTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TransfersApproved_TodoExemploDoSchemaELidoSemPerderCampo() =>
        (await EventContracts.FieldsLostByConsumerAsync<TransferApprovedV1>(TransferApprovedV1.EventType, Ct)).Should().BeEmpty();
}
