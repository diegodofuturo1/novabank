namespace NovaBank.ServiceDefaults.Auth;

/// <summary>Nomes das claims emitidas pelo realm "novabank" (ver infra/k8s/helm/novabank/files/keycloak).</summary>
public static class NovaBankClaims
{
    /// <summary>Identificador do usuário no Keycloak (estável, nunca muda).</summary>
    public const string Subject = "sub";

    public const string Username = "preferred_username";

    /// <summary>Lista simples de papéis do realm (mapper "realm-roles").</summary>
    public const string Roles = "roles";

    /// <summary>CPF do titular, só com dígitos (atributo do usuário que só o admin edita).</summary>
    public const string Cpf = "cpf";

    /// <summary>E-mail do usuário (escopo padrão "email" do Keycloak). Usado para o e-mail de notificação.</summary>
    public const string Email = "email";

    /// <summary>Nome completo (escopo "profile").</summary>
    public const string Name = "name";
}

/// <summary>Papéis do realm.</summary>
public static class NovaBankRoles
{
    public const string Customer = "customer";

    public const string Admin = "admin";
}
