using NovaBank.Accounts.Application.Abstractions;
using NovaBank.ServiceDefaults.Auth;

namespace NovaBank.Accounts.Api.Auth;

/// <summary>Adaptador: lê o usuário das claims do token validado (implementa a porta ICurrentUser).</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? Cpf
    {
        get
        {
            // Só aceita o formato esperado: uma claim mal formada vale como "sem CPF" (não enxerga nada)
            var cpf = accessor.HttpContext?.User.FindFirst(NovaBankClaims.Cpf)?.Value;
            return cpf is { Length: 11 } && cpf.All(char.IsAsciiDigit) ? cpf : null;
        }
    }

    public bool IsAdmin => accessor.HttpContext?.User.IsInRole(NovaBankRoles.Admin) == true;
}

/// <summary>Nomes das políticas de autorização da Accounts API.</summary>
public static class AccountsPolicies
{
    /// <summary>Operações de cliente (abrir conta, depositar, sacar): exige o papel "customer".</summary>
    public const string Customer = "accounts:customer";
}
