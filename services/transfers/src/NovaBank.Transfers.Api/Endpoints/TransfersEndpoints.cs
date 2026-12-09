using Microsoft.AspNetCore.Mvc;
using NovaBank.Transfers.Api.Auth;
using NovaBank.Transfers.Api.Extensions;
using NovaBank.Transfers.Api.Idempotency;
using NovaBank.Transfers.Application.Transfers;

namespace NovaBank.Transfers.Api.Endpoints;

public sealed record TransferRequest(Guid SourceAccountId, Guid DestinationAccountId, decimal Amount);

/// <summary>
/// Endpoints de transferência. O POST responde <b>202 Accepted</b>: o pedido foi registrado, mas o
/// resultado (débito/crédito) sai depois, de forma assíncrona. O cliente acompanha pelo GET.
/// </summary>
public static class TransfersEndpoints
{
    private const string GetTransferRoute = "GetTransfer";

    public static IEndpointRouteBuilder MapTransfersEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/transfers")
            .WithTags("Transfers")
            .RequireAuthorization();

        group.MapPost("/", RequestTransfer)
            .RequireAuthorization(TransfersPolicies.Customer)
            .AddEndpointFilter<IdempotencyFilter<TransferRequest>>()
            .WithName("RequestTransfer")
            .WithSummary("Pede uma transferência entre contas (assíncrona, idempotente)")
            .WithDescription("Envie o header Idempotency-Key (ex.: um UUID) e reenvie a MESMA chave nas retentativas.")
            .Produces<TransferResponse>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        group.MapGet("/{id:guid}", GetTransfer)
            .WithName(GetTransferRoute)
            .WithSummary("Consulta uma transferência e seu status")
            .Produces<TransferResponse>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<IResult> RequestTransfer(
        TransferRequest request,
        // Opcional no binding: quem exige e valida é o IdempotencyFilter (que responde 400 com uma mensagem clara)
        [FromHeader(Name = IdempotencyFilter<TransferRequest>.HeaderName)] string? idempotencyKey,
        RequestTransferHandler handler,
        LinkGenerator links,
        HttpContext http,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(
            new RequestTransferCommand(request.SourceAccountId, request.DestinationAccountId, request.Amount, idempotencyKey!),
            cancellationToken);

        return result.IsSuccess
            ? TypedResults.Accepted(links.GetPathByName(http, GetTransferRoute, new { id = result.Value.Id }), result.Value)
            : result.ToProblem();
    }

    private static async Task<IResult> GetTransfer(Guid id, GetTransferHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(id, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblem();
    }
}
