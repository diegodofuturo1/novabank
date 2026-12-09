using System.Text;
using Microsoft.Extensions.Configuration;
using NovaBank.Notifications.Api.Dispatching;
using NovaBank.Notifications.Api.Domain;
using NovaBank.Notifications.Api.Rabbit;

namespace NovaBank.Notifications.Tests;

public sealed class NotificationsUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("0.5", "R$ 0,50")]
    [InlineData("1234.56", "R$ 1.234,56")]
    [InlineData("1000000", "R$ 1.000.000,00")]
    public void Brl_FormataSemDependerDaCulturaDoServidor(string amount, string expected) =>
        NotificationDispatcher.Brl(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)).Should().Be(expected);

    [Fact]
    public void MarkRead_EIdempotente_MantemAPrimeiraData()
    {
        var notification = Notification.Create(Guid.NewGuid(), "user", NotificationKinds.TransferCompleted, "t", "m", null, Now);

        notification.MarkRead(Now.AddMinutes(1));
        notification.MarkRead(Now.AddMinutes(5));

        notification.ReadAt.Should().Be(Now.AddMinutes(1));
    }

    [Fact]
    public void Create_TextoLongoDemais_ETruncado()
    {
        var notification = Notification.Create(Guid.NewGuid(), "user", "k", new string('t', 300), new string('m', 900), null, Now);

        notification.Title.Should().HaveLength(Notification.TitleMaxLength);
        notification.Message.Should().HaveLength(Notification.MessageMaxLength);
    }

    [Fact]
    public void UserContact_Update_SoIndicaMudancaQuandoMuda()
    {
        var contact = UserContact.Create("user", "ana@novabank.local", "Ana", Now);

        contact.Update("ana@novabank.local", "Ana", Now.AddDays(1)).Should().BeFalse();
        contact.Update("ana.souza@novabank.local", "Ana", Now.AddDays(1)).Should().BeTrue();
        contact.UpdatedAt.Should().Be(Now.AddDays(1));
    }

    public static TheoryData<object?, int> Attempts => new()
    {
        { null, 0 },
        { 2, 2 },
        { 3L, 3 },
        { Encoding.UTF8.GetBytes("4"), 4 },
        { "lixo", 0 },
    };

    [Theory]
    [MemberData(nameof(Attempts))]
    public void ReadAttempt_AceitaOsFormatosDoAmqp(object? header, int expected)
    {
        var headers = header is null ? null : new Dictionary<string, object?> { [RabbitPublisher.AttemptHeader] = header };

        RabbitConsumerService<object>.ReadAttempt(headers).Should().Be(expected);
    }

    [Fact]
    public void Topologia_UmaFilaDeEsperaPorAtraso()
    {
        RabbitTopology.RetryQueue(RabbitTopology.EmailQueue, 5000).Should().Be("notifications.email.retry.5000ms");
        RabbitTopology.DeadLetterQueue(RabbitTopology.PushQueue).Should().Be("notifications.push.dlq");
    }
}

public sealed class RabbitSettingsBindingTests
{
    private static RabbitSettings Bind(Dictionary<string, string?> values)
    {
        var settings = new RabbitSettings();
        new ConfigurationBuilder().AddInMemoryCollection(values).Build()
            .GetSection(RabbitSettings.SectionName).Bind(settings);
        return settings;
    }

    [Fact]
    public void EsperasConfiguradas_SubstituemOPadrao_NaoSomam()
    {
        // Bug real: com valor inicial no array, o binder ACRESCENTAVA a config ao padrão (3 + 2 = 5 esperas)
        var settings = Bind(new() { ["RabbitMq:RetryDelaysMs:0"] = "100", ["RabbitMq:RetryDelaysMs:1"] = "200" });

        settings.Delays.Should().Equal(100, 200);
    }

    [Fact]
    public void SemConfiguracao_UsaOPadrao() =>
        Bind([]).Delays.Should().Equal(RabbitSettings.DefaultDelaysMs);
}
