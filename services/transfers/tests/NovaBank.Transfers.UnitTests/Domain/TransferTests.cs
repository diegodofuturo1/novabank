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
}
