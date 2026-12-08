namespace NovaBank.SharedKernel.Domain;

/// <summary>
/// Raiz de agregado: a única porta de entrada para alterar o agregado.
/// Acumula os eventos de domínio gerados pelas operações, que serão publicados após a persistência
/// (Fase 4: via Transactional Outbox).
/// </summary>
public abstract class AggregateRoot<TId> : Entity<TId>
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    protected AggregateRoot(TId id)
        : base(id)
    {
    }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}
