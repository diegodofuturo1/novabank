namespace NovaBank.Messaging;

/// <summary>
/// Correlation id da operação em andamento (na API, vem do header X-Correlation-Id).
/// Vai para o envelope dos eventos: o mesmo id aparece nos logs da requisição HTTP e dos consumidores.
/// </summary>
public interface ICorrelationIdProvider
{
    string? CorrelationId { get; }
}
