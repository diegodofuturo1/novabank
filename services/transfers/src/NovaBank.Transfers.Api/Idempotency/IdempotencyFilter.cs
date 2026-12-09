using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.Transfers.Application.Abstractions;

namespace NovaBank.Transfers.Api.Idempotency;

/// <summary>
/// Torna um POST idempotente pelo header <c>Idempotency-Key</c> (padrão usado por Stripe, Adyen e o draft IETF).
/// O cliente gera uma chave única por OPERAÇÃO e a reenvia em toda retentativa (timeout, queda de rede...).
/// <list type="bullet">
///   <item>1ª vez: executa e guarda a resposta.</item>
///   <item>Repetição com o mesmo corpo: devolve a MESMA resposta, sem executar de novo (header Idempotent-Replayed).</item>
///   <item>Repetição enquanto a 1ª ainda executa: 409 + Retry-After.</item>
///   <item>Mesma chave com outro corpo: 422 (é erro do cliente, não uma retentativa).</item>
/// </list>
/// </summary>
public sealed partial class IdempotencyFilter<TRequest>(IIdempotencyStore store, ILogger<IdempotencyFilter<TRequest>> logger)
    : IEndpointFilter
    where TRequest : class
{
    public const string HeaderName = "Idempotency-Key";
    public const string ReplayedHeaderName = "Idempotent-Replayed";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var http = context.HttpContext;

        var idempotencyKey = http.Request.Headers[HeaderName].ToString();
        if (string.IsNullOrEmpty(idempotencyKey))
        {
            return Problem(StatusCodes.Status400BadRequest, "idempotency.key_required",
                $"O header {HeaderName} é obrigatório (ex.: um UUID gerado pelo cliente para esta operação).");
        }

        if (!SafeKey().IsMatch(idempotencyKey))
        {
            return Problem(StatusCodes.Status400BadRequest, "idempotency.key_invalid",
                $"O header {HeaderName} deve ter de 8 a 100 caracteres: letras, números, '-' ou '_'.");
        }

        // A chave é POR USUÁRIO: a mesma chave de dois clientes diferentes não colide
        var userId = http.User.FindFirst(NovaBankClaims.Subject)?.Value ?? "anonymous";
        var storeKey = $"idempotency:transfers:{userId}:{idempotencyKey}";
        var requestHash = Hash(context.Arguments.OfType<TRequest>().Single());

        var attempt = await store.TryBeginAsync(storeKey, requestHash, http.RequestAborted);
        switch (attempt.State)
        {
            case IdempotencyState.Completed when attempt.RequestHash == requestHash:
                LogReplayed(idempotencyKey);
                return Replay(http, attempt.Response!);

            case IdempotencyState.Completed or IdempotencyState.InProgress when attempt.RequestHash != requestHash:
                return Problem(StatusCodes.Status422UnprocessableEntity, "idempotency.key_reused",
                    "Esta Idempotency-Key já foi usada com outros dados. Gere uma chave nova para uma nova operação.");

            case IdempotencyState.InProgress:
                http.Response.Headers.RetryAfter = "1";
                return Problem(StatusCodes.Status409Conflict, "idempotency.in_progress",
                    "Uma requisição com esta Idempotency-Key ainda está sendo processada. Tente novamente em instantes.");
        }

        // Adquirimos a chave: executa o endpoint gravando a resposta num buffer, para guardar os bytes exatos
        var originalBody = http.Response.Body;
        using var buffer = new MemoryStream();
        http.Response.Body = buffer;
        try
        {
            var result = await next(context);
            if (result is not IResult httpResult)
            {
                throw new InvalidOperationException($"{nameof(IdempotencyFilter<TRequest>)} exige endpoints que retornem IResult.");
            }

            await httpResult.ExecuteAsync(http);
        }
        catch
        {
            // Falhou (exceção → 4xx/5xx do GlobalExceptionHandler): libera a chave para o cliente tentar de novo
            http.Response.Body = originalBody;
            await store.ReleaseAsync(storeKey, CancellationToken.None);
            throw;
        }

        http.Response.Body = originalBody;
        var status = http.Response.StatusCode;
        if (status >= 500)
        {
            await store.ReleaseAsync(storeKey, CancellationToken.None);
        }
        else
        {
            var record = new IdempotencyRecord(
                requestHash,
                status,
                Encoding.UTF8.GetString(buffer.ToArray()),
                http.Response.ContentType ?? "application/json",
                http.Response.Headers.Location.ToString() is { Length: > 0 } location ? location : null);
            // Sem cancelamento: a operação JÁ aconteceu, a resposta precisa ser guardada mesmo se o cliente desistiu
            await store.CompleteAsync(storeKey, record, CancellationToken.None);
        }

        buffer.Position = 0;
        await buffer.CopyToAsync(originalBody, http.RequestAborted);
        return Results.Empty; // a resposta já foi escrita
    }

    private static IResult Replay(HttpContext http, IdempotencyRecord response)
    {
        http.Response.Headers[ReplayedHeaderName] = "true";
        if (response.Location is not null)
        {
            http.Response.Headers.Location = response.Location;
        }

        return Results.Text(response.Body, response.ContentType, Encoding.UTF8, response.StatusCode);
    }

    private static IResult Problem(int status, string code, string detail) => Results.Problem(
        statusCode: status,
        title: status == StatusCodes.Status400BadRequest ? "Requisição inválida" : "Conflito de idempotência",
        detail: detail,
        extensions: new Dictionary<string, object?> { ["code"] = code });

    /// <summary>SHA-256 do corpo: guardamos só a "impressão digital", não os dados.</summary>
    private static string Hash(TRequest request) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));

    [GeneratedRegex("^[A-Za-z0-9_-]{8,100}$")]
    private static partial Regex SafeKey();

    [LoggerMessage(Level = LogLevel.Information, Message = "Requisição idempotente repetida: devolvendo a resposta guardada da chave {IdempotencyKey}")]
    private partial void LogReplayed(string idempotencyKey);
}
