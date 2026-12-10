using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Domain.Common;

/// <summary>
/// Value Object de dinheiro: imutável, igualdade por valor, nunca negativo e sempre com 2 casas.
/// Usar decimal (nunca double/float) para valores monetários evita erros de arredondamento binário.
/// </summary>
public sealed record Money
{
    public const string DefaultCurrency = "BRL";

    public static readonly Money Zero = new(0m, DefaultCurrency);

    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public string Currency { get; }

    /// <summary>Cria um valor a partir de entrada externa (ex.: valor de um depósito informado pelo cliente).</summary>
    public static Result<Money> Create(decimal amount, string currency = DefaultCurrency)
    {
        if (amount <= 0)
        {
            return MoneyErrors.MustBePositive;
        }

        if (decimal.Round(amount, 2) != amount)
        {
            return MoneyErrors.TooManyDecimals;
        }

        if (currency != DefaultCurrency)
        {
            return MoneyErrors.UnsupportedCurrency(currency);
        }

        return new Money(amount, currency);
    }

    /// <summary>Reconstrói um valor já validado (ex.: lido do banco).</summary>
    public static Money FromTrusted(decimal amount, string currency) => new(amount, currency);

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount + other.Amount, Currency);
    }

    public Money Subtract(Money other)
    {
        EnsureSameCurrency(other);
        if (other.Amount > Amount)
        {
            throw new InvalidOperationException("Resultado não pode ser negativo. Verifique o saldo antes de subtrair.");
        }

        return new Money(Amount - other.Amount, Currency);
    }

    public bool IsLessThan(Money other)
    {
        EnsureSameCurrency(other);
        return Amount < other.Amount;
    }

    // Stryker disable once all : só para depuração e logs, sem regra de negócio
    public override string ToString() => $"{Currency} {Amount:N2}";

    private void EnsureSameCurrency(Money other)
    {
        if (other.Currency != Currency)
        {
            throw new InvalidOperationException($"Moedas diferentes: {Currency} e {other.Currency}.");
        }
    }
}

// Stryker disable String : campos static readonly são inicializados uma vez por processo, antes de o mutante
// ser ativado (o Stryker não consegue testá-los). Os códigos e mensagens ficam protegidos pelo ErrorCatalogTests.
public static class MoneyErrors
{
    public static readonly Error MustBePositive =
        Error.Validation("money.must_be_positive", "O valor deve ser maior que zero.");

    public static readonly Error TooManyDecimals =
        Error.Validation("money.too_many_decimals", "O valor deve ter no máximo 2 casas decimais.");

    public static Error UnsupportedCurrency(string currency) =>
        Error.Validation("money.unsupported_currency", $"Moeda '{currency}' não suportada.");
}
