using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using NovaBank.Contracts.Events;

namespace NovaBank.Statement.Api.Projection;

// Documentos do read model. São DESNORMALIZADOS de propósito: cada lançamento já guarda a descrição pronta,
// a direção e o saldo depois dele. A leitura do extrato não calcula nem junta nada: só filtra, ordena e devolve.
// (No lado de escrita, a Accounts, o modelo é normalizado e protege as regras; aqui o objetivo é ler rápido.)

/// <summary>Coleção "accounts": quem é o titular de cada conta (para autorizar a leitura do extrato).</summary>
public sealed class AccountView
{
    [BsonId]
    public Guid Id { get; init; }

    public string Branch { get; init; } = string.Empty;

    public string Number { get; init; } = string.Empty;

    public string HolderName { get; init; } = string.Empty;

    /// <summary>Usado só para autorizar; nunca sai na resposta da API.</summary>
    public string HolderCpf { get; init; } = string.Empty;

    public string Currency { get; init; } = "BRL";

    public DateTime OpenedAt { get; init; }

    public static AccountView From(AccountOpenedV1 e)
    {
        ArgumentNullException.ThrowIfNull(e);
        return new AccountView
        {
            Id = e.AccountId,
            Branch = e.Branch,
            Number = e.Number,
            HolderName = e.HolderName,
            HolderCpf = e.HolderCpf,
            Currency = e.Currency,
            OpenedAt = e.OpenedAt.UtcDateTime,
        };
    }
}

/// <summary>Coleção "entries": uma linha do extrato.</summary>
public sealed class EntryView
{
    /// <summary>
    /// = id do evento. É o que torna a projeção idempotente: a mesma mensagem entregue duas vezes tenta inserir
    /// o mesmo _id, o Mongo recusa (chave duplicada) e a cópia é ignorada. Não precisa de tabela Inbox.
    /// </summary>
    [BsonId]
    public Guid Id { get; init; }

    public Guid AccountId { get; init; }

    public string Kind { get; init; } = string.Empty;

    /// <summary>"credit" ou "debit": filtro comum no extrato, já calculado na projeção.</summary>
    public string Direction { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    // Decimal128: o tipo decimal do Mongo. O padrão do driver gravaria decimal como TEXTO (e "100" < "20")
    [BsonRepresentation(BsonType.Decimal128)]
    public decimal Amount { get; init; }

    [BsonRepresentation(BsonType.Decimal128)]
    public decimal BalanceAfter { get; init; }

    public string Currency { get; init; } = "BRL";

    public Guid? TransferId { get; init; }

    public Guid? CounterpartAccountId { get; init; }

    public string? CounterpartAccountNumber { get; init; }

    /// <summary>Sempre UTC (o BSON Date não guarda fuso).</summary>
    public DateTime PostedAt { get; init; }

    public static EntryView From(Guid eventId, AccountEntryPostedV1 e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!EntryKinds.All.Contains(e.Kind))
        {
            // Tipo que este serviço não conhece: não dá para mostrar certo. Vai para o dead letter (análise).
            throw new NotSupportedException($"Tipo de lançamento desconhecido: '{e.Kind}'.");
        }

        return new EntryView
        {
            Id = eventId,
            AccountId = e.AccountId,
            Kind = e.Kind,
            Direction = EntryKinds.IsDebit(e.Kind) ? EntryDirections.Debit : EntryDirections.Credit,
            Description = Describe(e),
            Amount = e.Amount,
            BalanceAfter = e.BalanceAfter,
            Currency = e.Currency,
            TransferId = e.TransferId,
            CounterpartAccountId = e.CounterpartAccountId,
            CounterpartAccountNumber = e.CounterpartAccountNumber,
            PostedAt = e.PostedAt.UtcDateTime,
        };
    }

    private static string Describe(AccountEntryPostedV1 e) => e.Kind switch
    {
        EntryKinds.Deposit => "Depósito",
        EntryKinds.Withdrawal => "Saque",
        EntryKinds.TransferOut => $"Transferência enviada para a conta {e.CounterpartAccountNumber}",
        EntryKinds.TransferIn => $"Transferência recebida da conta {e.CounterpartAccountNumber}",
        EntryKinds.OpeningBalance => "Saldo inicial",
        _ => e.Kind,
    };
}

public static class EntryDirections
{
    public const string Credit = "credit";
    public const string Debit = "debit";
}
