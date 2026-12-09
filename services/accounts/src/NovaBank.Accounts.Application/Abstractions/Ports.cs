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

/// <summary>
/// Quem está fazendo a requisição. Na API vem das claims do token, mas a Application não sabe disso:
/// nos testes de unidade basta um dublê.
/// </summary>
public interface ICurrentUser
{
    /// <summary>CPF do usuário, só dígitos. Null se o token não trouxer (o usuário não enxerga conta nenhuma).</summary>
    string? Cpf { get; }

    /// <summary>Papel de backoffice: enxerga as contas de todos os clientes.</summary>
    bool IsAdmin { get; }
}

/// <summary>Consultas de leitura otimizadas (sem carregar o agregado inteiro).</summary>
public interface IAccountQueries
{
    /// <param name="id">Conta procurada.</param>
    /// <param name="holderCpf">Se informado, só encontra a conta se ela for deste titular (filtro no SQL).</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<AccountResponse?> GetByIdAsync(Guid id, string? holderCpf, CancellationToken cancellationToken);

    Task<PagedResult<AccountResponse>> ListAsync(string? cpf, int page, int pageSize, CancellationToken cancellationToken);

    /// <summary>Conta ATIVA com esta agência e número, ou null.</summary>
    Task<Account?> FindActiveByNumberAsync(string branch, AccountNumber number, CancellationToken cancellationToken);
}

/// <summary>
/// Publica o desfecho da transferência para o resto do sistema. A implementação grava no OUTBOX,
/// dentro da mesma transação do débito/crédito: o desfecho nunca se perde nem é anunciado sem ter acontecido.
/// </summary>
public interface ITransferOutcomePublisher
{
    void Completed(TransferExecution transfer);

    void Rejected(TransferExecution transfer, string reasonCode, string reason);
}

/// <summary>Dados de uma transferência aprovada pelo antifraude, como chegaram no evento.</summary>
public sealed record TransferExecution(
    Guid TransferId,
    Guid SourceAccountId,
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    string RequestedBy,
    string RequesterCpf,
    string? CorrelationId);
