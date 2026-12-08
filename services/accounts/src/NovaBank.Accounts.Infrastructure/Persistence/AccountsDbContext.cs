using Microsoft.EntityFrameworkCore;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.SharedKernel.Domain;

namespace NovaBank.Accounts.Infrastructure.Persistence;

/// <summary>
/// DbContext do serviço Accounts. Também é a Unit of Work: todas as alterações rastreadas
/// são confirmadas juntas, numa única transação, no SaveChanges.
/// </summary>
public sealed class AccountsDbContext(DbContextOptions<AccountsDbContext> options) : DbContext(options), IUnitOfWork
{
    public const string AccountNumberSequence = "account_number_seq";

    public DbSet<Account> Accounts => Set<Account>();

    async Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
    {
        await SaveChangesAsync(cancellationToken);

        // Fase 1: os eventos ficam só em memória. Na Fase 4 eles serão gravados na tabela Outbox
        // DENTRO desta mesma transação e publicados no Kafka por um processo em background.
        foreach (var entry in ChangeTracker.Entries<AggregateRoot<Guid>>())
        {
            entry.Entity.ClearDomainEvents();
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>(AccountNumberSequence).StartsAt(1).IncrementsBy(1);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AccountsDbContext).Assembly);
    }
}
