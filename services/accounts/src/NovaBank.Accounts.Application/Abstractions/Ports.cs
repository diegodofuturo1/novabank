using NovaBank.Accounts.Application.Accounts;
using NovaBank.Accounts.Domain.Accounts;

namespace NovaBank.Accounts.Application.Abstractions;

// Portas (interfaces) definidas pela Application e implementadas pela Infrastructure.
// É a Inversão de Dependência (o "D" do SOLID): o caso de uso não sabe que existe EF Core ou PostgreSQL.

/// <summary>Repositório do agregado Account (lado de escrita).</summary>
public interface IAccountRepository
{
    Task<Account?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ExistsByCpfAsync(Cpf cpf, CancellationToken cancellationToken);

    void Add(Account account);
}

/// <summary>Confirma todas as alterações rastreadas em uma única transação.</summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Gera números de conta únicos.</summary>
public interface IAccountNumberGenerator
{
    Task<AccountNumber> NextAsync(CancellationToken cancellationToken);
}

/// <summary>Consultas de leitura otimizadas (sem carregar o agregado inteiro).</summary>
public interface IAccountQueries
{
    Task<AccountResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<AccountResponse>> ListAsync(string? cpf, int page, int pageSize, CancellationToken cancellationToken);
}
