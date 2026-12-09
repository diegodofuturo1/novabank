namespace NovaBank.Contracts;

/// <summary>Tópicos do Kafka (criados pelo serviço kafka-init do docker compose, 6 partições cada).</summary>
public static class Topics
{
    public const string TransfersRequested = "transfers.requested";
    public const string TransfersCompleted = "transfers.completed";
    public const string TransfersRejected = "transfers.rejected";
    public const string AccountsEvents = "accounts.events";
}
