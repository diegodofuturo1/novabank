using NovaBank.Messaging;
using NovaBank.ServiceDefaults.Http;

namespace NovaBank.Accounts.Api.Auth;

/// <summary>
/// Correlation id da operação atual: na requisição HTTP vem do header (já validado pelo CorrelationIdMiddleware);
/// num consumidor Kafka vem da mensagem que está sendo processada (<see cref="CorrelationContext"/>).
/// Vai para os eventos do outbox (accounts.events, transfers.completed...).
/// </summary>
internal sealed class HttpCorrelationIdProvider(IHttpContextAccessor accessor) : ICorrelationIdProvider
{
    public string? CorrelationId
    {
        get
        {
            var value = accessor.HttpContext?.Request.Headers[CorrelationIdMiddleware.HeaderName].ToString();
            return string.IsNullOrEmpty(value) ? CorrelationContext.Current : value;
        }
    }
}
