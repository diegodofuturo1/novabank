using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace NovaBank.Accounts.Api.Extensions;

/// <summary>
/// Ponto único que transforma exceções em respostas ProblemDetails.
/// Nunca devolve stack trace ao cliente (risco de segurança) — o detalhe vai só para o log.
/// </summary>
public sealed partial class GlobalExceptionHandler(IProblemDetailsService problemDetails, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        ProblemDetails problem = exception switch
        {
            ValidationException validation => new HttpValidationProblemDetails(
                validation.Errors
                    .GroupBy(e => ToCamelCase(e.PropertyName))
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Requisição inválida",
            },

            // Falha de binding (JSON mal formado, parâmetro obrigatório ausente). Em Development o ASP.NET
            // lança esta exceção (ThrowOnBadRequest) em vez de responder 400 direto: o status certo vem nela.
            BadHttpRequestException badRequest => Problem(
                badRequest.StatusCode,
                "Requisição inválida",
                "O corpo ou os parâmetros da requisição estão em formato inválido.",
                "bad_request"),

            // Outro processo alterou o registro entre a leitura e a gravação (concorrência otimista).
            DbUpdateConcurrencyException => Problem(
                StatusCodes.Status409Conflict,
                "Conflito de concorrência",
                "O registro foi alterado por outra operação. Tente novamente.",
                "concurrency_conflict"),

            // Constraint UNIQUE violada (ex.: duas requisições simultâneas abrindo conta com o mesmo CPF).
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => Problem(
                StatusCodes.Status409Conflict,
                "Conflito",
                "Registro duplicado.",
                "unique_violation"),

            _ => Problem(
                StatusCodes.Status500InternalServerError,
                "Erro inesperado",
                "Ocorreu um erro inesperado. Use o traceId para suporte.",
                "unexpected_error"),
        };

        if (problem.Status == StatusCodes.Status500InternalServerError)
        {
            LogUnhandled(exception, httpContext.Request.Method, httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private static ProblemDetails Problem(int status, string title, string detail, string code) => new()
    {
        Status = status,
        Title = title,
        Detail = detail,
        Extensions = { ["code"] = code },
    };

    private static string ToCamelCase(string value) =>
        string.IsNullOrEmpty(value) ? value : char.ToLowerInvariant(value[0]) + value[1..];

    [LoggerMessage(Level = LogLevel.Error, Message = "Erro não tratado em {Method} {Path}")]
    private partial void LogUnhandled(Exception exception, string method, string path);
}
