using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Authorization;
using NovaBank.Contracts;
using NovaBank.Messaging;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.ServiceDefaults.Http;
using NovaBank.Statement.Api.Auth;
using NovaBank.Statement.Api.Endpoints;
using NovaBank.Statement.Api.Projection;
using NovaBank.Statement.Api.Queries;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// ---- Read model (MongoDB) + projeção (Kafka → Mongo) ----
builder.Services.AddStatementMongo(builder.Configuration);
builder.Services.AddKafkaConsumer<JsonObject, AccountEventsProjector>(
    builder.Configuration, Topics.AccountsEvents, AccountEventsProjector.ConsumerGroup);
builder.Services.AddScoped<GetStatementHandler>();

// ---- Segurança: JWT do Keycloak; tudo exige login (a regra de titular fica no handler) ----
builder.Services.AddNovaBankJwtBearer(builder.Configuration);
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "NovaBank — Statement API";
        document.Info.Version = "v1";
        document.Info.Description = "Extrato da conta (lado de leitura do CQRS, projetado em MongoDB).";
        return Task.CompletedTask;
    });
    options.AddDocumentTransformer<OAuth2SecuritySchemeTransformer>();
});

builder.Services.AddHealthChecks().AddCheck<MongoHealthCheck>("mongo", tags: ["ready"]);

var app = builder.Build();

// ---- Pipeline HTTP ----
app.UseNovaBankHttpDefaults();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    // Parâmetro mal formado (ex.: pageSize=abc) é erro do cliente (400), não do servidor
    StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError,
});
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
        .WithTitle("NovaBank Statement")
        .AddPreferredSecuritySchemes(OAuth2SecuritySchemeTransformer.SchemeName)
        .AddAuthorizationCodeFlow(OAuth2SecuritySchemeTransformer.SchemeName, flow =>
        {
            flow.ClientId = "novabank-web";
            flow.Pkce = Pkce.Sha256;
            flow.SelectedScopes = ["openid"];
        }))
        .AllowAnonymous();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") })
    .AllowAnonymous();

app.MapStatementEndpoints();

await app.RunAsync();

/// <summary>Exposto para os testes de integração (WebApplicationFactory).</summary>
public partial class Program;
