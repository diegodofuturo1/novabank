using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Application.Accounts;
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

    private DepositHandler Deposit(ICurrentUser? user = null) => new(_accounts, _unitOfWork, user ?? TestUser.Owner, _clock);

    private WithdrawHandler Withdraw(ICurrentUser? user = null) => new(_accounts, _unitOfWork, user ?? TestUser.Owner, _clock);

    private Account ExistingAccount(decimal balance)
    {
        var account = TestData.NewAccount(initialBalance: balance);
        _accounts.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);
        return account;
    }

    [Fact]
    public async Task Deposit_ContaExistente_AtualizaSaldoEPersiste()
    {
        var account = ExistingAccount(balance: 10);

        var result = await Deposit().Handle(new DepositCommand(account.Id, 5.25m), Ct);

        result.Value.Balance.Should().Be(15.25m);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deposit_ContaInexistente_RetornaNotFound()
    {
        var id = Guid.NewGuid();

        var result = await Deposit().Handle(new DepositCommand(id, 10), Ct);

        result.Error.Should().Be(AccountErrors.NotFound(id));
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Withdraw_SaldoInsuficiente_RetornaErroSemPersistir()
    {
        var account = ExistingAccount(balance: 10);

        var result = await Withdraw().Handle(new WithdrawCommand(account.Id, 10.01m), Ct);

        result.Error.Should().Be(AccountErrors.InsufficientFunds);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Withdraw_SaldoSuficiente_AtualizaSaldo()
    {
        var account = ExistingAccount(balance: 10);

        var result = await Withdraw().Handle(new WithdrawCommand(account.Id, 4), Ct);

        result.Value.Balance.Should().Be(6);
    }

    // ---- Autorização por recurso ----

    [Fact]
    public async Task Withdraw_ClienteQueNaoEhTitular_RecebeNotFoundParaNaoRevelarAConta()
    {
        var account = ExistingAccount(balance: 100);

        var result = await Withdraw(TestUser.Stranger).Handle(new WithdrawCommand(account.Id, 50), Ct);

        result.Error.Should().Be(AccountErrors.NotFound(account.Id));
        account.Balance.Amount.Should().Be(100);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deposit_AdminQueNaoEhTitular_RecebeForbidden()
    {
        var account = ExistingAccount(balance: 0);

        var result = await Deposit(TestUser.Admin).Handle(new DepositCommand(account.Id, 50), Ct);

        result.Error.Should().Be(AccessErrors.NotOwner);
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Deposit_UsuarioSemCpfNoToken_NaoEnxergaConta()
    {
        var account = ExistingAccount(balance: 0);

        var result = await Deposit(new TestUser(Cpf: null)).Handle(new DepositCommand(account.Id, 50), Ct);

        result.Error.Type.Should().Be(NovaBank.SharedKernel.Results.ErrorType.NotFound);
    }
}
