using NovaBank.SharedKernel.Domain;

namespace NovaBank.Accounts.Domain.Accounts;

// Eventos de domínio da conta. Viram eventos de integração (Contracts/AccountEventsV1) no outbox, na mesma
// transação do saldo, e vão para o tópico accounts.events (ver Infrastructure/Messaging/AccountEventsOutboxInterceptor).

public sealed record AccountOpened(Guid AccountId, string Number, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);

public sealed record MoneyDeposited(Guid AccountId, decimal Amount, decimal BalanceAfter, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);

public sealed record MoneyWithdrawn(Guid AccountId, decimal Amount, decimal BalanceAfter, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);

public sealed record AccountBlocked(Guid AccountId, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);

// Movimentos de transferência: distintos de depósito/saque para o extrato (Fase 4.3) mostrar "TED enviada/recebida".
public sealed record TransferDebited(
    Guid AccountId, Guid TransferId, Guid CounterpartAccountId, string CounterpartAccountNumber, decimal Amount, decimal BalanceAfter, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);

public sealed record TransferCredited(
    Guid AccountId, Guid TransferId, Guid CounterpartAccountId, string CounterpartAccountNumber, decimal Amount, decimal BalanceAfter, DateTimeOffset OccurredAt)
    : DomainEvent(OccurredAt);
