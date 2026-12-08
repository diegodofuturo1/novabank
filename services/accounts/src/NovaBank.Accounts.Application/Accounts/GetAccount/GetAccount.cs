using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Accounts.GetAccount;

public sealed record GetAccountQuery(Guid AccountId) : IQuery<AccountResponse>;

public sealed class GetAccountHandler(IAccountQueries queries) : IQueryHandler<GetAccountQuery, AccountResponse>
{
    public async Task<Result<AccountResponse>> Handle(GetAccountQuery query, CancellationToken cancellationToken)
    {
        var account = await queries.GetByIdAsync(query.AccountId, cancellationToken);
        return account is null ? AccountErrors.NotFound(query.AccountId) : account;
    }
}
