using NovaBank.Accounts.Domain.Common;

namespace NovaBank.Accounts.UnitTests.Domain;

public sealed class MoneyTests
{
    [Theory]
    [InlineData(0.01)]
    [InlineData(10)]
    [InlineData(1500.50)]
    public void Create_ComValorPositivo_Sucesso(decimal amount)
    {
        var result = Money.Create(amount);

        result.IsSuccess.Should().BeTrue();
        result.Value.Amount.Should().Be(amount);
        result.Value.Currency.Should().Be("BRL");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_ComValorZeroOuNegativo_Falha(decimal amount)
    {
        Money.Create(amount).Error.Should().Be(MoneyErrors.MustBePositive);
    }

    [Fact]
    public void Create_ComMaisDeDuasCasasDecimais_Falha()
    {
        Money.Create(10.001m).Error.Should().Be(MoneyErrors.TooManyDecimals);
    }

    [Fact]
    public void Create_ComMoedaNaoSuportada_Falha()
    {
        Money.Create(10, "USD").Error.Code.Should().Be("money.unsupported_currency");
    }

    [Fact]
    public void AddESubtract_SaoExatos()
    {
        // 0.1 + 0.2 com double daria 0.30000000000000004 — por isso decimal
        var total = TestData.Brl(0.1m).Add(TestData.Brl(0.2m));

        total.Amount.Should().Be(0.3m);
        total.Subtract(TestData.Brl(0.3m)).Amount.Should().Be(0m);
    }

    [Fact]
    public void Subtract_QueDeixariaNegativo_LancaExcecao()
    {
        var act = () => TestData.Brl(1).Subtract(TestData.Brl(2));

        act.Should().Throw<InvalidOperationException>().WithMessage("*negativo*");
    }

    // Antes só o Add era testado: apagar a checagem de moeda do Subtract ou do IsLessThan passava despercebido
    [Fact]
    public void Operacao_ComMoedasDiferentes_LancaExcecao()
    {
        var usd = Money.FromTrusted(1, "USD");

        FluentActions.Invoking(() => TestData.Brl(1).Add(usd))
            .Should().Throw<InvalidOperationException>().WithMessage("Moedas diferentes*");
        FluentActions.Invoking(() => TestData.Brl(1).Subtract(usd))
            .Should().Throw<InvalidOperationException>().WithMessage("Moedas diferentes*");
        FluentActions.Invoking(() => TestData.Brl(1).IsLessThan(usd))
            .Should().Throw<InvalidOperationException>().WithMessage("Moedas diferentes*");
    }
}
