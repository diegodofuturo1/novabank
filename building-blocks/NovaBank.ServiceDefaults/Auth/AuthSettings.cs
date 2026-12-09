using System.ComponentModel.DataAnnotations;

namespace NovaBank.ServiceDefaults.Auth;

/// <summary>
/// Configuração do provedor de identidade (seção "Auth" do appsettings / variáveis Auth__*).
/// Nenhum segredo aqui: a API só precisa saber QUEM emite os tokens e PARA QUEM eles valem.
/// </summary>
public sealed class AuthSettings
{
    public const string SectionName = "Auth";

    /// <summary>URL do realm no Keycloak. Dela vem o documento de discovery e as chaves públicas (JWKS).</summary>
    [Required]
    public string Authority { get; set; } = string.Empty;

    /// <summary>Valor obrigatório na claim "aud": um token emitido para outra API é recusado.</summary>
    [Required]
    public string Audience { get; set; } = string.Empty;

    /// <summary>Exige HTTPS para baixar o discovery. Só pode ser false em desenvolvimento local.</summary>
    public bool RequireHttpsMetadata { get; set; } = true;
}
