namespace NovaBank.Testing.Pact;

/// <summary>
/// Os "given" dos contratos do front: para cada nome de estado, um handler que prepara os dados na API real.
/// O nome é contrato (vem do pact); se o front pedir um estado sem handler, a verificação falha dizendo qual.
/// </summary>
/// <remarks>
/// O pact NÃO leva token (o interceptor do front é quem põe o Authorization, e ele não participa do teste de
/// contrato). Então o handler também decide QUEM é o usuário: define <see cref="Token"/>, e o middleware de
/// verificação coloca esse token em cada requisição que o verificador fizer em seguida.
/// </remarks>
public sealed class ProviderStates
{
    private readonly Dictionary<string, Func<ProviderStateContext, Task<object?>>> _setups = new(StringComparer.Ordinal);

    /// <summary>Token do usuário da interação em andamento (o último estado preparado define).</summary>
    public string? Token { get; set; }

    /// <summary>
    /// Registra um estado. O objeto devolvido vira os valores de "fromProviderState" do pact
    /// (ex.: <c>new { accountId }</c> preenche <c>${accountId}</c> no caminho da requisição).
    /// </summary>
    public ProviderStates On(string state, Func<ProviderStateContext, Task<object?>> setup)
    {
        _setups.Add(state, setup);
        return this;
    }

    internal Task<object?> SetupAsync(string state, ProviderStateContext context) =>
        _setups.TryGetValue(state, out var setup)
            ? setup(context)
            : throw new InvalidOperationException($"O pact pede o estado '{state}', mas a API não tem handler para ele.");
}

/// <summary>O que um handler de estado pode usar: a API real (por HTTP) e o container de DI dela.</summary>
/// <param name="Services">Serviços da aplicação em teste.</param>
/// <param name="BaseAddress">Endereço da API real (Kestrel).</param>
public sealed record ProviderStateContext(IServiceProvider Services, Uri BaseAddress)
{
    /// <summary>Cliente HTTP da API autenticado com <paramref name="token"/> (para semear dados pela própria API).</summary>
    public HttpClient Client(string token)
    {
        var client = new HttpClient { BaseAddress = BaseAddress };
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return client;
    }
}
