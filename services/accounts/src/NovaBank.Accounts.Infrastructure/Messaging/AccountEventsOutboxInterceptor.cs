using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging;
using NovaBank.Messaging.Outbox;
using NovaBank.SharedKernel.Domain;

namespace NovaBank.Accounts.Infrastructure.Messaging;

/// <summary>
/// Publica o "livro-razão" da conta: transforma os eventos de DOMÍNIO das contas alteradas em eventos de
/// INTEGRAÇÃO no outbox, dentro do mesmo SaveChanges (mesma transação do saldo).
///
/// Por que um interceptor do EF Core e não código em cada handler (Deposit, Withdraw, ExecuteTransfer...)?
/// Porque assim é impossível esquecer: QUALQUER alteração de conta gravada passa por aqui. Um handler novo
/// que mexa no saldo já aparece no extrato sem ninguém lembrar de publicar nada.
///
/// Domínio e integração são separados de propósito: o evento de domínio pode mudar à vontade (é interno);
/// o de integração é contrato público, versionado, consumido por outros serviços.
/// </summary>
internal sealed class AccountEventsOutboxInterceptor(ICorrelationIdProvider correlation) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
        {
            AddToOutbox(context);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context)
        {
            AddToOutbox(context);
        }

        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        ClearEvents(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        ClearEvents(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    private void AddToOutbox(DbContext context)
    {
        // ToList: vamos adicionar linhas no ChangeTracker enquanto percorremos
        var accounts = context.ChangeTracker.Entries<Account>().Select(e => e.Entity).ToList();
        var correlationId = correlation.CorrelationId;

        foreach (var account in accounts)
        {
            foreach (var domainEvent in account.DomainEvents)
            {
                if (AccountIntegrationEvents.ToOutbox(account, domainEvent, correlationId) is { } message)
                {
                    context.Add(message);
                }
            }

            // Se o SaveChanges falhar e for chamado de novo no mesmo contexto, os eventos já viraram outbox:
            // limpa aqui para não duplicar (o outbox tracked é descartado junto com o contexto em caso de erro).
            account.ClearDomainEvents();
        }
    }

    private static void ClearEvents(DbContext? context)
    {
        foreach (var entry in context?.ChangeTracker.Entries<AggregateRoot<Guid>>() ?? [])
        {
            entry.Entity.ClearDomainEvents();
        }
    }
}

/// <summary>Tradução evento de domínio → evento de integração (contrato de accounts.events).</summary>
internal static class AccountIntegrationEvents
{
    public static OutboxMessage? ToOutbox(Account account, IDomainEvent domainEvent, string? correlationId)
    {
        var currency = account.Balance.Currency;
        return domainEvent switch
        {
            AccountOpened e => Message(account, e, AccountOpenedV1.EventType, AccountOpenedV1.Version, correlationId, new AccountOpenedV1(
                e.AccountId, account.Branch, e.Number, account.HolderName, account.HolderCpf.Value, currency, e.OccurredAt)),

            MoneyDeposited e => Entry(account, e, correlationId, new AccountEntryPostedV1(
                e.AccountId, EntryKinds.Deposit, e.Amount, e.BalanceAfter, currency, null, null, null, e.OccurredAt)),

            MoneyWithdrawn e => Entry(account, e, correlationId, new AccountEntryPostedV1(
                e.AccountId, EntryKinds.Withdrawal, e.Amount, e.BalanceAfter, currency, null, null, null, e.OccurredAt)),

            TransferDebited e => Entry(account, e, correlationId, new AccountEntryPostedV1(
                e.AccountId, EntryKinds.TransferOut, e.Amount, e.BalanceAfter, currency,
                e.TransferId, e.CounterpartAccountId, e.CounterpartAccountNumber, e.OccurredAt)),

            TransferCredited e => Entry(account, e, correlationId, new AccountEntryPostedV1(
                e.AccountId, EntryKinds.TransferIn, e.Amount, e.BalanceAfter, currency,
                e.TransferId, e.CounterpartAccountId, e.CounterpartAccountNumber, e.OccurredAt)),

            // AccountBlocked ainda não interessa a nenhum consumidor: não vira contrato público (YAGNI)
            _ => null,
        };
    }

    private static OutboxMessage Entry(Account account, IDomainEvent e, string? correlationId, AccountEntryPostedV1 data) =>
        Message(account, e, AccountEntryPostedV1.EventType, AccountEntryPostedV1.Version, correlationId, data);

    // Id do evento de integração = id do evento de domínio. Chave = conta: tudo dela na mesma partição, em ordem.
    private static OutboxMessage Message<T>(Account account, IDomainEvent e, string type, int version, string? correlationId, T data) =>
        OutboxMessage.From(
            topic: Topics.AccountsEvents,
            key: account.Id.ToString(),
            new EventEnvelope<T>(e.EventId, type, version, e.OccurredAt, correlationId, data));
}
