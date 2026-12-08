using Microsoft.EntityFrameworkCore;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.Infrastructure.Persistence.Repositories;

internal sealed class AccountRepository(AccountsDbContext db) : IAccountRepository
{
    public Task<Account?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Accounts.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken cancellationToken) =>
        db.Accounts.AnyAsync(a => a.HolderCpf == cpf, cancellationToken);

    public void Add(Account account) => db.Accounts.Add(account);
}
