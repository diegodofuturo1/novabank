namespace NovaBank.Contracts.Events;

// Eventos da saga de transferência (coreografia). Todos usam a conta de ORIGEM como chave da mensagem,
// então os eventos de uma mesma transferência caem na mesma partição de cada tópico.

/// <summary>
/// O antifraude aprovou a transferência. Publicado pelo Fraud Worker em <see cref="Topics.TransfersApproved"/>.
/// Leva todos os dados que a Accounts precisa para executar, sem consultar a Transfers (sem acoplamento síncrono).
/// </summary>
public sealed record TransferApprovedV1(
    Guid TransferId,
    Guid SourceAccountId,
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    string RequestedBy,
    string RequesterCpf)
{
    public const string EventType = Topics.TransfersApproved;
    public const int Version = 1;
}

/// <summary>O dinheiro foi movido: débito na origem e crédito no destino, na mesma transação da Accounts.</summary>
public sealed record TransferCompletedV1(
    Guid TransferId,
    Guid SourceAccountId,
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    string RequestedBy)
{
    public const string EventType = Topics.TransfersCompleted;
    public const int Version = 1;
}

/// <summary>A transferência foi recusada. Nenhum dinheiro foi movido.</summary>
/// <param name="TransferId">Id da transferência na Transfers API.</param>
/// <param name="SourceAccountId">Conta de origem (também é a chave da mensagem).</param>
/// <param name="DestinationAccountId">Conta de destino.</param>
/// <param name="Amount">Valor pedido.</param>
/// <param name="Currency">Moeda ISO 4217.</param>
/// <param name="RequestedBy">"sub" de quem pediu (as notificações da 4.4 avisam essa pessoa).</param>
/// <param name="Stage">Quem recusou: <see cref="RejectionStages.Fraud"/> ou <see cref="RejectionStages.Accounts"/>.</param>
/// <param name="ReasonCode">Código estável (ex.: "fraud.amount_above_limit", "account.insufficient_funds").</param>
/// <param name="Reason">Mensagem legível para o cliente.</param>
public sealed record TransferRejectedV1(
    Guid TransferId,
    Guid SourceAccountId,
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    string RequestedBy,
    string Stage,
    string ReasonCode,
    string Reason)
{
    public const string EventType = Topics.TransfersRejected;
    public const int Version = 1;
}

public static class RejectionStages
{
    public const string Fraud = "fraud";
    public const string Accounts = "accounts";
}
