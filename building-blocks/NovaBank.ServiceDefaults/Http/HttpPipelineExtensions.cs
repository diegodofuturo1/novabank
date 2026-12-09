using Microsoft.AspNetCore.Builder;

namespace NovaBank.ServiceDefaults.Http;

public static class HttpPipelineExtensions
{
    /// <summary>Correlation id + headers de segurança. Registre logo no início do pipeline.</summary>
    public static IApplicationBuilder UseNovaBankHttpDefaults(this IApplicationBuilder app) =>
        app.UseMiddleware<CorrelationIdMiddleware>()
           .UseMiddleware<SecurityHeadersMiddleware>();
}
