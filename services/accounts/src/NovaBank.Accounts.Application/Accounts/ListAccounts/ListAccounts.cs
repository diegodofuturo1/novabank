using FluentValidation;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Accounts.ListAccounts;

public sealed record ListAccountsQuery(string? Cpf, int Page = 1, int PageSize = 20) : IQuery<PagedResult<AccountResponse>>;

public sealed class ListAccountsValidator : AbstractValidator<ListAccountsQuery>
{
    public const int MaxPageSize = 100;

    public ListAccountsValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, MaxPageSize);
    }
}

public sealed class ListAccountsHandler(IAccountQueries queries)
    : IQueryHandler<ListAccountsQuery, PagedResult<AccountResponse>>
{
    public async Task<Result<PagedResult<AccountResponse>>> Handle(ListAccountsQuery query, CancellationToken cancellationToken)
    {
        var cpfDigits = query.Cpf is null ? null : new string(query.Cpf.Where(char.IsAsciiDigit).ToArray());
        return await queries.ListAsync(cpfDigits, query.Page, query.PageSize, cancellationToken);
    }
}
