using NovaBank.Accounts.Application.Accounts.Deposit;
using NovaBank.Accounts.Application.Accounts.ListAccounts;
using NovaBank.Accounts.Application.Accounts.OpenAccount;

namespace NovaBank.Accounts.UnitTests.Application;

public sealed class ValidatorTests
{
    [Fact]
    public void OpenAccount_CamposVazios_Invalido()
    {
        var result = new OpenAccountValidator().Validate(new OpenAccountCommand("", ""));

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo("Cpf", "HolderName");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-10, false)]
    [InlineData(10.123, false)]
    [InlineData(10.12, true)]
    [InlineData(10.10, true)]
    public void Deposit_ValidaValorECasasDecimais(decimal amount, bool expectedValid)
    {
        new DepositValidator().Validate(new DepositCommand(Guid.NewGuid(), amount)).IsValid.Should().Be(expectedValid);
    }

    [Theory]
    [InlineData(0, 10, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, ListAccountsValidator.MaxPageSize + 1, false)]
    [InlineData(1, ListAccountsValidator.MaxPageSize, true)]
    public void ListAccounts_ValidaPaginacao(int page, int pageSize, bool expectedValid)
    {
        new ListAccountsValidator().Validate(new ListAccountsQuery(null, page, pageSize)).IsValid.Should().Be(expectedValid);
    }
}
