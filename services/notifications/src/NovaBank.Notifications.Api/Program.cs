using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using NovaBank.Notifications.Api;
using NovaBank.Notifications.Api.Auth;
using NovaBank.Notifications.Api.Delivery;
using NovaBank.Notifications.Api.Endpoints;
using NovaBank.Notifications.Api.Persistence;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.ServiceDefaults.Http;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// ---- Kafka (dispatcher) + RabbitMQ (workers) + PostgreSQL + SignalR ----
builder.Services.AddNotifications(builder.Configuration);

// ---- Segurança ----
builder.Services.AddNovaBankJwtBearer(builder.Configuration); // aceita ?access_token= só em /hubs (WebSocket)
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(NotificationsEndpoints.AdminPolicy, policy => policy.RequireRole(NovaBankRoles.Admin));

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict);

builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "NovaBank — Notifications API";
        document.Info.Version = "v1";
        document.Info.Description = "Central de notificações, operação da DLQ e hub SignalR em /hubs/notifications.";
        return Task.CompletedTask;
    });
    options.AddDocumentTransformer<OAuth2SecuritySchemeTransformer>();
});

builder.Services.AddHealthChecks()
    .AddDbContextCheck<NotificationsDbContext>("postgres", tags: ["ready"])
    .AddCheck<RabbitHealthCheck>("rabbitmq", tags: ["ready"]);

var app = builder.Build();

// ---- Pipeline HTTP ----
app.UseNovaBankHttpDefaults();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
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
        .WithTitle("NovaBank Notifications")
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
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().Database.MigrateAsync();
}

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") })
    .AllowAnonymous();

app.MapNotificationsEndpoints();
app.MapHub<NotificationsHub>(NotificationsHub.Route);

await app.RunAsync();

/// <summary>Exposto para os testes de integração (WebApplicationFactory).</summary>
public partial class Program;
