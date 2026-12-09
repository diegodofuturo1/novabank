using MediatR;
using NovaBank.Accounts.Api.Auth;
using NovaBank.Accounts.Api.Extensions;
using NovaBank.Accounts.Application.Accounts;
using NovaBank.Accounts.Application.Accounts.Deposit;
using NovaBank.Accounts.Application.Accounts.FindRecipient;
using NovaBank.Accounts.Application.Accounts.GetAccount;
using NovaBank.Accounts.Application.Accounts.ListAccounts;
using NovaBank.Accounts.Application.Accounts.OpenAccount;
using NovaBank.Accounts.Application.Accounts.Withdraw;

namespace NovaBank.Accounts.Api.Endpoints;

public sealed record OpenAccountRequest(string Cpf, string HolderName);

public sealed record AmountRequest(decimal Amount);

/// <summary>
/// Endpoints REST de contas. Os endpoints são "finos": traduzem HTTP → comando/query e Result → HTTP.
/// Toda regra fica na Application/Domain.
/// </summary>
public static class AccountsEndpoints
{
    private const string GetAccountRoute = "GetAccount";

    public static IEndpointRouteBuilder MapAccountsEndpoints(this IEndpointRouteBuilder app)
    {
        // Todo o grupo exige token válido (401 sem ele). Quem pode ver QUAL conta é decidido no handler
        // (autorização por recurso); escrever exige o papel "customer" (403 sem ele).
        var group = app.MapGroup("/api/v1/accounts")
            .WithTags("Accounts")
            .RequireAuthorization();

        group.MapPost("/", OpenAccount)
            .RequireAuthorization(AccountsPolicies.Customer)
            .WithName("OpenAccount")
            .WithSummary("Abre uma conta corrente")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .Produces<AccountResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Antes de /{id:guid} só por clareza: "recipient" não é GUID, então as rotas não competem
        group.MapGet("/recipient", FindRecipient)
            .RequireAuthorization(AccountsPolicies.Customer)
            .WithName("FindRecipient")
            .WithSummary("Busca o destinatário de uma transferência por agência e número (nome mascarado)")
            .Produces<RecipientResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/{id:guid}", GetAccount)
            .WithName(GetAccountRoute)
            .WithSummary("Consulta uma conta e seu saldo")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .Produces<AccountResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);

        group.MapGet("/", ListAccounts)
            .WithName("ListAccounts")
            .WithSummary("Lista contas com paginação (filtro opcional por CPF)")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .Produces<PagedResult<AccountResponse>>()
            .ProducesValidationProblem();

        group.MapPost("/{id:guid}/deposits", Deposit)
            .RequireAuthorization(AccountsPolicies.Customer)
            .WithName("Deposit")
            .WithSummary("Deposita um valor na conta")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .Produces<BalanceResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapPost("/{id:guid}/withdrawals", Withdraw)
            .RequireAuthorization(AccountsPolicies.Customer)
            .WithName("Withdraw")
            .WithSummary("Saca um valor da conta")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .Produces<BalanceResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        return app;
    }

    private static async Task<IResult> OpenAccount(OpenAccountRequest request, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new OpenAccountCommand(request.Cpf, request.HolderName), ct);
        return result.IsSuccess
            ? Results.CreatedAtRoute(GetAccountRoute, new { id = result.Value.Id }, result.Value)
            : result.ToProblem();
    }

    private static async Task<IResult> GetAccount(Guid id, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetAccountQuery(id), ct);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToProblem();
    }

    private static async Task<IResult> FindRecipient(string? branch, string? number, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new FindRecipientQuery(branch ?? string.Empty, number ?? string.Empty), ct);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToProblem();
    }

    private static async Task<IResult> ListAccounts(ISender sender, CancellationToken ct, string? cpf = null, int page = 1, int pageSize = 20)
    {
        var result = await sender.Send(new ListAccountsQuery(cpf, page, pageSize), ct);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToProblem();
    }

    private static async Task<IResult> Deposit(Guid id, AmountRequest request, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new DepositCommand(id, request.Amount), ct);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToProblem();
    }

    private static async Task<IResult> Withdraw(Guid id, AmountRequest request, ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new WithdrawCommand(id, request.Amount), ct);
        return result.IsSuccess ? Results.Ok(result.Value) : result.ToProblem();
    }
}
