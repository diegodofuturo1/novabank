using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using NovaBank.Messaging;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.ServiceDefaults.Http;
using NovaBank.Transfers.Api.Auth;
using NovaBank.Transfers.Api.Endpoints;
using NovaBank.Transfers.Api.Extensions;
using NovaBank.Transfers.Application;
using NovaBank.Transfers.Application.Abstractions;
using NovaBank.Transfers.Infrastructure;
using NovaBank.Transfers.Infrastructure.Persistence;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// ---- Serviços ----
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration); // Postgres + Redis + Kafka/outbox

// ---- Segurança (mesmo modelo da Accounts: JWT do Keycloak + fallback policy) ----
builder.Services.AddNovaBankJwtBearer(builder.Configuration);
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(TransfersPolicies.Customer, policy => policy.RequireRole(NovaBankRoles.Customer));
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddSingleton<ICorrelationIdProvider, HttpCorrelationIdProvider>();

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
        document.Info.Title = "NovaBank — Transfers API";
        document.Info.Version = "v1";
        document.Info.Description = "Pedidos de transferência entre contas (assíncronos e idempotentes).";
        return Task.CompletedTask;
    });
    options.AddDocumentTransformer<OAuth2SecuritySchemeTransformer>();
});

builder.Services.AddHealthChecks()
    .AddDbContextCheck<TransfersDbContext>("postgres", tags: ["ready"]);

var app = builder.Build();

// ---- Pipeline HTTP ----
app.UseNovaBankHttpDefaults();
app.UseExceptionHandler();
app.UseStatusCodePages();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference(options => options
        .WithTitle("NovaBank Transfers")
        .AddPreferredSecuritySchemes(OAuth2SecuritySchemeTransformer.SchemeName)
        .AddAuthorizationCodeFlow(OAuth2SecuritySchemeTransformer.SchemeName, flow =>
        {
            flow.ClientId = "novabank-web";
            flow.Pkce = Pkce.Sha256;
            flow.SelectedScopes = ["openid"];
        }))
        .AllowAnonymous();
}

if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await app.ApplyMigrationsAsync();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") })
    .AllowAnonymous();

app.MapTransfersEndpoints();

await app.RunAsync();

/// <summary>Exposto para os testes de integração (WebApplicationFactory).</summary>
public partial class Program;
