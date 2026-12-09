using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using NovaBank.ServiceDefaults.Auth;

namespace NovaBank.Notifications.Api.Auth;

/// <summary>
/// Descreve no OpenAPI que a API usa OAuth2 (Authorization Code + PKCE no Keycloak).
/// Com isso o Scalar mostra o botão de login e envia o token nas chamadas de teste.
/// </summary>
internal sealed class OAuth2SecuritySchemeTransformer(IOptions<AuthSettings> settings) : IOpenApiDocumentTransformer
{
    public const string SchemeName = "keycloak";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var authority = settings.Value.Authority.TrimEnd('/');

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.OAuth2,
            Description = "Login no Keycloak (realm novabank).",
            Flows = new OpenApiOAuthFlows
            {
                AuthorizationCode = new OpenApiOAuthFlow
                {
                    AuthorizationUrl = new Uri($"{authority}/protocol/openid-connect/auth"),
                    TokenUrl = new Uri($"{authority}/protocol/openid-connect/token"),
                    Scopes = new Dictionary<string, string> { ["openid"] = "Identidade do usuário" },
                },
            },
        };

        document.Security ??= [];
        document.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(SchemeName, document)] = ["openid"],
        });

        return Task.CompletedTask;
    }
}
