using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.Application.Accounts;

/// <summary>DTO de saída da conta. O CPF sai mascarado (LGPD).</summary>
public sealed record AccountResponse(
    Guid Id,
    string Branch,
    string Number,
    string HolderName,
    string HolderCpf,
    decimal Balance,
    string Currency,
    string Status,
    DateTimeOffset OpenedAt)
{
    public static AccountResponse From(Account account) => new(
        account.Id,
        account.Branch,
        account.Number.Value,
        account.HolderName,
        account.HolderCpf.Masked(),
        account.Balance.Amount,
        account.Balance.Currency,
        account.Status.ToString(),
        account.OpenedAt);
}

public sealed record BalanceResponse(Guid AccountId, decimal Balance, string Currency)
{
    public static BalanceResponse From(Account account) =>
        new(account.Id, account.Balance.Amount, account.Balance.Currency);
}

/// <summary>Página de resultados.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
