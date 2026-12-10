using NovaBank.Contracts.Events;
using NovaBank.Testing;

namespace NovaBank.Statement.Tests;

/// <summary>
/// Contrato de eventos, lado do CONSUMIDOR: este serviço entende toda mensagem que o JSON Schema permite?
/// (O produtor prova o outro lado: o que ele publica segue o schema.)
/// </summary>
public sealed class ConsumedEventsContractTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AccountsOpened_TodoExemploDoSchemaELidoSemPerderCampo() =>
        (await EventContracts.FieldsLostByConsumerAsync<AccountOpenedV1>(AccountOpenedV1.EventType, Ct)).Should().BeEmpty();

    [Fact]
    public async Task AccountsEntryPosted_TodoExemploDoSchemaELidoSemPerderCampo() =>
        (await EventContracts.FieldsLostByConsumerAsync<AccountEntryPostedV1>(AccountEntryPostedV1.EventType, Ct)).Should().BeEmpty();
}
