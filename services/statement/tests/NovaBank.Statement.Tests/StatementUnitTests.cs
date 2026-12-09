using System.Security.Claims;
using NovaBank.Contracts.Events;
using NovaBank.ServiceDefaults.Auth;
using NovaBank.Statement.Api.Projection;
using NovaBank.Statement.Api.Queries;

namespace NovaBank.Statement.Tests;

public sealed class StatementCursorTests
{
    [Fact]
    public void Encode_Decode_VoltaAoMesmoPonto()
    {
        var cursor = new StatementCursor(new DateTime(2026, 12, 9, 15, 30, 0, 123, DateTimeKind.Utc), Guid.NewGuid());

        StatementCursor.TryDecode(cursor.Encode()).Should().Be(cursor);
    }

    [Theory]
    [InlineData("nao-e-base64!!")]
    [InlineData("MTIz")] // "123": sem o separador
    [InlineData("LTE6YWJj")] // "-1:abc"
    public void TryDecode_CursorAdulterado_DevolveNull(string value) =>
        StatementCursor.TryDecode(value).Should().BeNull();
}

public sealed class StatementQueryValidatorTests
{
    private static readonly Guid AccountId = Guid.NewGuid();

    private static StatementQuery Query(
        DateTimeOffset? from = null, DateTimeOffset? to = null, string? direction = null,
        string? kind = null, string? cursor = null, int? pageSize = null) =>
        new(from, to, direction, kind, cursor, pageSize);

    [Fact]
    public void SemParametros_UsaPadroes()
    {
        var (filter, pageSize, errors) = StatementQueryValidator.Validate(AccountId, Query());

        errors.Should().BeEmpty();
        pageSize.Should().Be(StatementQueryValidator.DefaultPageSize);
        filter.Should().Be(new EntryFilter(AccountId, null, null, null, null, null));
    }

    [Fact]
    public void Periodo_ConverteParaUtc()
    {
        var from = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.FromHours(-3));

        var (filter, _, _) = StatementQueryValidator.Validate(AccountId, Query(from: from));

        filter!.From.Should().Be(new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void ParametrosInvalidos_ApontaCadaCampo()
    {
        var now = DateTimeOffset.UtcNow;

        var (filter, _, errors) = StatementQueryValidator.Validate(
            AccountId,
            Query(from: now, to: now.AddDays(-1), direction: "sideways", kind: "pix", cursor: "lixo", pageSize: 101));

        filter.Should().BeNull();
        errors.Keys.Should().BeEquivalentTo("to", "direction", "kind", "cursor", "pageSize");
    }
}

public sealed class EntryViewTests
{
    private static AccountEntryPostedV1 Entry(string kind, string? counterpart = null) =>
        new(Guid.NewGuid(), kind, 10m, 90m, "BRL", null, null, counterpart, DateTimeOffset.UtcNow);

    [Theory]
    [InlineData(EntryKinds.Deposit, "credit", "Depósito")]
    [InlineData(EntryKinds.Withdrawal, "debit", "Saque")]
    [InlineData(EntryKinds.TransferOut, "debit", "Transferência enviada para a conta 000002-7")]
    [InlineData(EntryKinds.TransferIn, "credit", "Transferência recebida da conta 000002-7")]
    [InlineData(EntryKinds.OpeningBalance, "credit", "Saldo inicial")]
    public void From_CalculaDirecaoEDescricaoNaProjecao(string kind, string direction, string description)
    {
        var view = EntryView.From(Guid.NewGuid(), Entry(kind, "000002-7"));

        view.Direction.Should().Be(direction);
        view.Description.Should().Be(description);
    }

    [Fact]
    public void From_TipoDesconhecido_Lanca()
    {
        var act = () => EntryView.From(Guid.NewGuid(), Entry("pix_agendado"));

        act.Should().Throw<NotSupportedException>();
    }
}

public sealed class CanReadTests
{
    private static readonly AccountView Account = new() { Id = Guid.NewGuid(), HolderCpf = "52998224725" };

    private static ClaimsPrincipal User(string? cpf, params string[] roles)
    {
        var claims = roles.Select(r => new Claim(NovaBankClaims.Roles, r)).ToList();
        if (cpf is not null)
        {
            claims.Add(new Claim(NovaBankClaims.Cpf, cpf));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test", NovaBankClaims.Username, NovaBankClaims.Roles));
    }

    [Fact]
    public void Titular_Pode() => GetStatementHandler.CanRead(User("52998224725", NovaBankRoles.Customer), Account).Should().BeTrue();

    [Fact]
    public void OutroCliente_NaoPode() => GetStatementHandler.CanRead(User("11144477735", NovaBankRoles.Customer), Account).Should().BeFalse();

    [Fact]
    public void SemCpf_NaoPode() => GetStatementHandler.CanRead(User(null, NovaBankRoles.Customer), Account).Should().BeFalse();

    [Fact]
    public void Admin_Pode() => GetStatementHandler.CanRead(User("39053344705", NovaBankRoles.Admin), Account).Should().BeTrue();
}
