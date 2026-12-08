using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Application.Accounts.Deposit;
using NovaBank.Accounts.Application.Accounts.Withdraw;
using NovaBank.Accounts.Domain.Accounts;
using NSubstitute;

namespace NovaBank.Accounts.UnitTests.Application;

public sealed class MoneyHandlersTests
{
    private readonly IAccountRepository _accounts = Substitute.For<IAccountRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly FixedTimeProvider _clock = new(TestData.Now);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deposit_ContaExistente_AtualizaSaldoEPersiste()
    {
        var account = TestData.NewAccount(initialBalance: 10);
        _accounts.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);

        var result = await new DepositHandler(_accounts, _unitOfWork, _clock).Handle(new DepositCommand(account.Id, 5.25m), Ct);

        result.Value.Balance.Should().Be(15.25m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deposit_ContaInexistente_RetornaNotFound()
    {
        var id = Guid.NewGuid();

        var result = await new DepositHandler(_accounts, _unitOfWork, _clock).Handle(new DepositCommand(id, 10), Ct);

        result.Error.Should().Be(AccountErrors.NotFound(id));
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Withdraw_SaldoInsuficiente_RetornaErroSemPersistir()
    {
        var account = TestData.NewAccount(initialBalance: 10);
        _accounts.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);

        var result = await new WithdrawHandler(_accounts, _unitOfWork, _clock).Handle(new WithdrawCommand(account.Id, 10.01m), Ct);

        result.Error.Should().Be(AccountErrors.InsufficientFunds);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Withdraw_SaldoSuficiente_AtualizaSaldo()
    {
        var account = TestData.NewAccount(initialBalance: 10);
        _accounts.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);

        var result = await new WithdrawHandler(_accounts, _unitOfWork, _clock).Handle(new WithdrawCommand(account.Id, 4), Ct);

        result.Value.Balance.Should().Be(6);
    }
}
