using NovaBank.Transfers.Domain.Transfers;

namespace NovaBank.Transfers.Application.Abstractions;

public interface ITransferRepository
{
    Task<Transfer?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Transfer?> FindByIdempotencyKeyAsync(string requestedBy, string idempotencyKey, CancellationToken cancellationToken);

    void Add(Transfer transfer);
}

/// <summary>
/// Confirma as alterações E os eventos (outbox) numa única transação.
/// É isso que torna o Transactional Outbox possível.
/// </summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Quem está pedindo (vem do token).</summary>
public interface ICurrentUser
{
    /// <summary>"sub" do token: id estável do usuário no Keycloak.</summary>
    string? UserId { get; }

    /// <summary>CPF, só dígitos. Null se o token não trouxer.</summary>
    string? Cpf { get; }

    bool IsAdmin { get; }
}

public enum IdempotencyState
{
    /// <summary>Chave livre: esta requisição ganhou o direito de executar.</summary>
    Acquired,

    /// <summary>Outra requisição com a mesma chave está executando agora.</summary>
    InProgress,

    /// <summary>Já executou: a resposta guardada deve ser devolvida de novo.</summary>
    Completed,
}

/// <summary>Resposta guardada de uma requisição idempotente.</summary>
public sealed record IdempotencyRecord(string RequestHash, int StatusCode, string Body, string ContentType, string? Location);

public sealed record IdempotencyAttempt(IdempotencyState State, string? RequestHash = null, IdempotencyRecord? Response = null);

/// <summary>Registro rápido de chaves de idempotência (Redis). O banco tem a garantia final (índice único).</summary>
public interface IIdempotencyStore
{
    Task<IdempotencyAttempt> TryBeginAsync(string key, string requestHash, CancellationToken cancellationToken);

    Task CompleteAsync(string key, IdempotencyRecord response, CancellationToken cancellationToken);

    Task ReleaseAsync(string key, CancellationToken cancellationToken);
}
