using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using NovaBank.Accounts.Api.Auth;
using NovaBank.Accounts.Api.Endpoints;
using NovaBank.Accounts.Api.Extensions;
using NovaBank.Accounts.Application;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Infrastructure;
using NovaBank.Accounts.Infrastructure.Persistence;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.ServiceDefaults.Http;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Não anuncia o servidor ("Server: Kestrel"): menos informação para quem faz reconhecimento
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// ---- Serviços (injeção de dependência) ----
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// ---- Segurança ----
// Autenticação: quem é você? (valida o JWT do Keycloak)
builder.Services.AddNovaBankJwtBearer(builder.Configuration);
// Autorização: o que você pode fazer?
builder.Services.AddAuthorizationBuilder()
    // Seguro por padrão: endpoint sem regra explícita exige usuário autenticado.
    // Um endpoint novo esquecido sem [Authorize] continua protegido; o público precisa de AllowAnonymous.
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(AccountsPolicies.Customer, policy => policy.RequireRole(NovaBankRoles.Customer));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddSingleton<NovaBank.Messaging.ICorrelationIdProvider, HttpCorrelationIdProvider>();

// Contrato JSON estrito: números só como número (o padrão "web" também aceita "100" como string,
// o que faria o OpenAPI declarar o tipo "number | string" e sujaria os tipos gerados no frontend).
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "NovaBank — Accounts API";
        document.Info.Version = "v1";
        document.Info.Description = "Abertura de contas, consulta de saldo e operações de caixa.";
        return Task.CompletedTask;
    });
    options.AddDocumentTransformer<OAuth2SecuritySchemeTransformer>();
});

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AccountsDbContext>("postgres", tags: ["ready"]);

var app = builder.Build();

// ---- Pipeline HTTP (a ordem dos middlewares importa) ----
app.UseNovaBankHttpDefaults();      // correlation id + headers de segurança (valem até para erros)
app.UseExceptionHandler();
app.UseStatusCodePages();           // 401/403/404 sem corpo viram ProblemDetails

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();                  // "use só HTTPS por 1 ano" (enviado apenas em respostas HTTPS)
}

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();                                      // /openapi/v1.json
    app.MapScalarApiReference(options => options
        .WithTitle("NovaBank Accounts")
        .AddPreferredSecuritySchemes(OAuth2SecuritySchemeTransformer.SchemeName)
        .AddAuthorizationCodeFlow(OAuth2SecuritySchemeTransformer.SchemeName, flow =>
        {
            flow.ClientId = "novabank-web";
            flow.Pkce = Pkce.Sha256;
            flow.SelectedScopes = ["openid"];
        }))
        .AllowAnonymous();                                                  // /scalar
}

if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await app.ApplyMigrationsAsync();
}

// liveness: o processo está de pé? (não consulta dependências)
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
// readiness: pode receber tráfego? (banco acessível)
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") })
    .AllowAnonymous();

app.MapAccountsEndpoints();

await app.RunAsync();

/// <summary>Exposto para os testes de integração (WebApplicationFactory).</summary>
public partial class Program;
