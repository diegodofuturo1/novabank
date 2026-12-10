using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Domain.Accounts;

/// <summary>
/// Value Object de CPF. Só existe CPF válido: a validação acontece na criação,
/// então qualquer código que recebe um <see cref="Cpf"/> pode confiar nele.
/// </summary>
public sealed record Cpf
{
    private const int Length = 11;

    private Cpf(string value) => Value = value;

    /// <summary>Somente os 11 dígitos, sem máscara.</summary>
    public string Value { get; }

    public static Result<Cpf> Create(string? input)
    {
        // Stryker disable once String : equivalente, qualquer texto sem dígito no lugar do "" vira "" no filtro
        var digits = new string((input ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

        if (digits.Length != Length || digits.Distinct().Count() == 1 || !HasValidCheckDigits(digits))
        {
            return CpfErrors.Invalid;
        }

        return new Cpf(digits);
    }

    /// <summary>Reconstrói um CPF já validado (ex.: lido do banco).</summary>
    public static Cpf FromTrusted(string value) => new(value);

    /// <summary>CPF parcialmente oculto para exibição (LGPD): ***.456.789-**</summary>
    public string Masked() => $"***.{Value[3..6]}.{Value[6..9]}-**";

    public override string ToString() => Masked();

    private static bool HasValidCheckDigits(string digits)
    {
        return CheckDigit(digits, 9) == digits[9] - '0'
            && CheckDigit(digits, 10) == digits[10] - '0';

        // Módulo 11: multiplica cada dígito por pesos decrescentes e usa o resto da divisão por 11.
        static int CheckDigit(string digits, int count)
        {
            var sum = 0;
            for (var i = 0; i < count; i++)
            {
                sum += (digits[i] - '0') * (count + 1 - i);
            }

            var remainder = sum % 11;
            return remainder < 2 ? 0 : 11 - remainder;
        }
    }
}

// Stryker disable String : campos static readonly são inicializados uma vez por processo, antes de o mutante
// ser ativado (o Stryker não consegue testá-los). Os códigos e mensagens ficam protegidos pelo ErrorCatalogTests.
public static class CpfErrors
{
    public static readonly Error Invalid = Error.Validation("cpf.invalid", "CPF inválido.");
}
