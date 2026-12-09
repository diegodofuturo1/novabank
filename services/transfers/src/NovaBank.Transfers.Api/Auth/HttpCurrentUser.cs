using NovaBank.Messaging;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.ServiceDefaults.Http;
using NovaBank.Transfers.Application.Abstractions;

namespace NovaBank.Transfers.Api.Auth;

/// <summary>Adaptador: lê o usuário das claims do token validado (implementa a porta ICurrentUser).</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? UserId => accessor.HttpContext?.User.FindFirst(NovaBankClaims.Subject)?.Value;

    public string? Cpf
    {
        get
        {
            // Só aceita o formato esperado: claim mal formada vale como "sem CPF"
            var cpf = accessor.HttpContext?.User.FindFirst(NovaBankClaims.Cpf)?.Value;
            return cpf is { Length: 11 } && cpf.All(char.IsAsciiDigit) ? cpf : null;
        }
    }

    public bool IsAdmin => accessor.HttpContext?.User.IsInRole(NovaBankRoles.Admin) == true;
}

/// <summary>
/// Correlation id da requisição atual. O CorrelationIdMiddleware já validou (ou gerou) o valor do header.
/// Fora de uma requisição (ex.: no publicador do outbox) não há HttpContext: devolve null.
/// </summary>
internal sealed class HttpCorrelationIdProvider(IHttpContextAccessor accessor) : ICorrelationIdProvider
{
    public string? CorrelationId
    {
        get
        {
            var value = accessor.HttpContext?.Request.Headers[CorrelationIdMiddleware.HeaderName].ToString();
            return string.IsNullOrEmpty(value) ? null : value;
        }
    }
}

/// <summary>Nomes das políticas de autorização da Transfers API.</summary>
public static class TransfersPolicies
{
    /// <summary>Pedir transferência: exige o papel "customer".</summary>
    public const string Customer = "transfers:customer";
}
