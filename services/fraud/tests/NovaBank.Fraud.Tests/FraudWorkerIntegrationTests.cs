using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NJsonSchema;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Fraud.Worker;
using NovaBank.Testing;
using Testcontainers.Kafka;
using Testcontainers.Redis;

namespace NovaBank.Fraud.Tests;

/// <summary>O worker de verdade (mesmo registro do Program) com Redis e Kafka reais.</summary>
public sealed class FraudWorkerFixture : IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder("redis:7.4-alpine").Build();
    private readonly KafkaContainer _kafka = new KafkaBuilder("apache/kafka:4.0.0").Build();
    private IHost? _host;

    public KafkaTestClient Kafka { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_redis.StartAsync(), _kafka.StartAsync());
        Kafka = new KafkaTestClient(_kafka.GetBootstrapAddress());
        await Kafka.CreateTopicsAsync(KafkaTestClient.AllTopics);

        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Redis"] = _redis.GetConnectionString(),
            ["Kafka:BootstrapServers"] = _kafka.GetBootstrapAddress(),
            ["Kafka:Consumer:MaxAttempts"] = "2",
            ["Kafka:Consumer:RetryBaseDelayMs"] = "50",
            ["Fraud:MaxAmountPerTransfer"] = "5000",
            ["Fraud:MaxTransfersPerWindow"] = "100",
            ["Fraud:DailyLimit"] = "1000000",
        });
        builder.Services.AddFraudWorker(builder.Configuration);
        _host = builder.Build();
        await _host.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }

        await Task.WhenAll(_redis.DisposeAsync().AsTask(), _kafka.DisposeAsync().AsTask());
    }
}

public sealed class FraudWorkerIntegrationTests(FraudWorkerFixture fixture) : IClassFixture<FraudWorkerFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static EventEnvelope<TransferRequestedV1> Requested(decimal amount, string correlationId = "corr-fraud-0001")
    {
        var data = new TransferRequestedV1(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), amount, "BRL", "user-ana", "52998224725");
        return new EventEnvelope<TransferRequestedV1>(Guid.NewGuid(), TransferRequestedV1.EventType, 1, DateTimeOffset.UtcNow, correlationId, data);
    }

    private Task PublishAsync(EventEnvelope<TransferRequestedV1> envelope) =>
        fixture.Kafka.PublishAsync(Topics.TransfersRequested, envelope.Data.SourceAccountId.ToString(), envelope);

    private static Func<Confluent.Kafka.ConsumeResult<string, string>, bool> Of(Guid transferId) =>
        m => m.Message.Value.Contains(transferId.ToString(), StringComparison.Ordinal);

    [Fact]
    public async Task ValorNormal_PublicaApprovedComDadosChaveECorrelation()
    {
        var requested = Requested(150.75m);

        await PublishAsync(requested);
        var message = fixture.Kafka.ConsumeUntil(Topics.TransfersApproved, Of(requested.Data.TransferId));

        var approved = EventSerializer.Deserialize<TransferApprovedV1>(message.Message.Value)!;
        approved.Id.Should().Be(EventIds.Derive(requested.Data.TransferId, TransferApprovedV1.EventType));
        approved.CorrelationId.Should().Be("corr-fraud-0001");
        approved.Data.Amount.Should().Be(150.75m);
        approved.Data.RequesterCpf.Should().Be("52998224725");
        message.Message.Key.Should().Be(requested.Data.SourceAccountId.ToString());
        KafkaTestClient.Header(message, "correlation-id").Should().Be("corr-fraud-0001");

        var schema = await JsonSchema.FromFileAsync(ContractSchemas.PathOf(TransferApprovedV1.EventType), Ct);
        schema.Validate(message.Message.Value).Should().BeEmpty();
    }

    [Fact]
    public async Task ValorAcimaDoLimite_PublicaRejectedComMotivo()
    {
        var requested = Requested(5_000.01m);

        await PublishAsync(requested);
        var message = fixture.Kafka.ConsumeUntil(Topics.TransfersRejected, Of(requested.Data.TransferId));

        var rejected = EventSerializer.Deserialize<TransferRejectedV1>(message.Message.Value)!;
        rejected.Data.Stage.Should().Be(RejectionStages.Fraud);
        rejected.Data.ReasonCode.Should().Be("fraud.amount_above_limit");

        var schema = await JsonSchema.FromFileAsync(ContractSchemas.PathOf(TransferRejectedV1.EventType), Ct);
        schema.Validate(message.Message.Value).Should().BeEmpty();
    }

    [Fact]
    public async Task MensagemRepetida_RepeteADecisaoComOMesmoId()
    {
        var requested = Requested(10m);

        // A mesma mensagem duas vezes (o que o at-least-once pode causar)
        await PublishAsync(requested);
        await PublishAsync(requested);
        var copies = fixture.Kafka.ConsumeFor(Topics.TransfersApproved, Of(requested.Data.TransferId), TimeSpan.FromSeconds(8));

        copies.Should().HaveCount(2);
        copies.Select(c => KafkaTestClient.Header(c, "message-id")).Distinct().Should().ContainSingle(
            "o id determinístico permite que o Inbox da Accounts descarte a cópia");
    }

    [Fact]
    public async Task MensagemCorrompida_VaiParaODeadLetterEOConsumoContinua()
    {
        var key = Guid.NewGuid().ToString();
        await fixture.Kafka.PublishRawAsync(Topics.TransfersRequested, key, "{ isto não é json");
        var next = Requested(20m);
        await PublishAsync(next);

        var dead = fixture.Kafka.ConsumeUntil(Topics.DeadLetter, m => m.Message.Key == key);
        KafkaTestClient.Header(dead, "dlt-original-topic").Should().Be(Topics.TransfersRequested);
        KafkaTestClient.Header(dead, "dlt-consumer-group").Should().Be(FraudWorkerExtensions.ConsumerGroup);

        // A mensagem ruim não travou a fila: a seguinte foi processada
        fixture.Kafka.ConsumeUntil(Topics.TransfersApproved, Of(next.Data.TransferId));
    }
}
