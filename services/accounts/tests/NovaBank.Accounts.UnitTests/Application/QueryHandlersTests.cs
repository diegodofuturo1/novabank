using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Application.Accounts;
using NovaBank.Accounts.Application.Accounts.GetAccount;
using NovaBank.Accounts.Application.Accounts.ListAccounts;
using NovaBank.Accounts.Domain.Accounts;
using NSubstitute;

namespace NovaBank.Accounts.UnitTests.Application;

/// <summary>Consultas: o que cada perfil enxerga.</summary>
public sealed class QueryHandlersTests
{
    private readonly IAccountQueries _queries = Substitute.For<IAccountQueries>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetAccount_Cliente_FiltraPeloProprioCpf()
    {
        var id = Guid.NewGuid();

        await new GetAccountHandler(_queries, TestUser.Owner).Handle(new GetAccountQuery(id), Ct);

        await _queries.Received(1).GetByIdAsync(id, TestData.ValidCpf, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAccount_Admin_NaoFiltraPorTitular()
    {
        var id = Guid.NewGuid();

        await new GetAccountHandler(_queries, TestUser.Admin).Handle(new GetAccountQuery(id), Ct);

        await _queries.Received(1).GetByIdAsync(id, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAccount_UsuarioSemCpf_RetornaNotFoundSemConsultar()
    {
        var id = Guid.NewGuid();

        var result = await new GetAccountHandler(_queries, new TestUser(Cpf: null)).Handle(new GetAccountQuery(id), Ct);

        result.Error.Should().Be(AccountErrors.NotFound(id));
        await _queries.DidNotReceiveWithAnyArgs().GetByIdAsync(default, default, Ct);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("529.982.247-25")]
    public async Task ListAccounts_Cliente_SempreFiltraPeloCpfDoToken(string? cpfNaUrl)
    {
        await new ListAccountsHandler(_queries, TestUser.Owner).Handle(new ListAccountsQuery(cpfNaUrl), Ct);

        await _queries.Received(1).ListAsync(TestData.ValidCpf, 1, 20, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAccounts_ClientePedindoCpfDeOutro_RetornaForbidden()
    {
        var result = await new ListAccountsHandler(_queries, TestUser.Owner)
            .Handle(new ListAccountsQuery(TestData.OtherCpf), Ct);

        result.Error.Should().Be(AccessErrors.ListAnotherCpf);
        await _queries.DidNotReceiveWithAnyArgs().ListAsync(default, default, default, Ct);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("111.444.777-35", "11144477735")]
    public async Task ListAccounts_Admin_UsaOFiltroInformado(string? cpfNaUrl, string? filtroEsperado)
    {
        await new ListAccountsHandler(_queries, TestUser.Admin).Handle(new ListAccountsQuery(cpfNaUrl), Ct);

        await _queries.Received(1).ListAsync(filtroEsperado, 1, 20, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAccounts_ClienteSemCpf_RetornaPaginaVazia()
    {
        var result = await new ListAccountsHandler(_queries, new TestUser(Cpf: null)).Handle(new ListAccountsQuery(null), Ct);

        result.Value.TotalCount.Should().Be(0);
        await _queries.DidNotReceiveWithAnyArgs().ListAsync(default, default, default, Ct);
    }
}
