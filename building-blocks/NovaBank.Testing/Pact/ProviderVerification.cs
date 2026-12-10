using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using PactNet;
using PactNet.Infrastructure.Outputters;
using PactNet.Verifier;

namespace NovaBank.Testing.Pact;

/// <summary>
/// Verificação do lado do PROVIDER: pega o contrato que o front gerou (frontend/pacts/*.json), sobe a API de
/// verdade numa porta TCP (Kestrel: o verificador do Pact é um processo nativo, não fala com o TestServer em
/// memória) e repete cada interação, conferindo a resposta real contra o que o front espera.
/// </summary>
public static class ProviderVerification
{
    /// <summary>Endpoint que o verificador chama antes de cada interação para preparar o estado ("given").</summary>
    public const string StatesPath = "/_pact/provider-states";

    public const string Consumer = "novabank-web";

    /// <param name="factory">A factory dos testes de integração (containers já no ar).</param>
    /// <param name="provider">Nome do provider no pact, ex.: "accounts-api".</param>
    /// <param name="states">Handlers dos estados que o pact usa.</param>
    /// <param name="log">Onde escrever o relatório do verificador (ex.: a saída do teste).</param>
    public static void Verify<TProgram>(
        WebApplicationFactory<TProgram> factory, string provider, ProviderStates states, Action<string> log)
        where TProgram : class
    {
        ArgumentNullException.ThrowIfNull(factory);

        // O core nativo do Pact manda telemetria anônima por padrão: desligada (nada sai da máquina no teste)
        Environment.SetEnvironmentVariable("PACT_DO_NOT_TRACK", "true");

        // Mesma configuração da factory (mesmos containers) + o endpoint de estados e a injeção do token
        var filter = new PactStartupFilter(states);
        using var host = factory.WithWebHostBuilder(builder => builder
            // Porta 0 = o sistema escolhe uma livre. Sem isso o Kestrel cai no padrão localhost:5000 e dois
            // projetos de teste rodando em paralelo (como o dotnet test da solução faz) brigam pela mesma porta.
            .UseUrls("http://127.0.0.1:0")
            .ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(filter)));
        host.UseKestrel();
        host.StartServer();

        var baseAddress = new Uri(host.Services.GetRequiredService<IServer>()
            .Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.First());
        filter.Context = new ProviderStateContext(host.Services, baseAddress);

        using var verifier = new PactVerifier(provider, new PactVerifierConfig
        {
            Outputters = [new DelegateOutput(log)],
            LogLevel = PactLogLevel.Warn,
        });

        // Lança PactFailureException listando cada interação que não bateu
        verifier
            .WithHttpEndpoint(baseAddress)
            .WithFileSource(PactFile(provider))
            .WithProviderStateUrl(new Uri(baseAddress, StatesPath))
            .Verify();
    }

    /// <summary>O pact versionado no repositório: sobe as pastas até achar frontend/pacts.</summary>
    public static FileInfo PactFile(string provider)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var file = new FileInfo(Path.Combine(dir.FullName, "frontend", "pacts", $"{Consumer}-{provider}.json"));
            if (file.Exists)
            {
                return file;
            }
        }

        throw new FileNotFoundException(
            $"Pact de '{provider}' não encontrado em frontend/pacts. Gere com: cd frontend && npm run test:pact");
    }

    private sealed class DelegateOutput(Action<string> log) : IOutput
    {
        public void WriteLine(string line) => log(line);
    }

    /// <summary>Adiciona, ANTES do pipeline da API, o endpoint de estados e a injeção do token do usuário.</summary>
    private sealed class PactStartupFilter(ProviderStates states) : IStartupFilter
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

        /// <summary>Preenchido quando o servidor sobe (os handlers precisam do endereço e dos serviços).</summary>
        public ProviderStateContext? Context { get; set; }

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Map(StatesPath, branch => branch.Run(async http =>
            {
                var request = await JsonSerializer.DeserializeAsync<StateChange>(http.Request.Body, Json, http.RequestAborted)
                    ?? throw new InvalidOperationException("Pedido de estado vazio.");
                if (request.Action == "teardown")
                {
                    http.Response.StatusCode = StatusCodes.Status204NoContent;
                    return;
                }

                var values = await states.SetupAsync(request.State, Context!);
                await http.Response.WriteAsJsonAsync(values ?? new { }, Json, http.RequestAborted);
            }));

            // O pact não tem Authorization: quem é o usuário foi decidido pelo estado
            app.Use((http, nextMiddleware) =>
            {
                if (states.Token is { } token && !http.Request.Headers.ContainsKey("Authorization"))
                {
                    http.Request.Headers.Authorization = $"Bearer {token}";
                }

                return nextMiddleware(http);
            });

            next(app);
        };

        private sealed record StateChange(string State, string? Action);
    }
}
