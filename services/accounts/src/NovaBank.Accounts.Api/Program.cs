using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using NovaBank.Accounts.Api.Endpoints;
using NovaBank.Accounts.Api.Extensions;
using NovaBank.Accounts.Application;
using NovaBank.Accounts.Infrastructure;
using NovaBank.Accounts.Infrastructure.Persistence;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---- Serviços (injeção de dependência) ----
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Contrato JSON estrito: números só como número (o padrão "web" também aceita "100" como string,
// o que faria o OpenAPI declarar o tipo "number | string" e sujaria os tipos gerados no frontend).
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "NovaBank — Accounts API";
    document.Info.Version = "v1";
    document.Info.Description = "Abertura de contas, consulta de saldo e operações de caixa.";
    return Task.CompletedTask;
}));

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AccountsDbContext>("postgres", tags: ["ready"]);

var app = builder.Build();

// ---- Pipeline HTTP (a ordem dos middlewares importa) ----
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                                                       // /openapi/v1.json
    app.MapScalarApiReference(options => options.WithTitle("NovaBank Accounts")); // /scalar
}

if (app.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await app.ApplyMigrationsAsync();
}

// liveness: o processo está de pé? (não consulta dependências)
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
// readiness: pode receber tráfego? (banco acessível)
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapAccountsEndpoints();

await app.RunAsync();

/// <summary>Exposto para os testes de integração (WebApplicationFactory).</summary>
public partial class Program;
