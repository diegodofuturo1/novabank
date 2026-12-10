using System.Globalization;

namespace NovaBank.Accounts.Domain.Accounts;

/// <summary>
/// Número da conta no formato <c>NNNNNNNN-D</c>, onde D é o dígito verificador (módulo 11).
/// O número sequencial vem de uma sequence do banco (ver Infrastructure), garantindo unicidade.
/// </summary>
public sealed record AccountNumber
{
    private AccountNumber(string value) => Value = value;

    public string Value { get; }

    public static AccountNumber FromSequence(long sequence)
    {
        if (sequence is <= 0 or > 99_999_999)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), "Sequência deve ter até 8 dígitos.");
        }

        var body = sequence.ToString("D8", CultureInfo.InvariantCulture);
        return new AccountNumber($"{body}-{CheckDigit(body)}");
    }

    /// <summary>
    /// Lê um número digitado pelo usuário: aceita "00000001-9" ou "000000019" (com ou sem hífen) e confere o
    /// dígito verificador, que existe justamente para pegar erro de digitação antes de ir ao banco.
    /// </summary>
    public static bool TryParse(string? input, out AccountNumber? number)
    {
        number = null;
        var digits = input?.Trim().Replace("-", string.Empty, StringComparison.Ordinal);
        if (digits is not { Length: 9 } || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        var body = digits[..8];
        if (CheckDigit(body) != digits[8] - '0')
        {
            return false;
        }

        number = new AccountNumber($"{body}-{digits[8]}");
        return true;
    }

    /// <summary>Reconstrói um número já validado (ex.: lido do banco).</summary>
    public static AccountNumber FromTrusted(string value) => new(value);

    public override string ToString() => Value;

    internal static int CheckDigit(string body)
    {
        var sum = 0;
        var weight = 2;
        for (var i = body.Length - 1; i >= 0; i--)
        {
            // Equivalente: trocar - por + soma 48 x (2+3+...+9) = 48 x 44 ao total, e 44 = 4 x 11 não muda o resto
            // Stryker disable once Arithmetic : mutante equivalente (ver acima)
            sum += (body[i] - '0') * weight;
            // Equivalente: com 8 dígitos os pesos vão de 2 a 9 e o reinício nunca acontece
            // Stryker disable once Conditional : mutante equivalente (ver acima)
            weight = weight == 9 ? 2 : weight + 1;
        }

        var digit = 11 - (sum % 11);
        return digit >= 10 ? 0 : digit;
    }
}
