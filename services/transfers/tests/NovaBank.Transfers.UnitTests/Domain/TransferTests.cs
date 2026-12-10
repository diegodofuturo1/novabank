using NovaBank.Transfers.Domain.Transfers;

namespace NovaBank.Transfers.UnitTests.Domain;

public sealed class TransferTests
{
    [Fact]
    public void Request_DadosValidos_CriaComoRequestedELevantaEvento()
    {
        var transfer = TestData.NewTransfer(amount: 150.75m);

        transfer.Status.Should().Be(TransferStatus.Requested);
        transfer.Currency.Should().Be("BRL");
        transfer.RequestedAt.Should().Be(TestData.Now);
        transfer.Id.Version.Should().Be(7, "UUID v7 é ordenável por tempo: índices do banco agradecem");

        var raised = transfer.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<TransferRequested>().Subject;
        raised.TransferId.Should().Be(transfer.Id);
        raised.Amount.Should().Be(150.75m);
        raised.SourceAccountId.Should().Be(TestData.Source);
        raised.RequesterCpf.Should().Be("52998224725");
    }

    [Fact]
    public void Request_MesmaConta_Falha()
    {
        var result = Transfer.Request(TestData.Source, TestData.Source, 10, "u", "52998224725", "chave-0001", TestData.Now);

        result.Error.Should().Be(TransferErrors.SameAccount);
    }

    [Fact]
    public void Request_ContaVazia_Falha()
    {
        var result = Transfer.Request(Guid.Empty, TestData.Destination, 10, "u", "52998224725", "chave-0001", TestData.Now);

        result.Error.Should().Be(TransferErrors.AccountRequired);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10.001)]
    public void Request_ValorInvalido_Falha(decimal amount)
    {
        var result = Transfer.Request(TestData.Source, TestData.Destination, amount, "u", "52998224725", "chave-0001", TestData.Now);

        result.Error.Should().Be(TransferErrors.InvalidAmount);
    }

    [Fact]
    public void IsSameRequestAs_ComparaContasEValor()
    {
        var transfer = TestData.NewTransfer(amount: 100m);

        transfer.IsSameRequestAs(TestData.Source, TestData.Destination, 100.00m).Should().BeTrue();
        transfer.IsSameRequestAs(TestData.Source, TestData.Destination, 100.01m).Should().BeFalse();
        transfer.IsSameRequestAs(TestData.Destination, TestData.Source, 100m).Should().BeFalse();
    }

    // Um campo diferente de cada vez. Encontrado pelo teste de mutação: trocar o 1º && por || passava, porque
    // nenhum caso mudava SÓ a origem. Na prática, a mesma Idempotency-Key com outra conta de origem seria
    // aceita como "o mesmo pedido" e devolveria a transferência antiga.
    [Fact]
    public void IsSameRequestAs_QualquerCampoDiferente_EhOutroPedido()
    {
        var transfer = TestData.NewTransfer(amount: 100m);
        var other = Guid.Parse("0193b5a0-0000-7000-8000-000000000099");

        transfer.IsSameRequestAs(other, TestData.Destination, 100m).Should().BeFalse();
        transfer.IsSameRequestAs(TestData.Source, other, 100m).Should().BeFalse();
        transfer.IsSameRequestAs(TestData.Source, TestData.Destination, 99.99m).Should().BeFalse();
    }
}

public sealed class TransferStatusTests
{
    private static readonly DateTimeOffset Later = TestData.Now.AddSeconds(2);

    [Fact]
    public void Complete_DeRequested_ViraCompletedComData()
    {
        var transfer = TestData.NewTransfer();

        transfer.Complete(Later).IsSuccess.Should().BeTrue();

        transfer.Status.Should().Be(TransferStatus.Completed);
        transfer.ProcessedAt.Should().Be(Later);
        transfer.RejectionCode.Should().BeNull();
    }

    [Fact]
    public void Reject_DeRequested_GuardaQuemEPorQue()
    {
        var transfer = TestData.NewTransfer();

        transfer.Reject("fraud", "fraud.amount_above_limit", "Acima do limite.", Later).IsSuccess.Should().BeTrue();

        transfer.Status.Should().Be(TransferStatus.Rejected);
        transfer.RejectionStage.Should().Be("fraud");
        transfer.RejectionCode.Should().Be("fraud.amount_above_limit");
        transfer.RejectionReason.Should().Be("Acima do limite.");
    }

    [Fact]
    public void Complete_DuasVezes_EIdempotente()
    {
        var transfer = TestData.NewTransfer();
        transfer.Complete(Later);

        transfer.Complete(Later.AddMinutes(1)).IsSuccess.Should().BeTrue();

        transfer.ProcessedAt.Should().Be(Later, "a repetição não altera nada");
    }

    // A saga pode entregar o mesmo evento de recusa duas vezes (at-least-once). O teste de mutação mostrou que
    // esse caminho nunca era executado: o comentário dizia "idempotente", mas nada provava.
    [Fact]
    public void Reject_DuasVezes_EIdempotente()
    {
        var transfer = TestData.NewTransfer();
        transfer.Reject("fraud", "fraud.amount_above_limit", "Acima do limite.", Later);

        transfer.Reject("accounts", "account.insufficient_funds", "Outro motivo.", Later.AddMinutes(1))
            .IsSuccess.Should().BeTrue();

        transfer.RejectionCode.Should().Be("fraud.amount_above_limit", "a repetição não altera nada");
        transfer.ProcessedAt.Should().Be(Later);
    }

    [Fact]
    public void Complete_DepoisDeRecusada_EContradicao()
    {
        var transfer = TestData.NewTransfer();
        transfer.Reject("accounts", "account.insufficient_funds", "Saldo insuficiente.", Later);

        var result = transfer.Complete(Later);

        result.Error.Code.Should().Be("transfer.invalid_transition");
        transfer.Status.Should().Be(TransferStatus.Rejected);
    }

    [Fact]
    public void Reject_DepoisDeConcluida_EContradicao()
    {
        var transfer = TestData.NewTransfer();
        transfer.Complete(Later);

        transfer.Reject("fraud", "fraud.x", "x", Later).IsFailure.Should().BeTrue();
    }
}
