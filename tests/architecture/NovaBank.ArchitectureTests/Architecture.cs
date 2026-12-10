using System.Reflection;
using System.Runtime.CompilerServices;
using NetArchTest.Rules;

namespace NovaBank.ArchitectureTests;

/// <summary>As camadas de um serviço com Clean Architecture (um projeto por camada).</summary>
public sealed record LayeredService(string Name, Assembly Domain, Assembly Application, Assembly Infrastructure, Assembly Api)
{
    public override string ToString() => Name; // nome do caso no relatório do xUnit
}

/// <summary>
/// Catálogo dos assemblies. Cada um é localizado por um tipo "âncora": se o tipo mudar de lugar, o teste não compila,
/// em vez de passar olhando para o assembly errado.
/// </summary>
public static class Architecture
{
    public static readonly LayeredService Accounts = new(
        "Accounts",
        typeof(Accounts.Domain.Accounts.Account).Assembly,
        typeof(Accounts.Application.DependencyInjection).Assembly,
        typeof(Accounts.Infrastructure.DependencyInjection).Assembly,
        typeof(Accounts.Api.Endpoints.AccountsEndpoints).Assembly);

    public static readonly LayeredService Transfers = new(
        "Transfers",
        typeof(Transfers.Domain.Transfers.Transfer).Assembly,
        typeof(Transfers.Application.DependencyInjection).Assembly,
        typeof(Transfers.Infrastructure.DependencyInjection).Assembly,
        typeof(Transfers.Api.Endpoints.TransfersEndpoints).Assembly);

    public static readonly Assembly Statement = typeof(Statement.Api.Endpoints.StatementEndpoints).Assembly;
    public static readonly Assembly Notifications = typeof(Notifications.Api.Endpoints.NotificationsEndpoints).Assembly;
    public static readonly Assembly Fraud = typeof(Fraud.Worker.Rules.FraudEngine).Assembly;
    public static readonly Assembly Gateway = typeof(Gateway.GatewayPolicies).Assembly;

    public static readonly Assembly Contracts = typeof(Contracts.EventSerializer).Assembly;
    public static readonly Assembly SharedKernel = typeof(SharedKernel.Results.Result).Assembly;
    public static readonly Assembly Messaging = typeof(Messaging.CorrelationContext).Assembly;
    public static readonly Assembly ServiceDefaults = typeof(ServiceDefaults.Auth.NovaBankClaims).Assembly;

    public static TheoryData<LayeredService> LayeredServices => new(Accounts, Transfers);

    /// <summary>Todo assembly de serviço (o que é implantado sozinho).</summary>
    public static IReadOnlyList<Assembly> ServiceAssemblies =>
    [
        Accounts.Domain, Accounts.Application, Accounts.Infrastructure, Accounts.Api,
        Transfers.Domain, Transfers.Application, Transfers.Infrastructure, Transfers.Api,
        Statement, Notifications, Fraud, Gateway,
    ];

    /// <summary>"NovaBank.Accounts.Api" → "Accounts".</summary>
    public static string ServiceOf(Assembly assembly) => assembly.GetName().Name!.Split('.')[1];

    /// <summary>
    /// Tipos escritos por nós. O compilador gera tipos escondidos (máquinas de estado de async, closures de lambda,
    /// <c>&lt;&gt;c</c>) que não seguem convenção nenhuma; e as migrations do EF são geradas por ferramenta.
    /// </summary>
    public static PredicateList Handwritten(this Types types) =>
        types.That()
            .DoNotHaveCustomAttribute<CompilerGeneratedAttribute>()
            .And().DoNotResideInNamespaceEndingWith(".Migrations");

    /// <summary>Falha com a lista de tipos que quebraram a regra (e o porquê, quando o NetArchTest sabe).</summary>
    public static void ShouldPass(this NetArchTest.Rules.TestResult result, string rule)
    {
        result.SelectedTypesForTesting.Should().NotBeEmpty($"a regra \"{rule}\" precisa olhar para algum tipo (senão passa sem testar nada)");
        var failures = (result.FailingTypes ?? []).Select(t => string.IsNullOrEmpty(t.Explanation) ? t.FullName : $"{t.FullName}: {t.Explanation}");
        result.IsSuccessful.Should().BeTrue($"{rule}. Violações:\n  {string.Join("\n  ", failures)}");
    }
}
