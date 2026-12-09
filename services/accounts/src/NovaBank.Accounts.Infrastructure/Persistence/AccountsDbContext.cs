using Microsoft.EntityFrameworkCore;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.Messaging.Inbox;
using NovaBank.Messaging.Outbox;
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

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    async Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
    {
        await SaveChangesAsync(cancellationToken);

        // Os eventos de domínio da conta ainda ficam só em memória: o extrato (Fase 4.3) vai publicá-los em
        // accounts.events pelo outbox. Os eventos da saga de transferência já vão pelo outbox (TransferOutcomePublisher).
        foreach (var entry in ChangeTracker.Entries<AggregateRoot<Guid>>())
        {
            entry.Entity.ClearDomainEvents();
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>(AccountNumberSequence).StartsAt(1).IncrementsBy(1);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AccountsDbContext).Assembly);
        modelBuilder.AddOutbox();
        modelBuilder.AddInbox();
    }
}
