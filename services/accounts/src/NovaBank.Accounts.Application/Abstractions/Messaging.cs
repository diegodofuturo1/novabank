using MediatR;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Abstractions;

// CQRS: separa intenção de escrita (Command) de leitura (Query).
// Ambos retornam Result<T>, então falhas de negócio nunca viram exceção.

/// <summary>Altera estado. Ex.: abrir conta, depositar.</summary>
public interface ICommand<TResponse> : IRequest<Result<TResponse>>;

/// <summary>Apenas lê. Nunca altera estado.</summary>
public interface IQuery<TResponse> : IRequest<Result<TResponse>>;

public interface ICommandHandler<in TCommand, TResponse> : IRequestHandler<TCommand, Result<TResponse>>
    where TCommand : ICommand<TResponse>;

public interface IQueryHandler<in TQuery, TResponse> : IRequestHandler<TQuery, Result<TResponse>>
    where TQuery : IQuery<TResponse>;
