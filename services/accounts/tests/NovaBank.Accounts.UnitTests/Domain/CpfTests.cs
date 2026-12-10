using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.UnitTests.Domain;

public sealed class CpfTests
{
    [Theory]
    [InlineData("52998224725")]
    [InlineData("529.982.247-25")]
    [InlineData(" 529 982 247 25 ")]
    public void Create_ComCpfValido_NormalizaParaSomenteDigitos(string input)
    {
        var result = Cpf.Create(input);

        result.IsSuccess.Should().BeTrue();
        result.Value.Value.Should().Be("52998224725");
    }

    // Resto menor que 2 vira dígito 0 (regra do módulo 11). Nenhum CPF dos testes passava por aí.
    [Theory]
    [InlineData("10000000108")] // no 1º dígito verificador
    [InlineData("10000000280")] // no 2º dígito verificador
    public void Create_ComRestoMenorQueDois_DigitoZero(string input)
    {
        Cpf.Create(input).IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("529982247250")]  // 12 dígitos
    [InlineData("52998224724")]   // dígito verificador errado
    [InlineData("11111111111")]   // todos iguais passam no módulo 11, mas são inválidos
    [InlineData("abcdefghijk")]
    public void Create_ComCpfInvalido_RetornaErro(string? input)
    {
        var result = Cpf.Create(input);

        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(CpfErrors.Invalid);
    }

    [Fact]
    public void Masked_OcultaInicioEDigitosVerificadores()
    {
        Cpf.Create("52998224725").Value.Masked().Should().Be("***.982.247-**");
    }

    [Fact]
    public void CpfsComMesmoValor_SaoIguais()
    {
        // Value Object: igualdade por valor, não por referência
        Cpf.Create("529.982.247-25").Value.Should().Be(Cpf.Create("52998224725").Value);
    }
}
