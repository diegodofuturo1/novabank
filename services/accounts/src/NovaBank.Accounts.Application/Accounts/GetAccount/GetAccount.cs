using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Accounts.GetAccount;

public sealed record GetAccountQuery(Guid AccountId) : IQuery<AccountResponse>;

public sealed class GetAccountHandler(IAccountQueries queries, ICurrentUser currentUser)
    : IQueryHandler<GetAccountQuery, AccountResponse>
{
    public async Task<Result<AccountResponse>> Handle(GetAccountQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAdmin && currentUser.Cpf is null)
        {
            return AccountErrors.NotFound(query.AccountId);
        }

        // Admin enxerga qualquer conta; cliente só encontra a conta se for o titular.
        // O filtro vai no SQL: a conta de outra pessoa nem chega a ser lida.
        var holderCpf = currentUser.IsAdmin ? null : currentUser.Cpf;
        var account = await queries.GetByIdAsync(query.AccountId, holderCpf, cancellationToken);
        return account is null ? AccountErrors.NotFound(query.AccountId) : account;
    }
}
