using System.Net.Http.Json;
using NovaBank.Accounts.Application.Accounts;
using NovaBank.Testing;
using NovaBank.Testing.Pact;

namespace NovaBank.Accounts.IntegrationTests;

/// <summary>
/// Teste de contrato do lado da API: a Accounts cumpre o que o front espera (frontend/pacts)?
/// Cada estado cria um cliente NOVO (CPF próprio), para as interações não dependerem umas das outras.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AccountsContractTests(AccountsApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Api_CumpreOContratoDoFront()
    {
        var states = new ProviderStates();
        states
            .On("o usuário está autenticado", _ =>
            {
                NewCustomer(states);
                return Task.FromResult<object?>(null);
            })
            .On("o usuário ainda não tem conta", _ => Task.FromResult<object?>(new { cpf = NewCustomer(states) }))
            .On("o usuário tem uma conta", async context => await OpenAccountAsync(context, states, deposit: 0))
            .On("o usuário tem uma conta com saldo", async context => await OpenAccountAsync(context, states, deposit: 500))
            .On("existe a conta ativa de outro cliente", async context =>
            {
                var other = await OpenAccountAsync(context, states, deposit: 0);
                NewCustomer(states); // quem busca é outra pessoa
                return new { branch = other.Branch, number = other.Number };
            });

        ProviderVerification.Verify(factory, "accounts-api", states, TestContext.Current.TestOutputHelper!.WriteLine);
    }

    private static string NewCustomer(ProviderStates states)
    {
        var cpf = CpfGenerator.Next();
        states.Token = TestTokens.Customer(cpf);
        return cpf;
    }

    /// <summary>Abre a conta pela própria API (o caminho real, com todas as regras), como um cliente novo.</summary>
    private static async Task<OpenedAccount> OpenAccountAsync(ProviderStateContext context, ProviderStates states, decimal deposit)
    {
        var cpf = NewCustomer(states);
        using var client = context.Client(states.Token!);
        var response = await client.PostAsJsonAsync("/api/v1/accounts", new { cpf, holderName = "Ana Souza" }, Ct);
        response.EnsureSuccessStatusCode();
        var account = (await response.Content.ReadFromJsonAsync<AccountResponse>(Ct))!;
        if (deposit > 0)
        {
            (await client.PostAsJsonAsync($"/api/v1/accounts/{account.Id}/deposits", new { amount = deposit }, Ct))
                .EnsureSuccessStatusCode();
        }

        return new OpenedAccount(account.Id, cpf, account.Branch, account.Number);
    }

    /// <summary>Valores que voltam para o verificador (preenchem ${accountId}, ${cpf}... no pact).</summary>
    private sealed record OpenedAccount(Guid AccountId, string Cpf, string Branch, string Number);
}
