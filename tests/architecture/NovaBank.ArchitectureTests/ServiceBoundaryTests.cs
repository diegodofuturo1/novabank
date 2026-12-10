using System.Reflection;

namespace NovaBank.ArchitectureTests;

/// <summary>
/// Fronteiras entre microsserviços. Cada serviço é implantado e evolui sozinho; eles conversam por HTTP ou por
/// eventos, cujo formato está em <c>NovaBank.Contracts</c>. Se a Transfers referenciasse o assembly da Accounts,
/// uma mudança interna na Accounts quebraria a Transfers: seria um "monólito distribuído".
/// </summary>
public sealed class ServiceBoundaryTests
{
    public static TheoryData<string> Services => new(Architecture.ServiceAssemblies.Select(Architecture.ServiceOf).Distinct().ToArray());

    [Theory]
    [MemberData(nameof(Services))]
    public void Servico_NaoReferenciaOutroServico(string service)
    {
        var otherServices = Architecture.ServiceAssemblies
            .Select(Architecture.ServiceOf).Where(s => s != service).Distinct().ToHashSet();

        var violations = Architecture.ServiceAssemblies
            .Where(a => Architecture.ServiceOf(a) == service)
            .SelectMany(a => NovaBankReferences(a).Select(r => (From: a.GetName().Name, To: r)))
            .Where(x => otherServices.Contains(x.To.Split('.')[1]))
            .Select(x => $"{x.From} → {x.To}")
            .ToList();

        violations.Should().BeEmpty($"{service} só pode falar com outros serviços por HTTP ou eventos (NovaBank.Contracts)");
    }

    [Fact]
    public void BuildingBlocks_NaoDependemDeServicos()
    {
        var services = Architecture.ServiceAssemblies.Select(Architecture.ServiceOf).ToHashSet();
        var blocks = new[] { Architecture.Contracts, Architecture.SharedKernel, Architecture.Messaging, Architecture.ServiceDefaults };

        var violations = blocks
            .SelectMany(b => NovaBankReferences(b).Select(r => (From: b.GetName().Name, To: r)))
            .Where(x => services.Contains(x.To.Split('.')[1]))
            .Select(x => $"{x.From} → {x.To}");

        violations.Should().BeEmpty("código compartilhado não pode conhecer um serviço específico");
    }

    [Fact]
    public void Contracts_SoDependeDaBibliotecaPadrao()
    {
        // O contrato é a "língua comum": qualquer serviço (ou outra linguagem, via JSON Schema) precisa poder usá-lo
        // sem arrastar EF Core, Kafka ou outro NovaBank.*.
        var references = Architecture.Contracts.GetReferencedAssemblies().Select(r => r.Name!).ToList();

        references.Should().OnlyContain(r => r == "netstandard" || r.StartsWith("System", StringComparison.Ordinal),
            "NovaBank.Contracts não depende de pacotes nem de outros projetos");
    }

    [Fact]
    public void SharedKernel_NaoDependeDeNada()
    {
        NovaBankReferences(Architecture.SharedKernel).Should().BeEmpty();
        // "netstandard" também é a biblioteca padrão (fachada da BCL). Aparece quando a cobertura está ligada:
        // o coverlet reescreve o assembly para instrumentá-lo e injeta essa referência (foi o que quebrou no CI).
        Architecture.SharedKernel.GetReferencedAssemblies().Select(r => r.Name!)
            .Should().OnlyContain(r => r == "netstandard" || r.StartsWith("System", StringComparison.Ordinal),
                "o kernel compartilhado é C# puro");
    }

    private static IEnumerable<string> NovaBankReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(r => r.Name!).Where(n => n.StartsWith("NovaBank.", StringComparison.Ordinal));
}
