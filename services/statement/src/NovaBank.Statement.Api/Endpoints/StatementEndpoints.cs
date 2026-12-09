using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using NovaBank.Statement.Api.Queries;

namespace NovaBank.Statement.Api.Endpoints;

/// <summary>Extrato da conta: leitura pura do read model (o lado de escrita é a Accounts).</summary>
public static class StatementEndpoints
{
    public static IEndpointRouteBuilder MapStatementEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/statements/{accountId:guid}", GetStatement)
            .WithTags("Statement")
            .RequireAuthorization()
            .WithName("GetStatement")
            .WithSummary("Extrato da conta, do lançamento mais recente para o mais antigo")
            .WithDescription(
                "Paginação por cursor: para a próxima página, envie o nextCursor recebido (null = acabou). " +
                "Eventualmente consistente: um lançamento aparece aqui cerca de 1 segundo depois de acontecer.");

        return app;
    }

    private static async Task<Results<Ok<StatementResponse>, ValidationProblem, ProblemHttpResult>> GetStatement(
        Guid accountId,
        [AsParameters] StatementQueryParameters parameters,
        GetStatementHandler handler,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var (filter, pageSize, errors) = StatementQueryValidator.Validate(accountId, parameters.ToQuery());
        if (filter is null)
        {
            return TypedResults.ValidationProblem(errors, title: "Requisição inválida");
        }

        var statement = await handler.HandleAsync(filter, pageSize, http.User, cancellationToken);
        return statement is null
            ? TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Conta não encontrada",
                detail: $"A conta '{accountId}' não foi encontrada.",
                extensions: new Dictionary<string, object?> { ["code"] = "statement.account_not_found" })
            : TypedResults.Ok(statement);
    }

    /// <summary>Query string do extrato (o OpenAPI documenta cada parâmetro).</summary>
    public sealed record StatementQueryParameters(
        [property: FromQuery] DateTimeOffset? From,
        [property: FromQuery] DateTimeOffset? To,
        [property: FromQuery] string? Direction,
        [property: FromQuery] string? Kind,
        [property: FromQuery] string? Cursor,
        [property: FromQuery] int? PageSize)
    {
        public StatementQuery ToQuery() => new(From, To, Direction, Kind, Cursor, PageSize);
    }
}
