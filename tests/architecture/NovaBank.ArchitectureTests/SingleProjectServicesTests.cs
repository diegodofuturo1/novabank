using NetArchTest.Rules;

namespace NovaBank.ArchitectureTests;

/// <summary>
/// Statement, Notifications e Fraud são serviços pequenos, num projeto só (ver ADRs 0008 a 0010). Sem projetos
/// separados, o compilador não protege as fronteiras internas, então quem protege são estes testes,
/// por namespace.
/// </summary>
public sealed class SingleProjectServicesTests
{
    [Fact]
    public void Fraud_RegrasNaoConhecemRedis()
    {
        // Strategy: cada regra recebe a porta IFraudCounters. O Redis fica num adapter; nos testes, um dublê.
        Types.InAssembly(Architecture.Fraud).Handwritten()
            .And().ImplementInterface<Fraud.Worker.Rules.IFraudRule>()
            .Should().NotHaveDependencyOnAny("StackExchange.Redis", "Confluent.Kafka")
            .GetResult()
            .ShouldPass("regras de antifraude dependem só da porta de contadores");
    }

    [Fact]
    public void Notifications_DomainNaoDependeDeInfraestrutura()
    {
        Types.InAssembly(Architecture.Notifications).Handwritten()
            .And().ResideInNamespace("NovaBank.Notifications.Api.Domain")
            .Should().NotHaveDependencyOnAny(
                "Microsoft.EntityFrameworkCore", "RabbitMQ", "MailKit", "Microsoft.AspNetCore",
                "NovaBank.Notifications.Api.Persistence", "NovaBank.Notifications.Api.Rabbit",
                "NovaBank.Notifications.Api.Delivery", "NovaBank.Notifications.Api.Endpoints")
            .GetResult()
            .ShouldPass("o modelo de notificação não sabe como é gravado nem entregue");
    }

    [Fact]
    public void Statement_SoAProjectionFalaComMongo()
    {
        // O MongoDB é detalhe do read model: consultas e endpoints usam o StatementStore, não o driver
        Types.InAssembly(Architecture.Statement).Handwritten()
            .And().ResideInNamespace("NovaBank.Statement.Api.Queries")
            .Or().ResideInNamespace("NovaBank.Statement.Api.Endpoints")
            .Should().NotHaveDependencyOnAny("MongoDB")
            .GetResult()
            .ShouldPass("só a Projection conhece o driver do MongoDB");
    }

    [Fact]
    public void Statement_ConsultasNaoDependemDeEndpoints()
    {
        Types.InAssembly(Architecture.Statement).Handwritten()
            .And().ResideInNamespace("NovaBank.Statement.Api.Queries")
            .Should().NotHaveDependencyOnAny("NovaBank.Statement.Api.Endpoints")
            .GetResult()
            .ShouldPass("a consulta não conhece HTTP");
    }
}
