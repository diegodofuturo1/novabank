using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.Testing;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace NovaBank.Notifications.Tests;

/// <summary>
/// Notifications em memória com as QUATRO dependências reais: PostgreSQL, Kafka, RabbitMQ e Mailpit (SMTP falso
/// com API HTTP para conferir os e-mails). O caminho inteiro é exercitado: Kafka → dispatcher → RabbitMQ → workers.
/// </summary>
public sealed class NotificationsApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const ushort MailpitSmtpPort = 1025;
    private const ushort MailpitHttpPort = 8025;

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").WithDatabase("notifications").Build();

    private readonly KafkaContainer _kafka = new KafkaBuilder("apache/kafka:4.0.0").Build();

    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4.1-management-alpine").Build();

    private readonly IContainer _mailpit = new ContainerBuilder("axllent/mailpit:latest")
        .WithPortBinding(MailpitSmtpPort, true)
        .WithPortBinding(MailpitHttpPort, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(r => r.ForPort(MailpitHttpPort).ForPath("/livez")))
        .Build();

    public KafkaTestClient Kafka { get; private set; } = null!;

    public HttpClient Mailpit { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.StartAsync(), _kafka.StartAsync(), _rabbit.StartAsync(), _mailpit.StartAsync());
        Kafka = new KafkaTestClient(_kafka.GetBootstrapAddress());
        await Kafka.CreateTopicsAsync(KafkaTestClient.AllTopics);
        Mailpit = new HttpClient { BaseAddress = new Uri($"http://{_mailpit.Hostname}:{_mailpit.GetMappedPublicPort(MailpitHttpPort)}") };
    }

    public override async ValueTask DisposeAsync()
    {
        Mailpit?.Dispose();
        await base.DisposeAsync();
        await Task.WhenAll(
            _postgres.DisposeAsync().AsTask(), _kafka.DisposeAsync().AsTask(),
            _rabbit.DisposeAsync().AsTask(), _mailpit.DisposeAsync().AsTask());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:NotificationsDb", _postgres.GetConnectionString());
        builder.UseSetting("ConnectionStrings:RabbitMq", _rabbit.GetConnectionString());
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
        builder.UseSetting("Kafka:BootstrapServers", _kafka.GetBootstrapAddress());
        builder.UseSetting("Kafka:Consumer:MaxAttempts", "2");
        builder.UseSetting("Kafka:Consumer:RetryBaseDelayMs", "50");
        // Esperas curtas no teste (o array do appsettings é sobrescrito posição por posição)
        builder.UseSetting("RabbitMq:RetryDelaysMs:0", "100");
        builder.UseSetting("RabbitMq:RetryDelaysMs:1", "100");
        builder.UseSetting("RabbitMq:RetryDelaysMs:2", "100");
        builder.UseSetting("Smtp:Host", _mailpit.Hostname);
        builder.UseSetting("Smtp:Port", _mailpit.GetMappedPublicPort(MailpitSmtpPort).ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Smtp:UseStartTls", "false");
        builder.UseSetting("Auth:Authority", TestTokens.Issuer);
        builder.UseSetting("Auth:Audience", TestTokens.Audience);
        builder.ConfigureTestServices(services => services.UseTestTokens());
    }

    public HttpClient CreateClient(string? token)
    {
        var client = CreateClient();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return client;
    }

    /// <summary>Conexão SignalR por WebSocket, com o token em ?access_token= (exatamente como o navegador faz).</summary>
    public HubConnection CreateHubConnection(string? token)
    {
        CreateClient(); // garante que o servidor de teste subiu
        return new HubConnectionBuilder()
            .WithUrl(new Uri(Server.BaseAddress, "/hubs/notifications"), options =>
            {
                options.Transports = HttpTransportType.WebSockets;
                options.SkipNegotiation = true;
                // O cliente .NET mandaria o token em header; o navegador não consegue, então manda na URL.
                // Montamos a URL como o navegador para testar o caminho real (OnMessageReceived em /hubs).
                options.WebSocketFactory = (context, cancellationToken) =>
                {
                    var uri = token is null
                        ? context.Uri
                        : new UriBuilder(context.Uri) { Query = $"access_token={Uri.EscapeDataString(token)}" }.Uri;
                    return new ValueTask<System.Net.WebSockets.WebSocket>(Server.CreateWebSocketClient().ConnectAsync(uri, cancellationToken));
                };
            })
            .Build();
    }
}

[CollectionDefinition(Name)]
public sealed class NotificationsTestGroup : ICollectionFixture<NotificationsApiFactory>
{
    public const string Name = "notifications";
}

[Collection(NotificationsTestGroup.Name)]
public sealed class NotificationsApiTests(NotificationsApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Um usuário novo por teste (sub e e-mail únicos), para os testes não se enxergarem.</summary>
    private static (string UserId, string Email, string Token) NewUser(string? email = null)
    {
        var userId = Guid.NewGuid().ToString();
        var address = email ?? $"cliente-{userId[..8]}@novabank.local";
        return (userId, address, TestTokens.Create("cliente", "52998224725", [NovaBankRoles.Customer], subject: userId, email: address));
    }

    private async Task<Guid> PublishCompletedAsync(string userId, decimal amount, Guid? transferId = null)
    {
        var id = transferId ?? Guid.NewGuid();
        await factory.Kafka.PublishAsync(Topics.TransfersCompleted, Guid.NewGuid().ToString(), new EventEnvelope<TransferCompletedV1>(
            EventIds.Derive(id, TransferCompletedV1.EventType), TransferCompletedV1.EventType, 1, DateTimeOffset.UtcNow, "corr-notifications",
            new TransferCompletedV1(id, Guid.NewGuid(), Guid.NewGuid(), amount, "BRL", userId)));
        return id;
    }

    private Task PublishRejectedAsync(string userId, decimal amount, string reason) =>
        factory.Kafka.PublishAsync(Topics.TransfersRejected, Guid.NewGuid().ToString(), new EventEnvelope<TransferRejectedV1>(
            Guid.NewGuid(), TransferRejectedV1.EventType, 1, DateTimeOffset.UtcNow, "corr-notifications",
            new TransferRejectedV1(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), amount, "BRL", userId,
                RejectionStages.Accounts, "account.insufficient_funds", reason)));

    /// <summary>Consulta a central até ela ter <paramref name="count"/> notificações.</summary>
    private static async Task<JsonElement> WaitForNotificationsAsync(HttpClient client, int count)
    {
        for (var i = 0; i < 80; i++)
        {
            var body = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications", Ct);
            if (body.GetProperty("items").GetArrayLength() >= count)
            {
                return body;
            }

            await Task.Delay(250, Ct);
        }

        throw new TimeoutException($"A central não chegou a {count} notificação(ões).");
    }

    /// <summary>E-mails que o Mailpit recebeu para o endereço.</summary>
    private async Task<List<JsonElement>> EmailsToAsync(string address)
    {
        var body = await factory.Mailpit.GetFromJsonAsync<JsonElement>("/api/v1/messages?limit=500", Ct);
        return body.GetProperty("messages").EnumerateArray()
            .Where(m => m.GetProperty("To").EnumerateArray().Any(to => to.GetProperty("Address").GetString() == address))
            .ToList();
    }

    private async Task<List<JsonElement>> WaitForEmailsAsync(string address, int count)
    {
        for (var i = 0; i < 80; i++)
        {
            var emails = await EmailsToAsync(address);
            if (emails.Count >= count)
            {
                return emails;
            }

            await Task.Delay(250, Ct);
        }

        throw new TimeoutException($"Nenhum e-mail para {address}.");
    }

    [Fact]
    public async Task TransferenciaConcluida_ApareceNaCentralEChegaPorEmail()
    {
        var (userId, email, token) = NewUser();
        var client = factory.CreateClient(token);
        await client.GetAsync("/api/v1/notifications", Ct); // usou o app: o e-mail do token fica registrado

        await PublishCompletedAsync(userId, 1234.56m);

        var central = await WaitForNotificationsAsync(client, 1);
        var item = central.GetProperty("items")[0];
        item.GetProperty("title").GetString().Should().Be("Transferência concluída");
        item.GetProperty("message").GetString().Should().Be("Sua transferência de R$ 1.234,56 foi concluída.");
        item.GetProperty("isRead").GetBoolean().Should().BeFalse();
        central.GetProperty("unreadCount").GetInt32().Should().Be(1);

        var mail = (await WaitForEmailsAsync(email, 1)).Single();
        mail.GetProperty("Subject").GetString().Should().Be("NovaBank: Transferência concluída");
    }

    [Fact]
    public async Task EventoRepetido_UmaNotificacaoEUmEmail()
    {
        var (userId, email, token) = NewUser();
        var client = factory.CreateClient(token);
        await client.GetAsync("/api/v1/notifications", Ct);

        var transferId = await PublishCompletedAsync(userId, 10m);
        await PublishCompletedAsync(userId, 10m, transferId); // o Kafka entregou de novo

        await WaitForEmailsAsync(email, 1);
        await Task.Delay(1500, Ct); // tempo para uma eventual duplicata aparecer

        (await WaitForNotificationsAsync(client, 1)).GetProperty("items").GetArrayLength().Should().Be(1);
        (await EmailsToAsync(email)).Should().ContainSingle("o worker confere se o e-mail já saiu");
    }

    [Fact]
    public async Task Recusada_ChegaEmTempoRealPeloSignalR()
    {
        var (userId, _, token) = NewUser();
        await using var hub = factory.CreateHubConnection(token);
        var received = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        hub.On<JsonElement>("notification", n => received.TrySetResult(n));
        await hub.StartAsync(Ct);

        await PublishRejectedAsync(userId, 1300m, "Saldo insuficiente.");

        var push = await received.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        push.GetProperty("kind").GetString().Should().Be("transfer_rejected");
        push.GetProperty("message").GetString().Should().Be("Sua transferência de R$ 1.300,00 foi recusada: Saldo insuficiente.");
    }

    [Fact]
    public async Task Hub_SemToken_RecusaAConexao()
    {
        await using var hub = factory.CreateHubConnection(token: null);

        var act = () => hub.StartAsync(Ct);

        await act.Should().ThrowAsync<Exception>();
    }

    [Fact]
    public async Task EmailQueFalhaSempre_VaiParaADlq_AdminReprocessa()
    {
        var (userId, _, token) = NewUser(email: "invalido@@novabank"); // endereço mal formado: o envio falha em toda tentativa
        await factory.CreateClient(token).GetAsync("/api/v1/notifications", Ct);
        var admin = factory.CreateClient(TestTokens.Admin());

        await PublishCompletedAsync(userId, 5m);

        var parked = 0;
        for (var i = 0; i < 80 && parked == 0; i++)
        {
            var queues = await admin.GetFromJsonAsync<JsonElement>("/api/v1/notifications/admin/dead-letters", Ct);
            parked = queues.EnumerateArray().Single(q => q.GetProperty("queue").GetString() == "notifications.email")
                .GetProperty("messages").GetInt32();
            await Task.Delay(250, Ct);
        }

        parked.Should().BeGreaterThan(0, "depois de 1 + 3 tentativas a mensagem fica parada na DLQ");
        var customer = await factory.CreateClient(token).GetAsync("/api/v1/notifications/admin/dead-letters", Ct);
        customer.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var replay = await admin.PostAsync("/api/v1/notifications/admin/dead-letters/notifications.email/replay", null, Ct);
        var unknownQueue = await admin.PostAsync("/api/v1/notifications/admin/dead-letters/fila-que-nao-existe/replay", null, Ct);

        replay.StatusCode.Should().Be(HttpStatusCode.OK);
        (await replay.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("replayed").GetInt32().Should().BeGreaterThan(0);
        unknownQueue.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task MarcarComoLida_SoAsMinhas()
    {
        var (userId, _, token) = NewUser();
        var client = factory.CreateClient(token);
        await PublishCompletedAsync(userId, 1m);
        await PublishCompletedAsync(userId, 2m);
        var items = (await WaitForNotificationsAsync(client, 2)).GetProperty("items");
        var first = items[0].GetProperty("id").GetGuid();

        var other = await factory.CreateClient(NewUser().Token).PostAsync($"/api/v1/notifications/{first}/read", null, Ct);
        var mine = await client.PostAsync($"/api/v1/notifications/{first}/read", null, Ct);
        var afterOne = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications", Ct);
        await client.PostAsync("/api/v1/notifications/read-all", null, Ct);
        var afterAll = await client.GetFromJsonAsync<JsonElement>("/api/v1/notifications", Ct);

        other.StatusCode.Should().Be(HttpStatusCode.NotFound, "a notificação de outra pessoa \"não existe\"");
        mine.StatusCode.Should().Be(HttpStatusCode.NoContent);
        afterOne.GetProperty("unreadCount").GetInt32().Should().Be(1);
        afterAll.GetProperty("unreadCount").GetInt32().Should().Be(0);
    }
}
