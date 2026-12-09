using NetArchTest.Rules;

namespace NovaBank.ArchitectureTests;

/// <summary>
/// A Regra da Dependência da Clean Architecture: as setas apontam para DENTRO.
/// <code>
///   Api ──► Infrastructure ──► Application ──► Domain
///    └───────────────────────►─┘
/// </code>
/// O Domain não sabe que existe banco, HTTP ou fila; a Application conhece só portas (interfaces).
/// O compilador já impede referências entre PROJETOS que não existem; estes testes vão além: olham o uso de
/// TIPOS e de bibliotecas (um "using Microsoft.EntityFrameworkCore" no Domain compila se alguém adicionar o pacote).
/// </summary>
public sealed class CleanArchitectureTests
{
    /// <summary>Frameworks de infraestrutura: só a Infrastructure (e a Api, para montar tudo) pode usá-los.</summary>
    private static readonly string[] InfrastructureFrameworks =
    [
        "Microsoft.EntityFrameworkCore",
        "Npgsql",
        "Confluent.Kafka",
        "StackExchange.Redis",
        "MongoDB",
        "RabbitMQ",
        "Microsoft.AspNetCore",
    ];

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Domain_NaoDependeDeNenhumaOutraCamada(LayeredService service)
    {
        Types.InAssembly(service.Domain).Handwritten()
            .Should().NotHaveDependencyOnAny(
                Namespace(service, "Application"), Namespace(service, "Infrastructure"), Namespace(service, "Api"))
            .GetResult()
            .ShouldPass($"{service.Name}: o Domain é o centro e não conhece as outras camadas");
    }

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Domain_NaoUsaFrameworks(LayeredService service)
    {
        // Nem infraestrutura, nem MediatR/FluentValidation: regra de negócio em C# puro, testável sem nada em volta
        Types.InAssembly(service.Domain).Handwritten()
            .Should().NotHaveDependencyOnAny([.. InfrastructureFrameworks, "MediatR", "FluentValidation", "Microsoft.Extensions"])
            .GetResult()
            .ShouldPass($"{service.Name}: o Domain não depende de framework");
    }

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Application_NaoConheceInfrastructureNemApi(LayeredService service)
    {
        Types.InAssembly(service.Application).Handwritten()
            .Should().NotHaveDependencyOnAny(Namespace(service, "Infrastructure"), Namespace(service, "Api"))
            .GetResult()
            .ShouldPass($"{service.Name}: a Application define portas; quem as implementa é a Infrastructure");
    }

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Application_NaoUsaFrameworksDeInfraestrutura(LayeredService service)
    {
        Types.InAssembly(service.Application).Handwritten()
            .Should().NotHaveDependencyOnAny(InfrastructureFrameworks)
            .GetResult()
            .ShouldPass($"{service.Name}: casos de uso não sabem que existe EF Core, Kafka, Redis ou HTTP");
    }

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Infrastructure_NaoConheceApi(LayeredService service)
    {
        Types.InAssembly(service.Infrastructure).Handwritten()
            .Should().NotHaveDependencyOnAny(Namespace(service, "Api"))
            .GetResult()
            .ShouldPass($"{service.Name}: a Infrastructure não depende da camada de entrada (HTTP)");
    }

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Endpoints_FalamSoComAApplication(LayeredService service)
    {
        // A Api referencia a Infrastructure só para registrar a injeção de dependência (Program.cs).
        // Os endpoints em si não podem pular a Application e ir direto ao banco.
        Types.InAssembly(service.Api).Handwritten()
            .And().ResideInNamespace(Namespace(service, "Api.Endpoints"))
            .Should().NotHaveDependencyOnAny(Namespace(service, "Infrastructure"), "Microsoft.EntityFrameworkCore", "Npgsql")
            .GetResult()
            .ShouldPass($"{service.Name}: endpoint traduz HTTP → caso de uso, sem acessar o banco");
    }

    private static string Namespace(LayeredService service, string layer) => $"NovaBank.{service.Name}.{layer}";
}
