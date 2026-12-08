using NovaBank.SharedKernel.Domain;

namespace NovaBank.Accounts.Domain.Accounts;

// Eventos de domínio da conta. Na Fase 4 serão gravados na Outbox e publicados no Kafka (tópico accounts.events).

public sealed record AccountOpened(Guid AccountId, string Number, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);

public sealed record MoneyDeposited(Guid AccountId, decimal Amount, decimal BalanceAfter, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);

public sealed record MoneyWithdrawn(Guid AccountId, decimal Amount, decimal BalanceAfter, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);

public sealed record AccountBlocked(Guid AccountId, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);
