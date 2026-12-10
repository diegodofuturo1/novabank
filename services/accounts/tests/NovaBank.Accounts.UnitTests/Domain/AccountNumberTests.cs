using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.UnitTests.Domain;

public sealed class AccountNumberTests
{
    [Theory]
    [InlineData(1, "00000001-9")]
    [InlineData(6, "00000006-0")]       // 11 - resto dá 10, que vira 0
    [InlineData(123456, "00123456-0")]  // 11 - resto dá 11, que também vira 0
    [InlineData(99_999_999, "99999999-0")]
    public void FromSequence_FormataComDigitoVerificador(long sequence, string expected)
    {
        AccountNumber.FromSequence(sequence).Value.Should().Be(expected);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(100_000_000)]
    public void FromSequence_ForaDoIntervalo_LancaExcecao(long sequence)
    {
        var act = () => AccountNumber.FromSequence(sequence);

        act.Should().Throw<ArgumentOutOfRangeException>().WithMessage("*8 dígitos*");
    }
}

public sealed class AccountNumberParseTests
{
    [Theory]
    [InlineData("00000001-9", "00000001-9")]
    [InlineData("000000019", "00000001-9")]
    [InlineData(" 00123456-0 ", "00123456-0")]
    public void TryParse_Valido_Normaliza(string input, string expected)
    {
        AccountNumber.TryParse(input, out var number).Should().BeTrue();
        number!.Value.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("00000001-8")] // dígito verificador errado (erro de digitação)
    [InlineData("0000001-9")]
    [InlineData("0000000a-9")]
    // Com 'a' no lugar de um dígito, a conta do verificador dá 1: só a checagem "todos são dígitos" recusa
    [InlineData("0000000a-1")]
    public void TryParse_Invalido_RetornaFalse(string? input)
    {
        AccountNumber.TryParse(input, out var number).Should().BeFalse();
        number.Should().BeNull();
    }
}
