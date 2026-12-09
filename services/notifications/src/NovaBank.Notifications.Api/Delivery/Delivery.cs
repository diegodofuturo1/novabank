using System.Security.Claims;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MimeKit;
using NovaBank.Notifications.Api.Domain;
using NovaBank.Notifications.Api.Persistence;
using NovaBank.Notifications.Api.Rabbit;
using NovaBank.ServiceDefaults.Auth;

namespace NovaBank.Notifications.Api.Delivery;

// Comandos levam só o id: o conteúdo está no banco ("claim check"). A mensagem fica pequena e o dado
// pessoal (e-mail) não trafega pelo broker.

/// <summary>Enviar o e-mail de uma notificação.</summary>
public sealed record SendEmailCommand(Guid NotificationId);

/// <summary>Empurrar uma notificação para o app aberto (tempo real).</summary>
public sealed record PushNotificationCommand(Guid NotificationId);

/// <summary>O que o app recebe (pelo hub e pela API).</summary>
public sealed record NotificationResponse(
    Guid Id, string Kind, string Title, string Message, Guid? TransferId, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt)
{
    public bool IsRead => ReadAt is not null;

    public static NotificationResponse From(Notification n)
    {
        ArgumentNullException.ThrowIfNull(n);
        return new NotificationResponse(n.Id, n.Kind, n.Title, n.Message, n.TransferId, n.CreatedAt, n.ReadAt);
    }
}

// ---------------------------------------------------------------- Push (SignalR)

/// <summary>
/// Hub de tempo real: o app conecta (WebSocket) e fica ouvindo "notification".
/// Cada conexão é associada ao usuário pelo "sub" do token (<see cref="SubjectUserIdProvider"/>), então o servidor
/// manda para "o usuário X" e todas as abas/dispositivos dele recebem.
/// </summary>
[Authorize]
public sealed class NotificationsHub(ContactRegistry contacts) : Hub
{
    public const string Route = "/hubs/notifications";
    public const string NotificationMethod = "notification";

    public override async Task OnConnectedAsync()
    {
        await contacts.TouchAsync(Context.User, Context.ConnectionAborted);
        await base.OnConnectedAsync();
    }
}

/// <summary>O SignalR identifica o usuário pelo NameIdentifier; aqui usamos o "sub" do Keycloak.</summary>
public sealed class SubjectUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) =>
        connection?.User.FindFirst(NovaBankClaims.Subject)?.Value;
}

/// <summary>
/// Worker de push. Se o usuário não estiver com o app aberto, a mensagem simplesmente não chega a ninguém:
/// tudo bem, a notificação está na central (banco) e aparece quando ele abrir. Push é "melhor esforço".
/// Com várias réplicas da API, o SignalR precisaria de um backplane (Redis) para alcançar conexões em outra réplica.
/// </summary>
internal sealed class PushNotificationHandler(NotificationsDbContext db, IHubContext<NotificationsHub> hub)
    : ICommandHandler<PushNotificationCommand>
{
    public async Task HandleAsync(PushNotificationCommand command, CancellationToken cancellationToken)
    {
        var notification = await db.Notifications.AsNoTracking().SingleOrDefaultAsync(n => n.Id == command.NotificationId, cancellationToken)
            ?? throw new InvalidOperationException($"Notificação {command.NotificationId} não existe.");

        await hub.Clients.User(notification.UserId)
            .SendAsync(NotificationsHub.NotificationMethod, NotificationResponse.From(notification), cancellationToken);
    }
}

// ---------------------------------------------------------------- E-mail

/// <summary>Seção "Smtp" do appsettings (em dev, o Mailpit: http://localhost:8025 mostra os e-mails).</summary>
public sealed class SmtpSettings
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = "localhost";

    public int Port { get; set; } = 1025;

    public string From { get; set; } = "NovaBank <nao-responda@novabank.local>";

    /// <summary>Em produção: true (STARTTLS) e usuário/senha. O Mailpit de dev aceita texto puro.</summary>
    public bool UseStartTls { get; set; }
}

public interface IEmailSender
{
    Task SendAsync(string to, string? toName, string subject, string body, CancellationToken cancellationToken);
}

/// <summary>SMTP com MailKit (o SmtpClient do .NET é considerado obsoleto pela própria Microsoft).</summary>
internal sealed class MailKitEmailSender(IOptions<SmtpSettings> settings) : IEmailSender
{
    public async Task SendAsync(string to, string? toName, string subject, string body, CancellationToken cancellationToken)
    {
        var smtp = settings.Value;
        using var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(smtp.From));
        message.To.Add(new MailboxAddress(toName ?? string.Empty, to));
        message.Subject = subject;
        message.Body = new TextPart("plain") { Text = body };

        using var client = new SmtpClient();
        await client.ConnectAsync(smtp.Host, smtp.Port, smtp.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.None, cancellationToken);
        await client.SendAsync(new SendRequest(message), cancellationToken); // MailKit 5: envio descrito por um SendRequest
        await client.DisconnectAsync(quit: true, cancellationToken);
    }
}

/// <summary>
/// Worker de e-mail. Idempotente "o bastante": confere <see cref="Notification.EmailSentAt"/> antes de enviar.
/// Se o processo cair entre enviar e gravar, o e-mail sai duas vezes (at-least-once): SMTP não participa de
/// transação, então o máximo possível é reduzir essa janela, não eliminá-la.
/// </summary>
internal sealed partial class SendEmailHandler(
    NotificationsDbContext db, IEmailSender email, TimeProvider clock, ILogger<SendEmailHandler> logger)
    : ICommandHandler<SendEmailCommand>
{
    public async Task HandleAsync(SendEmailCommand command, CancellationToken cancellationToken)
    {
        var notification = await db.Notifications.SingleOrDefaultAsync(n => n.Id == command.NotificationId, cancellationToken)
            ?? throw new InvalidOperationException($"Notificação {command.NotificationId} não existe.");
        if (notification.EmailSentAt is not null)
        {
            return; // comando repetido: o e-mail já saiu
        }

        var contact = await db.UserContacts.AsNoTracking().SingleOrDefaultAsync(c => c.UserId == notification.UserId, cancellationToken);
        if (contact is null)
        {
            // Sem e-mail conhecido (o usuário ainda não abriu o app desde a Fase 4.4): fica só na central
            LogNoContact(notification.Id);
            return;
        }

        await email.SendAsync(contact.Email, contact.Name, $"NovaBank: {notification.Title}", notification.Message, cancellationToken);
        notification.MarkEmailSent(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Notificação {NotificationId}: usuário sem e-mail conhecido, e-mail não enviado")]
    private partial void LogNoContact(Guid notificationId);
}

// ---------------------------------------------------------------- Contatos

/// <summary>Guarda o e-mail do usuário a partir do token (claim "email") quando ele usa o app.</summary>
public sealed class ContactRegistry(NotificationsDbContext db, TimeProvider clock)
{
    public async Task TouchAsync(ClaimsPrincipal? user, CancellationToken cancellationToken)
    {
        var userId = user?.FindFirst(NovaBankClaims.Subject)?.Value;
        var emailAddress = user?.FindFirst(NovaBankClaims.Email)?.Value;
        if (userId is null || string.IsNullOrWhiteSpace(emailAddress))
        {
            return;
        }

        var name = user!.FindFirst(NovaBankClaims.Name)?.Value;
        var contact = await db.UserContacts.SingleOrDefaultAsync(c => c.UserId == userId, cancellationToken);
        if (contact is null)
        {
            db.UserContacts.Add(UserContact.Create(userId, emailAddress, name, clock.GetUtcNow()));
        }
        else if (!contact.Update(emailAddress, name, clock.GetUtcNow()))
        {
            return; // nada mudou: não grava
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Duas abas conectando ao mesmo tempo: a outra gravou primeiro. Sem problema.
            db.ChangeTracker.Clear();
        }
    }
}
