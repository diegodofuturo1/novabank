using NetArchTest.Rules;

namespace NovaBank.ArchitectureTests;

/// <summary>
/// "Teste do teste": uma regra de arquitetura que nunca falha pode estar olhando para o lugar errado (namespace
/// digitado errado, assembly vazio). Aqui aplicamos as MESMAS regras onde elas TÊM que falhar.
/// </summary>
public sealed class RulesSanityTests
{
    [Fact]
    public void RegraDeFramework_DetectaEfCoreNaInfrastructure()
    {
        var result = Types.InAssembly(Architecture.Accounts.Infrastructure).Handwritten()
            .Should().NotHaveDependencyOnAny("Microsoft.EntityFrameworkCore")
            .GetResult();

        result.IsSuccessful.Should().BeFalse();
        result.FailingTypes.Select(t => t.Name).Should().Contain("AccountsDbContext");
    }

    [Fact]
    public void RegraDeCamada_DetectaApiUsandoApplication()
    {
        Types.InAssembly(Architecture.Transfers.Api).Handwritten()
            .Should().NotHaveDependencyOnAny("NovaBank.Transfers.Application")
            .GetResult()
            .IsSuccessful.Should().BeFalse("os endpoints da Transfers usam os casos de uso");
    }

    [Fact]
    public void RegraDeRedis_DetectaOAdapter()
    {
        Types.InAssembly(Architecture.Fraud).Handwritten()
            .And().ResideInNamespace("NovaBank.Fraud.Worker.Rules")
            .Should().NotHaveDependencyOnAny("StackExchange.Redis")
            .GetResult()
            .IsSuccessful.Should().BeFalse("o RedisFraudCounters mora no mesmo namespace e usa o Redis");
    }
}
