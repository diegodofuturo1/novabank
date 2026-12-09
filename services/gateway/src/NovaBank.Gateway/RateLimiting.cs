using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using NovaBank.ServiceDefaults.Auth;

namespace NovaBank.Gateway;

/// <summary>Limites do token bucket (seção "RateLimiting").</summary>
public sealed class RateLimitSettings
{
    public const string SectionName = "RateLimiting";

    /// <summary>Tamanho do balde: quantas requisições seguidas cabem numa rajada.</summary>
    public int TokenLimit { get; set; } = 20;

    /// <summary>Quantas fichas voltam ao balde a cada período (ritmo sustentado).</summary>
    public int TokensPerPeriod { get; set; } = 10;

    public int ReplenishmentPeriodSeconds { get; set; } = 1;
}

public static class RateLimiting
{
    /// <summary>Política aplicada às rotas do proxy (ver "RateLimiterPolicy" no appsettings).</summary>
    public const string PerUserPolicy = "per-user";

    /// <summary>
    /// Token bucket por usuário: cada um tem seu balde de fichas; cada requisição gasta uma; o balde
    /// se recarrega num ritmo fixo. Permite rajadas curtas (abrir uma tela faz várias chamadas)
    /// e barra abuso contínuo (robô, força bruta, script em loop) com HTTP 429.
    /// A partição é o "sub" do token; sem token, o IP. Um usuário abusivo não afeta os outros.
    /// </summary>
    public static IServiceCollection AddGatewayRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RateLimitSettings>(configuration.GetSection(RateLimitSettings.SectionName));

        return services.AddRateLimiter(options =>
        {
            options.AddPolicy(PerUserPolicy, context =>
            {
                var settings = context.RequestServices.GetRequiredService<IOptions<RateLimitSettings>>().Value;
                var partitionKey = PartitionKey(context);

                return RateLimitPartition.GetTokenBucketLimiter(partitionKey, _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = settings.TokenLimit,
                    TokensPerPeriod = settings.TokensPerPeriod,
                    ReplenishmentPeriod = TimeSpan.FromSeconds(settings.ReplenishmentPeriodSeconds),
                    QueueLimit = 0,             // sem fila: excedeu, recusa na hora
                    AutoReplenishment = true,
                });
            });

            options.OnRejected = async (context, cancellationToken) =>
            {
                var response = context.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;

                // Retry-After: o cliente sabe quanto esperar antes de tentar de novo
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                await context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails =
                    {
                        Status = StatusCodes.Status429TooManyRequests,
                        Title = "Muitas requisições",
                        Detail = "Limite de requisições excedido. Aguarde alguns segundos e tente novamente.",
                        Extensions = { ["code"] = "gateway.rate_limited" },
                    },
                });
            };
        });
    }

    // Atrás de um load balancer, o IP real vem de X-Forwarded-For (configurar UseForwardedHeaders na Fase 6).
    private static string PartitionKey(HttpContext context) =>
        context.User.FindFirstValue(NovaBankClaims.Subject) is { } subject
            ? $"user:{subject}"
            : $"ip:{context.Connection.RemoteIpAddress}";
}
