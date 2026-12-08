using Microsoft.EntityFrameworkCore;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.Infrastructure.Persistence.Repositories;

/// <summary>
/// Usa uma SEQUENCE do PostgreSQL: atômica e segura mesmo com várias instâncias da API rodando em paralelo
/// (um "MAX(numero) + 1" geraria números duplicados sob concorrência).
/// </summary>
internal sealed class AccountNumberGenerator(AccountsDbContext db) : IAccountNumberGenerator
{
    // SQL constante (sem interpolação de valores externos) → sem risco de SQL injection.
    private const string NextValueSql = "SELECT nextval('" + AccountsDbContext.AccountNumberSequence + "') AS \"Value\"";

    public async Task<AccountNumber> NextAsync(CancellationToken cancellationToken)
    {
        var next = await db.Database
            .SqlQueryRaw<long>(NextValueSql)
            .SingleAsync(cancellationToken);

        return AccountNumber.FromSequence(next);
    }
}
