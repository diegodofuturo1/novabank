namespace NovaBank.Contracts.Events;

// Eventos do "livro-razão" da conta, publicados pela Accounts em Topics.AccountsEvents.
// Os dois tipos vão no MESMO tópico com chave = AccountId: tudo de uma conta cai na mesma partição,
// então "conta aberta" sempre chega antes dos lançamentos dela, e os lançamentos chegam na ordem em que aconteceram.
// O consumidor descobre o tipo pelo campo "type" do envelope (e ignora tipos que não conhece: tolerant reader).

/// <summary>Uma conta foi aberta (ou, na carga inicial, já existia antes da Fase 4.3).</summary>
/// <param name="AccountId">Id da conta.</param>
/// <param name="Branch">Agência (ex.: "0001").</param>
/// <param name="Number">Número da conta com dígito (ex.: "000001-9").</param>
/// <param name="HolderName">Nome do titular.</param>
/// <param name="HolderCpf">
/// CPF do titular: o extrato usa para saber quem pode ler a conta sem consultar a Accounts.
/// É dado pessoal (LGPD): tópico interno, acesso restrito, retenção limitada.
/// </param>
/// <param name="Currency">Moeda ISO 4217.</param>
/// <param name="OpenedAt">Quando a conta foi aberta.</param>
public sealed record AccountOpenedV1(
    Guid AccountId,
    string Branch,
    string Number,
    string HolderName,
    string HolderCpf,
    string Currency,
    DateTimeOffset OpenedAt)
{
    public const string EventType = "accounts.opened";
    public const int Version = 1;
}

/// <summary>
/// Um lançamento foi registrado na conta: o saldo mudou. Cada lançamento traz o saldo DEPOIS dele,
/// então o extrato mostra o saldo linha a linha sem precisar somar nada.
/// </summary>
/// <param name="AccountId">Conta lançada (também é a chave da mensagem).</param>
/// <param name="Kind">Tipo do lançamento (ver <see cref="EntryKinds"/>).</param>
/// <param name="Amount">Valor, sempre positivo. A direção (crédito/débito) vem do <paramref name="Kind"/>.</param>
/// <param name="BalanceAfter">Saldo da conta logo depois do lançamento.</param>
/// <param name="Currency">Moeda ISO 4217.</param>
/// <param name="TransferId">Transferência que gerou o lançamento (só em transfer_in/transfer_out).</param>
/// <param name="CounterpartAccountId">A outra conta da transferência.</param>
/// <param name="CounterpartAccountNumber">Número da outra conta, para o extrato mostrar "enviada para 000002-7".</param>
/// <param name="PostedAt">Quando o lançamento aconteceu.</param>
public sealed record AccountEntryPostedV1(
    Guid AccountId,
    string Kind,
    decimal Amount,
    decimal BalanceAfter,
    string Currency,
    Guid? TransferId,
    Guid? CounterpartAccountId,
    string? CounterpartAccountNumber,
    DateTimeOffset PostedAt)
{
    public const string EventType = "accounts.entry_posted";
    public const int Version = 1;
}

/// <summary>Tipos de lançamento. Texto estável: faz parte do contrato.</summary>
public static class EntryKinds
{
    public const string Deposit = "deposit";
    public const string Withdrawal = "withdrawal";
    public const string TransferIn = "transfer_in";
    public const string TransferOut = "transfer_out";

    /// <summary>Saldo que a conta já tinha quando o extrato começou a existir (carga inicial).</summary>
    public const string OpeningBalance = "opening_balance";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.Ordinal) { Deposit, Withdrawal, TransferIn, TransferOut, OpeningBalance };

    /// <summary>Lançamentos que tiram dinheiro da conta.</summary>
    public static bool IsDebit(string kind) => kind is Withdrawal or TransferOut;
}
