using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace NovaBank.ServiceDefaults.Http;

/// <summary>
/// Garante que toda requisição tenha um X-Correlation-Id: reaproveita o que veio do cliente (se for seguro)
/// ou cria um novo. O id vai para o escopo de log, para a resposta e, no gateway, para o serviço de destino.
/// Assim uma operação pode ser seguida nos logs de todos os serviços pelo mesmo id.
/// </summary>
public sealed partial class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string HeaderName = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[HeaderName].ToString();

        // Valor vindo de fora não é confiável: um id com quebra de linha permitiria forjar linhas de log
        // (log injection) e um id enorme incharia todos os logs. Fora do formato, gera um novo.
        if (!SafeId().IsMatch(correlationId))
        {
            correlationId = Guid.NewGuid().ToString();
        }

        // Sobrescreve o header de entrada: quem vem depois (inclusive o proxy do gateway) recebe o valor limpo
        context.Request.Headers[HeaderName] = correlationId;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId }))
        {
            await next(context);
        }
    }

    [GeneratedRegex("^[A-Za-z0-9-]{8,64}$")]
    private static partial Regex SafeId();
}
