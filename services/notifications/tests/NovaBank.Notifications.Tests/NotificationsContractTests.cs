using System.Net.Http.Json;
using System.Text.Json;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.Testing;
using NovaBank.Testing.Pact;

namespace NovaBank.Notifications.Tests;

/// <summary>
/// Teste de contrato do lado da API: a Notifications cumpre o que o front espera (frontend/pacts)?
/// As notificações nascem de eventos: o estado publica um TransferCompleted no Kafka e espera a central mostrá-lo.
/// </summary>
[Collection(NotificationsTestGroup.Name)]
public sealed class NotificationsContractTests(NotificationsApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Api_CumpreOContratoDoFront()
    {
        var states = new ProviderStates();
        states
            .On("o usuário tem notificações", async context =>
            {
                var userId = Guid.NewGuid().ToString();
                states.Token = TestTokens.Create("cliente", "52998224725", [NovaBankRoles.Customer],
                    subject: userId, email: $"pact-{userId[..8]}@novabank.local");
                return new { notificationId = await SeedNotificationAsync(context, states.Token, userId) };
            })
            .On("o usuário é administrador", _ =>
            {
                states.Token = TestTokens.Admin();
                return Task.FromResult<object?>(null);
            });

        ProviderVerification.Verify(factory, "notifications-api", states, TestContext.Current.TestOutputHelper!.WriteLine);
    }

    private async Task<Guid> SeedNotificationAsync(ProviderStateContext context, string token, string userId)
    {
        using var client = context.Client(token);
        await client.GetAsync("/api/v1/notifications", Ct); // registra o contato (e-mail do token), como o app faz

        var transferId = Guid.NewGuid();
        await factory.Kafka.PublishAsync(Topics.TransfersCompleted, transferId.ToString(), new EventEnvelope<TransferCompletedV1>(
            EventIds.Derive(transferId, TransferCompletedV1.EventType), TransferCompletedV1.EventType, 1, DateTimeOffset.UtcNow,
            "corr-pact", new TransferCompletedV1(transferId, Guid.NewGuid(), Guid.NewGuid(), 150m, "BRL", userId)));

        // O caminho é assíncrono (Kafka → RabbitMQ → worker): espera a notificação aparecer na central
        for (var i = 0; i < 80; i++)
        {
            var items = (await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications", Ct)).GetProperty("items");
            if (items.GetArrayLength() > 0)
            {
                return items[0].GetProperty("id").GetGuid();
            }

            await Task.Delay(250, Ct);
        }

        throw new TimeoutException("A notificação não chegou à central a tempo.");
    }
}
