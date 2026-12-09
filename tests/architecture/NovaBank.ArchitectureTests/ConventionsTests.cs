using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using NetArchTest.Rules;

namespace NovaBank.ArchitectureTests;

/// <summary>Convenções de código que viram regra: o que hoje é verdade continua verdade.</summary>
public sealed class ConventionsTests
{
    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Domain_SemSetterPublico(LayeredService service)
    {
        // Encapsulamento do agregado: o estado só muda pelos métodos de negócio (Deposit, Debit...), que
        // validam as regras. Um "public set" deixaria qualquer um mudar o saldo sem passar por elas.
        Types.InAssembly(service.Domain).Handwritten()
            .And().AreClasses()
            .Should().BeImmutableExternally()
            .GetResult()
            .ShouldPass($"{service.Name}: tipos do Domain não têm setter público");
    }

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void DomainEApplication_ClassesSelada(LayeredService service)
    {
        // sealed por padrão: herança é decisão de projeto, não acidente (e o JIT otimiza chamadas em classes seladas)
        foreach (var assembly in new[] { service.Domain, service.Application })
        {
            Types.InAssembly(assembly).Handwritten()
                .And().AreClasses().And().AreNotAbstract().And().AreNotStatic()
                .Should().BeSealed()
                .GetResult()
                .ShouldPass($"{service.Name}: classes concretas de {assembly.GetName().Name} são sealed");
        }
    }

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Handlers_FicamNaApplication(LayeredService service)
    {
        // Caso de uso é Application. Um "Handler" no Domain ou na Api é lógica no lugar errado.
        // Exceção: IExceptionHandler é a convenção do próprio ASP.NET para tratar erros (GlobalExceptionHandler).
        foreach (var assembly in new[] { service.Domain, service.Infrastructure, service.Api })
        {
            Types.InAssembly(assembly).Handwritten()
                .And().DoNotImplementInterface<IExceptionHandler>()
                .Should().NotHaveNameEndingWith("Handler")
                .GetResult()
                .ShouldPass($"{assembly.GetName().Name} não tem handlers de caso de uso");
        }
    }

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Validadores_TerminamEmValidatorENaApplication(LayeredService service)
    {
        Types.InAssembly(service.Application).Handwritten()
            .And().Inherit(typeof(AbstractValidator<>))
            .Should().HaveNameEndingWith("Validator")
            .GetResult()
            .ShouldPass($"{service.Name}: validadores seguem o nome do comando + Validator");
    }

    [Theory]
    [MemberData(nameof(Architecture.LayeredServices), MemberType = typeof(Architecture))]
    public void Adapters_DaInfrastructureSaoInternos(LayeredService service)
    {
        // Implementações das portas (repositórios, publishers, stores) são detalhe: ficam internal e chegam a quem
        // precisa só pela injeção de dependência. Ninguém de fora consegue dar "new AccountRepository(...)".
        var ports = service.Application.GetTypes().Where(t => t.IsInterface && t.IsPublic).ToArray();
        ports.Should().NotBeEmpty();

        // Exceção documentada: o DbContext implementa IUnitOfWork, mas é público porque a ferramenta de migrations
        // (dotnet ef) e o health check da Api (AddDbContextCheck) precisam enxergá-lo.
        var publicAdapters = service.Infrastructure.GetTypes()
            .Where(t => t is { IsClass: true, IsPublic: true } && !typeof(DbContext).IsAssignableFrom(t) && t.GetInterfaces().Any(i => ports.Contains(i.IsGenericType ? i.GetGenericTypeDefinition() : i)))
            .Select(t => t.FullName)
            .ToList();

        publicAdapters.Should().BeEmpty($"{service.Name}: adapters devem ser internal");
    }
}
