using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using NovaBank.Gateway;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.ServiceDefaults.Http;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// ---- Autenticação: o gateway recusa token inválido ANTES de gastar recurso dos serviços ----
// Os serviços validam de novo (defesa em profundidade / zero trust): ninguém confia só na rede.
builder.Services.AddNovaBankJwtBearer(builder.Configuration);
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(GatewayPolicies.Authenticated, policy => policy.RequireAuthenticatedUser());

builder.Services.AddProblemDetails();
builder.Services.AddGatewayRateLimiting(builder.Configuration);

// ---- CORS: quais sites podem chamar o gateway pelo navegador ----
// Em dev o Angular usa proxy (mesma origem) e nem precisa disto; em produção a SPA fica em outro
// domínio (CDN). Lista explícita de origens: nunca "*" numa API autenticada.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins(allowedOrigins)
    .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
    // Idempotency-Key: POSTs de dinheiro (transferências) | Location/Idempotent-Replayed: respostas do 202
    // X-Requested-With e X-SignalR-User-Agent: o cliente SignalR do navegador manda no negotiate (hub de notificações)
    .WithHeaders(
        "Authorization", "Content-Type", CorrelationIdMiddleware.HeaderName, "Idempotency-Key", "X-Requested-With", "X-SignalR-User-Agent")
    .WithExposedHeaders(CorrelationIdMiddleware.HeaderName, "Retry-After", "Location", "Idempotent-Replayed")
    .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));

// ---- Proxy reverso: rotas e destinos vêm do appsettings (seção ReverseProxy) ----
builder.Services.AddReverseProxy().LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

builder.Services.AddHealthChecks();

var app = builder.Build();

// A ordem importa: identificar o usuário → limitar pela identidade → autorizar → encaminhar
app.UseNovaBankHttpDefaults();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapReverseProxy();

await app.RunAsync();

/// <summary>Exposto para os testes (WebApplicationFactory).</summary>
public partial class Program;
