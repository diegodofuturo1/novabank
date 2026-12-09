using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using NovaBank.ServiceDefaults.Auth;

namespace NovaBank.Testing;

/// <summary>
/// Emissor de tokens para testes: faz o papel do Keycloak, assinando JWTs com uma chave RSA gerada na hora.
/// A API valida esses tokens com as MESMAS regras de produção (assinatura, iss, aud, exp);
/// só a origem da chave pública muda (em memória, em vez do JWKS do Keycloak).
/// </summary>
public static class TestTokens
{
    public const string Issuer = "https://test-idp.novabank.local/realms/novabank";
    public const string Audience = "novabank-api";

    private static readonly RsaSecurityKey Key = new(RSA.Create(2048)) { KeyId = "test-key" };

    /// <summary>Uma chave diferente: tokens assinados com ela simulam falsificação.</summary>
    private static readonly RsaSecurityKey ForgedKey = new(RSA.Create(2048)) { KeyId = "test-key" };

    public static string Customer(string cpf, string username = "cliente") =>
        Create(username, cpf, [NovaBankRoles.Customer]);

    public static string Admin(string cpf = "39053344705") =>
        Create("admin", cpf, [NovaBankRoles.Customer, NovaBankRoles.Admin]);

    public static string Create(
        string username,
        string? cpf,
        IEnumerable<string> roles,
        string audience = Audience,
        DateTime? expires = null,
        bool forged = false,
        string? subject = null,
        string? email = null)
    {
        var claims = new List<Claim>
        {
            new(NovaBankClaims.Subject, subject ?? Guid.NewGuid().ToString()),
            new(NovaBankClaims.Username, username),
        };
        if (email is not null)
        {
            claims.Add(new Claim(NovaBankClaims.Email, email));
        }

        if (cpf is not null)
        {
            claims.Add(new Claim(NovaBankClaims.Cpf, cpf));
        }

        claims.AddRange(roles.Select(role => new Claim(NovaBankClaims.Roles, role)));

        var expiresAt = expires ?? DateTime.UtcNow.AddMinutes(5);
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Subject = new ClaimsIdentity(claims),
            NotBefore = expiresAt.AddMinutes(-10),
            IssuedAt = expiresAt.AddMinutes(-10),
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(forged ? ForgedKey : Key, SecurityAlgorithms.RsaSha256),
        });
    }

    /// <summary>
    /// Troca a origem das chaves: em vez de baixar o discovery do Keycloak, confia na chave de teste.
    /// Chame em ConfigureTestServices (roda depois da configuração da aplicação).
    /// </summary>
    public static IServiceCollection UseTestTokens(this IServiceCollection services) =>
        services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            options.Authority = null;
            options.Configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
            options.Configuration.SigningKeys.Add(Key);
            options.TokenValidationParameters.ValidIssuer = Issuer;
        });
}
