using Microsoft.EntityFrameworkCore;
using NovaBank.Messaging;
using NovaBank.Messaging.Inbox;
using NovaBank.Messaging.Outbox;
using NovaBank.SharedKernel.Domain;
using NovaBank.Transfers.Application.Abstractions;
using NovaBank.Transfers.Domain.Transfers;
using NovaBank.Transfers.Infrastructure.Messaging;

namespace NovaBank.Transfers.Infrastructure.Persistence;

/// <summary>
/// DbContext e Unit of Work. No SaveChanges, os eventos de domínio dos agregados viram linhas no outbox
/// ANTES de gravar: transferência e evento entram no mesmo INSERT transacional.
/// </summary>
public sealed class TransfersDbContext(
    DbContextOptions<TransfersDbContext> options,
    ICorrelationIdProvider? correlation = null) : DbContext(options), IUnitOfWork
{
    public DbSet<Transfer> Transfers => Set<Transfer>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    async Task IUnitOfWork.SaveChangesAsync(CancellationToken cancellationToken)
    {
        var aggregates = ChangeTracker.Entries<AggregateRoot<Guid>>()
            .Select(entry => entry.Entity)
            .Where(aggregate => aggregate.DomainEvents.Count > 0)
            .ToList();

        foreach (var aggregate in aggregates)
        {
            foreach (var domainEvent in aggregate.DomainEvents)
            {
                OutboxMessages.Add(TransferEventMapper.ToOutbox(domainEvent, correlation?.CorrelationId));
            }

            aggregate.ClearDomainEvents();
        }

        // Um único SaveChanges = uma única transação no PostgreSQL
        await SaveChangesAsync(cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TransfersDbContext).Assembly);
        modelBuilder.AddOutbox();
        modelBuilder.AddInbox();
    }
}
