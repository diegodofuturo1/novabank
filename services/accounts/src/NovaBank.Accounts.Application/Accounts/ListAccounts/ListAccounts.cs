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

public sealed class ListAccountsHandler(IAccountQueries queries, ICurrentUser currentUser)
    : IQueryHandler<ListAccountsQuery, PagedResult<AccountResponse>>
{
    public async Task<Result<PagedResult<AccountResponse>>> Handle(ListAccountsQuery query, CancellationToken cancellationToken)
    {
        var cpfFilter = query.Cpf is null ? null : new string(query.Cpf.Where(char.IsAsciiDigit).ToArray());
        if (string.IsNullOrEmpty(cpfFilter))
        {
            cpfFilter = null;
        }

        if (!currentUser.IsAdmin)
        {
            if (currentUser.Cpf is null)
            {
                return new PagedResult<AccountResponse>([], query.Page, query.PageSize, 0);
            }

            if (cpfFilter is not null && cpfFilter != currentUser.Cpf)
            {
                return AccessErrors.ListAnotherCpf;
            }

            // Cliente: o filtro por CPF é OBRIGATÓRIO e vem do token, não da URL
            cpfFilter = currentUser.Cpf;
        }

        return await queries.ListAsync(cpfFilter, query.Page, query.PageSize, cancellationToken);
    }
}
