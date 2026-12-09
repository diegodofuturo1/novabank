using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Application.Accounts.FindRecipient;
using NovaBank.Accounts.Domain.Accounts;
using NSubstitute;

namespace NovaBank.Accounts.UnitTests.Application;

public sealed class FindRecipientTests
{
    private readonly IAccountQueries _queries = Substitute.For<IAccountQueries>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Bruno Lima Santos", "Bruno L. S.")]
    [InlineData("  ana   souza ", "ana S.")]
    [InlineData("Carla", "Carla")]
    [InlineData("", "")]
    public void MaskName_MostraPrimeiroNomeEIniciais(string fullName, string expected)
    {
        RecipientResponse.MaskName(fullName).Should().Be(expected);
    }

    [Fact]
    public async Task Encontrada_DevolveSemSaldoNemCpf()
    {
        var account = TestData.NewAccount();
        _queries.FindActiveByNumberAsync("0001", account.Number, Arg.Any<CancellationToken>()).Returns(account);

        var result = await new FindRecipientHandler(_queries).Handle(new FindRecipientQuery("0001", account.Number.Value), Ct);

        result.Value.Should().Be(new RecipientResponse(account.Id, account.Branch, account.Number.Value,
            RecipientResponse.MaskName(account.HolderName)));
    }

    [Fact]
    public async Task NaoEncontrada_RetornaRecipientNotFound()
    {
        var result = await new FindRecipientHandler(_queries).Handle(new FindRecipientQuery("0001", "00000001-9"), Ct);

        result.Error.Should().Be(AccountErrors.RecipientNotFound);
    }

    [Theory]
    [InlineData("1", "00000001-9", "Branch")]
    [InlineData("0001", "00000001-8", "Number")]
    public void Validador_RecusaFormatoInvalido(string branch, string number, string property)
    {
        var result = new FindRecipientValidator().Validate(new FindRecipientQuery(branch, number));

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(property);
    }
}
