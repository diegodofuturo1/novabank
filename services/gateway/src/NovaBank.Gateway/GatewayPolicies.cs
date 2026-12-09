namespace NovaBank.Gateway;

/// <summary>Políticas de autorização usadas pelas rotas do proxy (campo "AuthorizationPolicy" no appsettings).</summary>
public static class GatewayPolicies
{
    /// <summary>Qualquer token válido do realm. O que cada usuário pode fazer é decidido no serviço.</summary>
    public const string Authenticated = "authenticated";
}
