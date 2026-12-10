using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.UnitTests.Domain;

public sealed class FundsTransferTests
{
    private static readonly Guid TransferId = Guid.NewGuid();

    [Fact]
    public void Execute_SaldoSuficiente_DebitaOrigemCreditaDestinoELevantaEventos()
    {
        var source = TestData.NewAccount(initialBalance: 100);
        var destination = TestData.NewAccount();

        var result = FundsTransfer.Execute(source, destination, TestData.Brl(30.50m), TransferId, TestData.Now);

        result.IsSuccess.Should().BeTrue();
        source.Balance.Amount.Should().Be(69.50m);
        destination.Balance.Amount.Should().Be(30.50m);
        source.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<TransferDebited>()
            .Which.Should().BeEquivalentTo(
                new TransferDebited(source.Id, TransferId, destination.Id, destination.Number.Value, 30.50m, 69.50m, TestData.Now),
                options => options.Excluding(e => e.EventId));
        destination.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<TransferCredited>();
    }

    [Fact]
    public void Execute_SaldoInsuficiente_NaoAlteraNenhumaConta()
    {
        var source = TestData.NewAccount(initialBalance: 10);
        var destination = TestData.NewAccount();

        var result = FundsTransfer.Execute(source, destination, TestData.Brl(10.01m), TransferId, TestData.Now);

        result.Error.Should().Be(AccountErrors.InsufficientFunds);
        source.Balance.Amount.Should().Be(10);
        destination.Balance.Amount.Should().Be(0);
        source.DomainEvents.Should().BeEmpty();
        destination.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Execute_DestinoBloqueado_NaoDebitaAOrigem()
    {
        // O caso que motivou o domain service: validar TUDO antes de mexer em qualquer saldo
        var source = TestData.NewAccount(initialBalance: 100);
        var destination = TestData.NewAccount();
        destination.Block(TestData.Now);

        var result = FundsTransfer.Execute(source, destination, TestData.Brl(50), TransferId, TestData.Now);

        result.Error.Should().Be(TransferExecutionErrors.DestinationNotActive);
        source.Balance.Amount.Should().Be(100);
    }

    [Fact]
    public void Execute_OrigemBloqueada_Falha()
    {
        var source = TestData.NewAccount(initialBalance: 100);
        source.Block(TestData.Now);

        var result = FundsTransfer.Execute(source, TestData.NewAccount(), TestData.Brl(1), TransferId, TestData.Now);

        result.Error.Should().Be(AccountErrors.NotActive);
    }

    [Fact]
    public void Execute_ContaNula_LancaExcecao()
    {
        var account = TestData.NewAccount(initialBalance: 100);

        FluentActions.Invoking(() => FundsTransfer.Execute(null!, account, TestData.Brl(1), TransferId, TestData.Now))
            .Should().Throw<ArgumentNullException>().WithParameterName("source");
        FluentActions.Invoking(() => FundsTransfer.Execute(account, null!, TestData.Brl(1), TransferId, TestData.Now))
            .Should().Throw<ArgumentNullException>().WithParameterName("destination");
    }

    [Fact]
    public void Execute_MesmaConta_Falha()
    {
        var account = TestData.NewAccount(initialBalance: 100);

        var result = FundsTransfer.Execute(account, account, TestData.Brl(1), TransferId, TestData.Now);

        result.Error.Should().Be(TransferExecutionErrors.SameAccount);
        account.Balance.Amount.Should().Be(100);
    }

    [Fact]
    public void Execute_SaldoExato_ZeraAOrigem()
    {
        var source = TestData.NewAccount(initialBalance: 25);
        var destination = TestData.NewAccount();

        FundsTransfer.Execute(source, destination, TestData.Brl(25), TransferId, TestData.Now).IsSuccess.Should().BeTrue();

        source.Balance.Amount.Should().Be(0);
    }
}
