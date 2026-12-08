using System.Diagnostics;
using MediatR;
using Microsoft.Extensions.Logging;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Behaviors;

/// <summary>Registra início, fim, duração e falhas de negócio de cada caso de uso.</summary>
public sealed partial class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);

        var name = typeof(TRequest).Name;
        var start = Stopwatch.GetTimestamp();

        var response = await next(cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        if (response is Result { IsFailure: true } failure)
        {
            LogFailure(name, failure.Error.Code, elapsed);
        }
        else
        {
            LogSuccess(name, elapsed);
        }

        return response;
    }

    // LoggerMessage source generator: logs estruturados e sem alocação extra (mais performático que logger.LogInformation($"...")).
    [LoggerMessage(Level = LogLevel.Information, Message = "{Request} concluído em {ElapsedMs:0.0} ms")]
    private partial void LogSuccess(string request, double elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Request} falhou com {ErrorCode} em {ElapsedMs:0.0} ms")]
    private partial void LogFailure(string request, string errorCode, double elapsedMs);
}
