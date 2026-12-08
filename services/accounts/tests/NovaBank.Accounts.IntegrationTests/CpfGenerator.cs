namespace NovaBank.Accounts.IntegrationTests;

/// <summary>Gera CPFs válidos e únicos para que os testes não interfiram uns nos outros no banco compartilhado.</summary>
internal static class CpfGenerator
{
    public static string Next()
    {
        var digits = new int[11];
        for (var i = 0; i < 9; i++)
        {
            digits[i] = Random.Shared.Next(0, 10);
        }

        digits[9] = CheckDigit(digits, 9);
        digits[10] = CheckDigit(digits, 10);
        return string.Concat(digits);
    }

    private static int CheckDigit(int[] digits, int count)
    {
        var sum = 0;
        for (var i = 0; i < count; i++)
        {
            sum += digits[i] * (count + 1 - i);
        }

        var remainder = sum % 11;
        return remainder < 2 ? 0 : 11 - remainder;
    }
}
