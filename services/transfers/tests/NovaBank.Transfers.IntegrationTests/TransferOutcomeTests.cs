using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Testing;

namespace NovaBank.Transfers.IntegrationTests;

/// <summary>
/// Último passo da saga: a Transfers recebe o desfecho pelo Kafka e atualiza o status.
/// O teste faz o papel da Accounts e do Fraud Worker, publicando os eventos.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class TransferOutcomeTests(TransfersApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<(HttpClient Client, JsonElement Transfer)> RequestAsync()
    {
        var client = factory.CreateCustomer();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/transfers")
        {
            Content = JsonContent.Create(new { sourceAccountId = Guid.NewGuid(), destinationAccountId = Guid.NewGuid(), amount = 80.10m }),
            Headers = { { "Idempotency-Key", Guid.NewGuid().ToString() } },
        };
        var response = await client.SendAsync(request, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        return (client, await response.Content.ReadFromJsonAsync<JsonElement>(Ct));
    }

    private static EventEnvelope<T> Envelope<T>(Guid transferId, string type, T data) =>
        new(EventIds.Derive(transferId, type), type, 1, DateTimeOffset.UtcNow, "corr-outcome", data);

    private static TransferCompletedV1 Completed(JsonElement t) => new(
        t.GetProperty("id").GetGuid(),
        t.GetProperty("sourceAccountId").GetGuid(),
        t.GetProperty("destinationAccountId").GetGuid(),
        t.GetProperty("amount").GetDecimal(),
        "BRL",
        "user");

    private static TransferRejectedV1 Rejected(JsonElement t, string stage, string code, string reason) => new(
        t.GetProperty("id").GetGuid(),
        t.GetProperty("sourceAccountId").GetGuid(),
        t.GetProperty("destinationAccountId").GetGuid(),
        t.GetProperty("amount").GetDecimal(),
        "BRL",
        "user",
        stage,
        code,
        reason);

    /// <summary>O consumo é assíncrono: consulta até o status sair de Requested (ou estourar o tempo).</summary>
    private static async Task<JsonElement> WaitForFinalStatusAsync(HttpClient client, Guid id)
    {
        for (var i = 0; i < 60; i++)
        {
            var transfer = await client.GetFromJsonAsync<JsonElement>($"/api/v1/transfers/{id}", Ct);
            if (transfer.GetProperty("status").GetString() != "Requested")
            {
                return transfer;
            }

            await Task.Delay(250, Ct);
        }

        throw new TimeoutException("A transferência continuou em Requested.");
    }

    [Fact]
    public async Task Completed_StatusViraCompleted()
    {
        var (client, transfer) = await RequestAsync();
        var id = transfer.GetProperty("id").GetGuid();

        await factory.Kafka.PublishAsync(Topics.TransfersCompleted, Guid.NewGuid().ToString(),
            Envelope(id, TransferCompletedV1.EventType, Completed(transfer)));
        var final = await WaitForFinalStatusAsync(client, id);

        final.GetProperty("status").GetString().Should().Be("Completed");
        final.GetProperty("processedAt").ValueKind.Should().Be(JsonValueKind.String);
        final.GetProperty("rejectionCode").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public async Task Rejected_StatusViraRejectedComMotivoParaOCliente()
    {
        var (client, transfer) = await RequestAsync();
        var id = transfer.GetProperty("id").GetGuid();

        await factory.Kafka.PublishAsync(Topics.TransfersRejected, Guid.NewGuid().ToString(),
            Envelope(id, TransferRejectedV1.EventType, Rejected(transfer, "accounts", "account.insufficient_funds", "Saldo insuficiente.")));
        var final = await WaitForFinalStatusAsync(client, id);

        final.GetProperty("status").GetString().Should().Be("Rejected");
        final.GetProperty("rejectionCode").GetString().Should().Be("account.insufficient_funds");
        final.GetProperty("rejectionReason").GetString().Should().Be("Saldo insuficiente.");
    }

    [Fact]
    public async Task DesfechoContraditorio_VaiParaODeadLetterSemMudarOStatus()
    {
        var (client, transfer) = await RequestAsync();
        var id = transfer.GetProperty("id").GetGuid();
        await factory.Kafka.PublishAsync(Topics.TransfersCompleted, Guid.NewGuid().ToString(),
            Envelope(id, TransferCompletedV1.EventType, Completed(transfer)));
        await WaitForFinalStatusAsync(client, id);

        // Depois de concluída, chega uma recusa: é um bug em algum lugar, não pode ser aplicada
        var contradictionKey = Guid.NewGuid().ToString();
        await factory.Kafka.PublishAsync(Topics.TransfersRejected, contradictionKey,
            Envelope(id, TransferRejectedV1.EventType, Rejected(transfer, "fraud", "fraud.amount_above_limit", "x")));

        var dead = factory.Kafka.ConsumeUntil(Topics.DeadLetter, m => m.Message.Key == contradictionKey);
        KafkaTestClient.Header(dead, "dlt-error").Should().Contain("Transição inválida");
        (await client.GetFromJsonAsync<JsonElement>($"/api/v1/transfers/{id}", Ct))
            .GetProperty("status").GetString().Should().Be("Completed");
    }
}
