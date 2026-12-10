using NovaBank.SharedKernel.Results;
using NovaBank.Transfers.Domain.Transfers;

namespace NovaBank.Transfers.UnitTests.Domain;

/// <summary>
/// O <c>code</c> de cada erro é CONTRATO com o front (e o de <c>idempotency.key_reused</c> aparece na resposta da
/// API). Os outros testes comparam o erro com a própria constante, então renomear o código não quebrava nada.
/// </summary>
public sealed class ErrorCatalogTests
{
    public static TheoryData<string, Error> Catalog => new()
    {
        { "transfer.account_required", TransferErrors.AccountRequired },
        { "transfer.same_account", TransferErrors.SameAccount },
        { "transfer.invalid_amount", TransferErrors.InvalidAmount },
        { "transfer.requester_without_cpf", TransferErrors.RequesterWithoutCpf },
        { "idempotency.key_reused", TransferErrors.IdempotencyKeyReused },
        { "transfer.invalid_transition", TransferErrors.InvalidTransition(TransferStatus.Completed, TransferStatus.Rejected) },
        { "transfer.not_found", TransferErrors.NotFound(Guid.Empty) },
    };

    [Theory]
    [MemberData(nameof(Catalog))]
    public void Erro_TemCodigoEstavelEMensagem(string code, Error error)
    {
        error.Code.Should().Be(code);
        error.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void MensagensComValor_MostramOValor()
    {
        var id = Guid.NewGuid();

        TransferErrors.NotFound(id).Message.Should().Contain(id.ToString());
        TransferErrors.InvalidTransition(TransferStatus.Completed, TransferStatus.Rejected).Message
            .Should().Contain("Completed").And.Contain("Rejected");
    }
}
