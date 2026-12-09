using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using NovaBank.Notifications.Api.Delivery;
using NovaBank.Notifications.Api.Persistence;
using NovaBank.Notifications.Api.Rabbit;
using NovaBank.ServiceDefaults.Auth;

namespace NovaBank.Notifications.Api.Endpoints;

public sealed record NotificationListResponse(IReadOnlyList<NotificationResponse> Items, int UnreadCount);

public sealed record ReplayResponse(string Queue, int Replayed);

/// <summary>Central de notificações (cada um vê só as suas) e operação da DLQ (admin).</summary>
public static class NotificationsEndpoints
{
    public const string AdminPolicy = "notifications:admin";
    public const int MaxLimit = 100;

    public static IEndpointRouteBuilder MapNotificationsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/notifications").WithTags("Notifications").RequireAuthorization();

        group.MapGet("/", List)
            .WithName("ListNotifications")
            .WithSummary("Minhas notificações, das mais novas para as mais antigas, e quantas não li");

        group.MapPost("/{id:guid}/read", MarkRead)
            .WithName("MarkNotificationRead")
            .WithSummary("Marca uma notificação como lida (idempotente)");

        group.MapPost("/read-all", MarkAllRead)
            .WithName("MarkAllNotificationsRead")
            .WithSummary("Marca todas as minhas notificações como lidas");

        var admin = group.MapGroup("/admin/dead-letters").RequireAuthorization(AdminPolicy).WithTags("Notifications Admin");

        admin.MapGet("/", ListDeadLetters)
            .WithName("ListDeadLetters")
            .WithSummary("Quantas mensagens estão paradas em cada DLQ");

        admin.MapPost("/{queue}/replay", Replay)
            .WithName("ReplayDeadLetters")
            .WithSummary("Devolve as mensagens da DLQ para a fila de trabalho (depois de corrigir a causa)");

        return app;
    }

    private static string UserId(HttpContext http) =>
        http.User.FindFirst(NovaBankClaims.Subject)?.Value ?? throw new InvalidOperationException("Token sem 'sub'.");

    private static async Task<Results<Ok<NotificationListResponse>, ValidationProblem>> List(
        int? limit, HttpContext http, NotificationsDbContext db, ContactRegistry contacts, CancellationToken cancellationToken)
    {
        var take = limit ?? 20;
        if (take is < 1 or > MaxLimit)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["limit"] = [$"Deve estar entre 1 e {MaxLimit}."] });
        }

        // Usar o app é o momento em que aprendemos (ou atualizamos) o e-mail do usuário
        await contacts.TouchAsync(http.User, cancellationToken);

        var userId = UserId(http);
        var mine = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        var items = await mine.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(take).ToListAsync(cancellationToken);
        var unread = await mine.CountAsync(n => n.ReadAt == null, cancellationToken);
        return TypedResults.Ok(new NotificationListResponse(items.Select(NotificationResponse.From).ToList(), unread));
    }

    private static async Task<Results<NoContent, NotFound>> MarkRead(
        Guid id, HttpContext http, NotificationsDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var userId = UserId(http);
        // Filtra pelo dono na própria consulta: a notificação de outra pessoa "não existe" (404, anti-BOLA)
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.UserId == userId, cancellationToken);
        if (notification is null)
        {
            return TypedResults.NotFound();
        }

        notification.MarkRead(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> MarkAllRead(HttpContext http, NotificationsDbContext db, TimeProvider clock, CancellationToken cancellationToken)
    {
        var userId = UserId(http);
        var now = clock.GetUtcNow();
        // Um UPDATE direto no banco, sem carregar as entidades
        await db.Notifications
            .Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(n => n.ReadAt, now), cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<IReadOnlyList<DeadLetterQueueInfo>>> ListDeadLetters(DeadLetterAdmin admin, CancellationToken cancellationToken) =>
        TypedResults.Ok(await admin.ListAsync(cancellationToken));

    private static async Task<Results<Ok<ReplayResponse>, NotFound>> Replay(string queue, DeadLetterAdmin admin, CancellationToken cancellationToken)
    {
        if (!RabbitTopology.WorkQueues.ContainsKey(queue))
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(new ReplayResponse(queue, await admin.ReplayAsync(queue, max: 1000, cancellationToken)));
    }
}
