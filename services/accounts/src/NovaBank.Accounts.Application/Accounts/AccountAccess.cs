using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Accounts;

/// <summary>
/// Autorização POR RECURSO: além de "é cliente?", responde "esta conta é DESTE cliente?".
/// Sem isso, qualquer cliente logado leria a conta de outro só trocando o id na URL:
/// é a falha nº 1 do OWASP API Security Top 10 (BOLA, Broken Object Level Authorization).
///
/// Regras:
/// <list type="bullet">
/// <item>Ver: o titular ou um admin. Para os demais a conta "não existe" (404), para não revelar ids válidos.</item>
/// <item>Movimentar (depósito/saque): só o titular. Um admin que não é o titular recebe 403.</item>
/// </list>
/// </summary>
public static class AccountAccess
{
    public static bool Owns(this ICurrentUser user, Cpf holder) =>
        user.Cpf is not null && string.Equals(user.Cpf, holder.Value, StringComparison.Ordinal);

    public static bool CanView(this ICurrentUser user, Cpf holder) => user.IsAdmin || user.Owns(holder);

    /// <summary>Carrega a conta para movimentação: 404 se o usuário não pode vê-la, 403 se vê mas não é o titular.</summary>
    public static async Task<Result<Account>> GetForMovementAsync(
        this IAccountRepository accounts, Guid accountId, ICurrentUser user, CancellationToken cancellationToken)
    {
        var account = await accounts.GetByIdAsync(accountId, cancellationToken);
        if (account is null || !user.CanView(account.HolderCpf))
        {
            return AccountErrors.NotFound(accountId);
        }

        return user.Owns(account.HolderCpf) ? account : AccessErrors.NotOwner;
    }
}

/// <summary>Erros de autorização (HTTP 403). Códigos estáveis para o frontend.</summary>
public static class AccessErrors
{
    public static readonly Error OpenForAnotherCpf =
        Error.Forbidden("access.open_for_another_cpf", "Você só pode abrir conta no seu próprio CPF.");

    public static readonly Error ListAnotherCpf =
        Error.Forbidden("access.list_another_cpf", "Você só pode consultar as suas próprias contas.");

    public static readonly Error NotOwner =
        Error.Forbidden("access.not_owner", "Somente o titular pode movimentar esta conta.");
}
