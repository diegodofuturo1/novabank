using System.Net.Http.Json;
using NovaBank.Testing;
using NovaBank.Testing.Pact;

namespace NovaBank.Transfers.IntegrationTests;

/// <summary>Teste de contrato do lado da API: a Transfers cumpre o que o front espera (frontend/pacts)?</summary>
[Collection(ApiTestGroup.Name)]
public sealed class TransfersContractTests(TransfersApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Api_CumpreOContratoDoFront()
    {
        var states = new ProviderStates();
        states
            .On("o usuário está autenticado", _ =>
            {
                // Token novo = usuário novo (sub aleatório): ninguém enxerga transferência de outro teste
                states.Token = TestTokens.Customer("52998224725");
                return Task.FromResult<object?>(null);
            })
            .On("o usuário pediu uma transferência", async context =>
            {
                states.Token = TestTokens.Customer("52998224725");
                using var client = context.Client(states.Token);
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/transfers")
                {
                    Content = JsonContent.Create(new { sourceAccountId = Guid.NewGuid(), destinationAccountId = Guid.NewGuid(), amount = 150m }),
                };
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                var response = await client.SendAsync(request, Ct);
                response.EnsureSuccessStatusCode();
                var transfer = await response.Content.ReadFromJsonAsync<Created>(Ct);
                return new { transferId = transfer!.Id };
            });

        ProviderVerification.Verify(factory, "transfers-api", states, TestContext.Current.TestOutputHelper!.WriteLine);
    }

    private sealed record Created(Guid Id);
}
