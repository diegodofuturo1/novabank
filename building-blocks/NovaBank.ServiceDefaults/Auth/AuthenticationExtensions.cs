using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace NovaBank.ServiceDefaults.Auth;

public static class AuthenticationExtensions
{
    /// <summary>Prefixo das rotas de hub SignalR (tempo real), as únicas que aceitam o token na query string.</summary>
    public const string HubsPath = "/hubs";

    /// <summary>
    /// Valida tokens JWT emitidos pelo Keycloak. Para cada requisição o middleware confere:
    /// assinatura (chave pública baixada do JWKS do realm), emissor (iss), audiência (aud) e validade (exp/nbf).
    /// Nenhuma chamada ao Keycloak por requisição: as chaves ficam em cache e são renovadas sozinhas.
    /// </summary>
    public static AuthenticationBuilder AddNovaBankJwtBearer(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthSettings>()
            .Bind(configuration.GetSection(AuthSettings.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<AuthSettings>>((options, settings) =>
            {
                var auth = settings.Value;
                options.Authority = auth.Authority;
                options.Audience = auth.Audience;
                options.RequireHttpsMetadata = auth.RequireHttpsMetadata;

                // Mantém os nomes originais das claims ("sub", "roles"...). Sem isso o .NET as renomeia
                // para URIs longas do padrão WS-Federation (http://schemas.xmlsoap.org/...).
                options.MapInboundClaims = false;
                options.TokenValidationParameters.NameClaimType = NovaBankClaims.Username;
                options.TokenValidationParameters.RoleClaimType = NovaBankClaims.Roles;

                // Tolerância de relógio entre servidores. O padrão (5 min) dobraria a vida útil de um token de 5 min.
                options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);

                // WebSocket no navegador não aceita o header Authorization: o cliente SignalR manda o token em
                // ?access_token=. Aceito SÓ nas rotas de hub: em qualquer outra, token na URL vazaria em logs,
                // histórico do navegador e cabeçalho Referer.
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var token = context.Request.Query["access_token"].ToString();
                        if (token.Length > 0 && context.Request.Path.StartsWithSegments(HubsPath))
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                };
            });

        return services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
    }
}
