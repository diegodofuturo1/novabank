namespace NovaBank.Contracts;

/// <summary>Tópicos do Kafka (criados pelo serviço kafka-init do docker compose, 6 partições cada).</summary>
public static class Topics
{
    /// <summary>Transfers → Fraud Worker: um cliente pediu uma transferência.</summary>
    public const string TransfersRequested = "transfers.requested";

    /// <summary>Fraud Worker → Accounts: o antifraude aprovou; pode debitar e creditar.</summary>
    public const string TransfersApproved = "transfers.approved";

    /// <summary>Accounts → Transfers (e, na 4.4, notificações): dinheiro movido.</summary>
    public const string TransfersCompleted = "transfers.completed";

    /// <summary>Fraud Worker ou Accounts → Transfers: transferência recusada (nada foi movido).</summary>
    public const string TransfersRejected = "transfers.rejected";

    /// <summary>Accounts → Statement (e notificações): abertura de conta e lançamentos (livro-razão).</summary>
    public const string AccountsEvents = "accounts.events";

    /// <summary>Mensagens que nenhum consumidor conseguiu processar depois de todas as tentativas.</summary>
    public const string DeadLetter = "novabank.dead-letter";
}
