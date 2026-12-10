using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.UnitTests.Domain;

public sealed class AccountTests
{
    private static readonly Cpf Cpf = Cpf.Create(TestData.ValidCpf).Value;
    private static readonly AccountNumber Number = AccountNumber.FromSequence(42);

    [Fact]
    public void Open_ContaNasceAtivaComSaldoZeroEEmiteEvento()
    {
        var result = Account.Open(Number, Cpf, "  Ana Souza  ", TestData.Now);

        result.IsSuccess.Should().BeTrue();
        var account = result.Value;
        account.Id.Should().NotBeEmpty();
        account.Branch.Should().Be(Account.DefaultBranch);
        account.HolderName.Should().Be("Ana Souza"); // espaços removidos
        account.Balance.Amount.Should().Be(0);
        account.Status.Should().Be(AccountStatus.Active);
        account.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<AccountOpened>()
            .Which.AccountId.Should().Be(account.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Open_SemNome_Falha(string? name)
    {
        Account.Open(Number, Cpf, name, TestData.Now).Error.Should().Be(AccountErrors.HolderNameRequired);
    }

    [Fact]
    public void Open_ComNomeLongoDemais_Falha()
    {
        var name = new string('a', AccountErrors.HolderNameMaxLength + 1);

        Account.Open(Number, Cpf, name, TestData.Now).Error.Should().Be(AccountErrors.HolderNameTooLong);
    }

    [Fact]
    public void Deposit_AumentaSaldoEEmiteEvento()
    {
        var account = TestData.NewAccount();

        var result = account.Deposit(TestData.Brl(100.50m), TestData.Now);

        result.IsSuccess.Should().BeTrue();
        account.Balance.Amount.Should().Be(100.50m);
        account.DomainEvents.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new { Amount = 100.50m, BalanceAfter = 100.50m });
    }

    [Fact]
    public void Withdraw_ComSaldoSuficiente_DiminuiSaldo()
    {
        var account = TestData.NewAccount(initialBalance: 100);

        var result = account.Withdraw(TestData.Brl(100), TestData.Now);

        result.IsSuccess.Should().BeTrue();
        account.Balance.Amount.Should().Be(0);
        account.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<MoneyWithdrawn>();
    }

    [Fact]
    public void Withdraw_ComSaldoInsuficiente_FalhaSemAlterarNada()
    {
        var account = TestData.NewAccount(initialBalance: 50);

        var result = account.Withdraw(TestData.Brl(50.01m), TestData.Now);

        result.Error.Should().Be(AccountErrors.InsufficientFunds);
        account.Balance.Amount.Should().Be(50);
        account.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void ContaBloqueada_NaoMovimentaDinheiro()
    {
        var account = TestData.NewAccount(initialBalance: 100);
        account.Block(TestData.Now).IsSuccess.Should().BeTrue();

        account.Deposit(TestData.Brl(1), TestData.Now).Error.Should().Be(AccountErrors.NotActive);
        account.Withdraw(TestData.Brl(1), TestData.Now).Error.Should().Be(AccountErrors.NotActive);
        account.Block(TestData.Now).Error.Should().Be(AccountErrors.NotActive);
        account.Status.Should().Be(AccountStatus.Blocked);
    }

    // Encontrado pelo teste de mutação: apagar o Raise(...) do Block não quebrava nenhum teste
    [Fact]
    public void Block_EmiteEvento()
    {
        var account = TestData.NewAccount();

        account.Block(TestData.Now);

        var blocked = account.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<AccountBlocked>().Subject;
        blocked.AccountId.Should().Be(account.Id);
        blocked.OccurredAt.Should().Be(TestData.Now);
    }

    // Limite exato: é onde um > trocado por >= apareceria (o teste de mutação mostrou que ninguém conferia)
    [Fact]
    public void Open_ComNomeNoTamanhoMaximo_Aceita()
    {
        var name = new string('a', AccountErrors.HolderNameMaxLength);

        Account.Open(Number, Cpf, name, TestData.Now).IsSuccess.Should().BeTrue();
    }
}
