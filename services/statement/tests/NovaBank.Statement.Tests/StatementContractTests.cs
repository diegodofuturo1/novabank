using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Testing;
using NovaBank.Testing.Pact;

namespace NovaBank.Statement.Tests;

/// <summary>
/// Teste de contrato do lado da API: a Statement cumpre o que o front espera (frontend/pacts)?
/// Aqui o estado não pode ser criado por HTTP (a Statement só lê): ele publica os eventos da Accounts no Kafka
/// e espera a projeção chegar ao MongoDB, exatamente o caminho de produção.
/// </summary>
[Collection(StatementTestGroup.Name)]
public sealed class StatementContractTests(StatementApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Api_CumpreOContratoDoFront()
    {
        var states = new ProviderStates();
        states
            .On("o usuário está autenticado", _ =>
            {
                states.Token = TestTokens.Customer(CpfGenerator.Next());
                return Task.FromResult<object?>(null);
            })
            .On("a conta do usuário tem lançamentos", async context =>
            {
                var cpf = CpfGenerator.Next();
                states.Token = TestTokens.Customer(cpf);
                var accountId = await SeedAccountWithDepositAsync(cpf);
                await WaitForProjectionAsync(context, states.Token, accountId);
                return new { accountId };
            });

        ProviderVerification.Verify(factory, "statement-api", states, TestContext.Current.TestOutputHelper!.WriteLine);
    }

    private async Task<Guid> SeedAccountWithDepositAsync(string cpf)
    {
        var accountId = Guid.CreateVersion7();
        var at = DateTimeOffset.UtcNow;
        await factory.Kafka.PublishAsync(Topics.AccountsEvents, accountId.ToString(), new EventEnvelope<AccountOpenedV1>(
            Guid.NewGuid(), AccountOpenedV1.EventType, 1, at, "corr-pact",
            new AccountOpenedV1(accountId, "0001", "00000001-9", "Ana Souza", cpf, "BRL", at)));
        await factory.Kafka.PublishAsync(Topics.AccountsEvents, accountId.ToString(), new EventEnvelope<AccountEntryPostedV1>(
            Guid.CreateVersion7(), AccountEntryPostedV1.EventType, 1, at, "corr-pact",
            new AccountEntryPostedV1(accountId, EntryKinds.Deposit, 100m, 100m, "BRL", null, null, null, at.AddSeconds(1))));
        return accountId;
    }

    /// <summary>A projeção é assíncrona: só libera o verificador quando o lançamento já aparece no extrato.</summary>
    private static async Task WaitForProjectionAsync(ProviderStateContext context, string token, Guid accountId)
    {
        using var client = context.Client(token);
        for (var i = 0; i < 80; i++)
        {
            var response = await client.GetAsync($"/api/v1/statements/{accountId}", Ct);
            if (response.StatusCode == HttpStatusCode.OK
                && (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("items").GetArrayLength() > 0)
            {
                return;
            }

            await Task.Delay(250, Ct);
        }

        throw new TimeoutException("O extrato não foi projetado a tempo.");
    }
}
