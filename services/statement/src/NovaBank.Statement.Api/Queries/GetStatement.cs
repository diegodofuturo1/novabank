using System.Buffers.Text;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using NovaBank.Contracts.Events;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.Statement.Api.Projection;

namespace NovaBank.Statement.Api.Queries;

/// <summary>Parâmetros da consulta, como vieram na query string (ainda não validados).</summary>
/// <param name="From">Início do período (inclusivo), ISO 8601 com fuso.</param>
/// <param name="To">Fim do período (exclusivo).</param>
/// <param name="Direction">"credit" ou "debit".</param>
/// <param name="Kind">Tipo de lançamento (deposit, withdrawal, transfer_in, transfer_out, opening_balance).</param>
/// <param name="Cursor">O nextCursor da página anterior.</param>
/// <param name="PageSize">Itens por página: 1 a 100 (padrão 20).</param>
public sealed record StatementQuery(
    DateTimeOffset? From,
    DateTimeOffset? To,
    string? Direction,
    string? Kind,
    string? Cursor,
    int? PageSize);

public sealed record StatementResponse(
    StatementAccount Account,
    decimal Balance,
    string Currency,
    IReadOnlyList<StatementEntry> Items,
    string? NextCursor);

public sealed record StatementAccount(Guid Id, string Branch, string Number, string HolderName);

public sealed record StatementEntry(
    Guid Id,
    DateTimeOffset PostedAt,
    string Kind,
    string Direction,
    string Description,
    decimal Amount,
    decimal BalanceAfter,
    Guid? TransferId,
    string? CounterpartAccountNumber);

/// <summary>
/// Posição na lista: "o último item que você recebeu". Vai para o cliente como texto opaco (base64url),
/// para ele não depender do formato interno (que pode mudar).
/// </summary>
public sealed record StatementCursor(DateTime PostedAt, Guid Id)
{
    public string Encode() =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes(
            $"{PostedAt.Ticks.ToString(CultureInfo.InvariantCulture)}:{Id:N}"));

    public static StatementCursor? TryDecode(string value)
    {
        try
        {
            var parts = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(value)).Split(':');
            return parts.Length == 2
                && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                && ticks is >= 0 and <= 3155378975999999999 // DateTime.MaxValue.Ticks
                && Guid.TryParseExact(parts[1], "N", out var id)
                    ? new StatementCursor(new DateTime(ticks, DateTimeKind.Utc), id)
                    : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>Valida a query string e monta o filtro. Erros no formato do ValidationProblem (campo → mensagens).</summary>
public static class StatementQueryValidator
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public static (EntryFilter? Filter, int PageSize, Dictionary<string, string[]> Errors) Validate(Guid accountId, StatementQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var errors = new Dictionary<string, string[]>();

        var pageSize = query.PageSize ?? DefaultPageSize;
        if (pageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"Deve estar entre 1 e {MaxPageSize}."];
        }

        if (query.From is { } from && query.To is { } to && from >= to)
        {
            errors["to"] = ["Deve ser posterior a 'from'."];
        }

        if (query.Direction is { } direction && direction is not (EntryDirections.Credit or EntryDirections.Debit))
        {
            errors["direction"] = ["Use 'credit' ou 'debit'."];
        }

        if (query.Kind is { } kind && !EntryKinds.All.Contains(kind))
        {
            errors["kind"] = [$"Use um destes: {string.Join(", ", EntryKinds.All.Order(StringComparer.Ordinal))}."];
        }

        StatementCursor? cursor = null;
        if (query.Cursor is { } raw && (cursor = StatementCursor.TryDecode(raw)) is null)
        {
            errors["cursor"] = ["Cursor inválido. Use o nextCursor devolvido pela página anterior."];
        }

        if (errors.Count > 0)
        {
            return (null, pageSize, errors);
        }

        var filter = new EntryFilter(
            accountId,
            query.From?.UtcDateTime,
            query.To?.UtcDateTime,
            query.Direction,
            query.Kind,
            cursor);
        return (filter, pageSize, errors);
    }
}

/// <summary>Monta uma página do extrato. Devolve null se a conta não existe OU se o usuário não pode vê-la.</summary>
public sealed class GetStatementHandler(StatementStore store)
{
    public async Task<StatementResponse?> HandleAsync(EntryFilter filter, int pageSize, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var account = await store.FindAccountAsync(filter.AccountId, cancellationToken);
        if (account is null || !CanRead(user, account))
        {
            // Mesma resposta para "não existe" e "não é sua": não revela quais contas existem (anti-enumeração)
            return null;
        }

        // Pede um item a mais só para saber se existe próxima página
        var entries = await store.QueryEntriesAsync(filter, pageSize + 1, cancellationToken);
        var hasMore = entries.Count > pageSize;
        var page = hasMore ? entries[..pageSize] : entries;

        // Saldo atual = saldo depois do lançamento mais recente (independe dos filtros da página)
        var latest = await store.LatestEntryAsync(account.Id, cancellationToken);

        return new StatementResponse(
            new StatementAccount(account.Id, account.Branch, account.Number, account.HolderName),
            latest?.BalanceAfter ?? 0m,
            account.Currency,
            page.Select(ToResponse).ToList(),
            hasMore ? new StatementCursor(page[^1].PostedAt, page[^1].Id).Encode() : null);
    }

    /// <summary>Titular (CPF do token = CPF da conta) ou admin. Mesma regra da Accounts.</summary>
    internal static bool CanRead(ClaimsPrincipal user, AccountView account) =>
        user.IsInRole(NovaBankRoles.Admin)
        || (user.FindFirst(NovaBankClaims.Cpf)?.Value is { Length: 11 } cpf
            && string.Equals(cpf, account.HolderCpf, StringComparison.Ordinal));

    private static StatementEntry ToResponse(EntryView e) => new(
        e.Id,
        new DateTimeOffset(DateTime.SpecifyKind(e.PostedAt, DateTimeKind.Utc)),
        e.Kind,
        e.Direction,
        e.Description,
        e.Amount,
        e.BalanceAfter,
        e.TransferId,
        e.CounterpartAccountNumber);
}
