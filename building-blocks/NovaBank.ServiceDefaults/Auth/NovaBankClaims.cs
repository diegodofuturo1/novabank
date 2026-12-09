namespace NovaBank.ServiceDefaults.Auth;

/// <summary>Nomes das claims emitidas pelo realm "novabank" (ver infra/docker/keycloak).</summary>
public static class NovaBankClaims
{
    /// <summary>Identificador do usuário no Keycloak (estável, nunca muda).</summary>
    public const string Subject = "sub";

    public const string Username = "preferred_username";

    /// <summary>Lista simples de papéis do realm (mapper "realm-roles").</summary>
    public const string Roles = "roles";

    /// <summary>CPF do titular, só com dígitos (atributo do usuário que só o admin edita).</summary>
    public const string Cpf = "cpf";
}

/// <summary>Papéis do realm.</summary>
public static class NovaBankRoles
{
    public const string Customer = "customer";

    public const string Admin = "admin";
}
