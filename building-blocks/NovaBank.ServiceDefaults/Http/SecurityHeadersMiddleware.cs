using Microsoft.AspNetCore.Http;

namespace NovaBank.ServiceDefaults.Http;

/// <summary>
/// Headers de segurança para respostas de API (JSON). Cada um fecha uma classe de ataque no navegador:
/// <list type="bullet">
/// <item><c>X-Content-Type-Options: nosniff</c>: o navegador não "adivinha" o tipo (um JSON nunca vira script).</item>
/// <item><c>Content-Security-Policy: default-src 'none'; frame-ancestors 'none'</c>: a resposta não carrega
/// nada e não pode ser exibida em iframe (clickjacking).</item>
/// <item><c>Referrer-Policy: no-referrer</c>: URLs da API não vazam para outros sites.</item>
/// <item><c>Cache-Control: no-store</c>: saldo e dados pessoais não ficam em cache de disco/proxy.</item>
/// </list>
/// A página do Scalar (documentação) precisa carregar scripts, então fica de fora da CSP restritiva.
/// HSTS é aplicado à parte (UseHsts), só fora de desenvolvimento e só em HTTPS.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "no-referrer";
            headers.XFrameOptions = "DENY";

            if (!context.Request.Path.StartsWithSegments("/scalar"))
            {
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                headers.CacheControl = "no-store";
            }

            return Task.CompletedTask;
        });

        return next(context);
    }
}
