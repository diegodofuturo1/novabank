namespace NovaBank.Notifications.Api.Domain;

/// <summary>Um aviso para um usuário. Também é o item da "central de notificações" do app.</summary>
public sealed class Notification
{
    public const int TitleMaxLength = 100;
    public const int MessageMaxLength = 500;

    private Notification()
    {
    }

    /// <summary>Determinístico (derivado do evento de origem): o mesmo evento nunca gera duas notificações.</summary>
    public Guid Id { get; private init; }

    /// <summary>"sub" do token do destinatário.</summary>
    public string UserId { get; private init; } = string.Empty;

    public string Kind { get; private init; } = string.Empty;

    public string Title { get; private init; } = string.Empty;

    public string Message { get; private init; } = string.Empty;

    public Guid? TransferId { get; private init; }

    public DateTimeOffset CreatedAt { get; private init; }

    public DateTimeOffset? ReadAt { get; private set; }

    /// <summary>Quando o e-mail saiu. Evita mandar de novo se o comando for entregue duas vezes.</summary>
    public DateTimeOffset? EmailSentAt { get; private set; }

    public bool IsRead => ReadAt is not null;

    public static Notification Create(Guid id, string userId, string kind, string title, string message, Guid? transferId, DateTimeOffset now) =>
        new()
        {
            Id = id,
            UserId = userId,
            Kind = kind,
            Title = Truncate(title, TitleMaxLength),
            Message = Truncate(message, MessageMaxLength),
            TransferId = transferId,
            CreatedAt = now,
        };

    /// <summary>Idempotente: marcar como lida uma notificação já lida mantém a primeira data.</summary>
    public void MarkRead(DateTimeOffset now) => ReadAt ??= now;

    public void MarkEmailSent(DateTimeOffset now) => EmailSentAt ??= now;

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

public static class NotificationKinds
{
    public const string TransferCompleted = "transfer_completed";
    public const string TransferRejected = "transfer_rejected";
}

/// <summary>
/// Como falar com o usuário fora do app. Os eventos só trazem o "sub" (sem dado pessoal); o e-mail vem do
/// próprio token quando o usuário usa o app (claim "email"), e fica guardado aqui.
/// </summary>
public sealed class UserContact
{
    private UserContact()
    {
    }

    public string UserId { get; private init; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public string? Name { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static UserContact Create(string userId, string email, string? name, DateTimeOffset now) =>
        new() { UserId = userId, Email = email, Name = name, UpdatedAt = now };

    /// <summary>Devolve true se algo mudou (só então vale gravar).</summary>
    public bool Update(string email, string? name, DateTimeOffset now)
    {
        if (Email == email && Name == name)
        {
            return false;
        }

        Email = email;
        Name = name;
        UpdatedAt = now;
        return true;
    }
}
