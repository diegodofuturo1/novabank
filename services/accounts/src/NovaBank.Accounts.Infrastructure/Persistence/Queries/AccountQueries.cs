using Microsoft.EntityFrameworkCore;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Application.Accounts;
using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.Infrastructure.Persistence.Queries;

/// <summary>
/// Lado de leitura (CQRS): AsNoTracking dispensa o change tracking do EF, deixando a consulta mais leve.
/// </summary>
internal sealed class AccountQueries(AccountsDbContext db) : IAccountQueries
{
    public async Task<AccountResponse?> GetByIdAsync(Guid id, string? holderCpf, CancellationToken cancellationToken)
    {
        var query = db.Accounts.AsNoTracking().Where(a => a.Id == id);
        if (holderCpf is not null)
        {
            var holder = Cpf.FromTrusted(holderCpf);
            query = query.Where(a => a.HolderCpf == holder);
        }

        var account = await query.FirstOrDefaultAsync(cancellationToken);
        return account is null ? null : AccountResponse.From(account);
    }

    public async Task<PagedResult<AccountResponse>> ListAsync(string? cpf, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.Accounts.AsNoTracking();

        if (!string.IsNullOrEmpty(cpf))
        {
            var filter = Cpf.FromTrusted(cpf);
            query = query.Where(a => a.HolderCpf == filter);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(a => a.OpenedAt)
            .ThenBy(a => a.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<AccountResponse>(items.Select(AccountResponse.From).ToList(), page, pageSize, total);
    }

    public Task<Account?> FindActiveByNumberAsync(string branch, AccountNumber number, CancellationToken cancellationToken) =>
        db.Accounts.AsNoTracking()
            .Where(a => a.Branch == branch && a.Number == number && a.Status == AccountStatus.Active)
            .FirstOrDefaultAsync(cancellationToken);
}
