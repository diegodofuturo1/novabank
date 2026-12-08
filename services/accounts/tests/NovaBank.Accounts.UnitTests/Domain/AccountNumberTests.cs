using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.UnitTests.Domain;

public sealed class AccountNumberTests
{
    [Theory]
    [InlineData(1, "00000001-9")]
    [InlineData(123456, "00123456-0")]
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

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
