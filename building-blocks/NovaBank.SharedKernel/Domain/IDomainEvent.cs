namespace NovaBank.SharedKernel.Domain;

/// <summary>Fato relevante que aconteceu no domínio. Nome sempre no passado (ex.: AccountOpened).</summary>
public interface IDomainEvent
{
    Guid EventId { get; }

    DateTimeOffset OccurredAt { get; }
}

/// <summary>Base imutável para eventos de domínio.</summary>
public abstract record DomainEvent(DateTimeOffset OccurredAt) : IDomainEvent
{
    public Guid EventId { get; } = Guid.CreateVersion7();
}
