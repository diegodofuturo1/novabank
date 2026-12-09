using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Application.Accounts;
using NovaBank.Accounts.Application.Accounts.OpenAccount;
using NovaBank.Accounts.Domain.Accounts;
using NSubstitute;

namespace NovaBank.Accounts.UnitTests.Application;

/// <summary>
/// Testa o caso de uso isolado: as portas (repositório, UoW...) são substituídas por mocks do NSubstitute.
/// Isso só é possível porque a Application depende de interfaces, não do EF Core.
/// </summary>
public sealed class OpenAccountHandlerTests
{
    private readonly IAccountRepository _accounts = Substitute.For<IAccountRepository>();
    private readonly IAccountNumberGenerator _numbers = Substitute.For<IAccountNumberGenerator>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly OpenAccountHandler _handler;

    public OpenAccountHandlerTests()
    {
        _numbers.NextAsync(Arg.Any<CancellationToken>()).Returns(AccountNumber.FromSequence(7));
        _handler = new OpenAccountHandler(_accounts, _numbers, _unitOfWork, TestUser.Owner, new FixedTimeProvider(TestData.Now));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Handle_ComDadosValidos_CriaEPersisteConta()
    {
        var result = await _handler.Handle(new OpenAccountCommand("529.982.247-25", "Ana Souza"), Ct);

        result.IsSuccess.Should().BeTrue();
        result.Value.Number.Should().Be("00000007-8");
        result.Value.HolderCpf.Should().Be("***.982.247-**");
        result.Value.OpenedAt.Should().Be(TestData.Now);
        _accounts.Received(1).Add(Arg.Is<Account>(a => a.HolderName == "Ana Souza"));
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ComCpfJaCadastrado_RetornaConflitoSemPersistir()
    {
        _accounts.ExistsByCpfAsync(Arg.Any<Cpf>(), Arg.Any<CancellationToken>()).Returns(true);

        var result = await _handler.Handle(new OpenAccountCommand(TestData.ValidCpf, "Ana"), Ct);

        result.Error.Should().Be(AccountErrors.CpfAlreadyHasAccount);
        _accounts.DidNotReceive().Add(Arg.Any<Account>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ClienteAbrindoContaNoCpfDeOutro_RetornaForbidden()
    {
        var handler = new OpenAccountHandler(_accounts, _numbers, _unitOfWork, TestUser.Stranger, new FixedTimeProvider(TestData.Now));

        var result = await handler.Handle(new OpenAccountCommand(TestData.ValidCpf, "Ana"), Ct);

        result.Error.Should().Be(AccessErrors.OpenForAnotherCpf);
        _accounts.DidNotReceive().Add(Arg.Any<Account>());
    }

    [Fact]
    public async Task Handle_AdminAbrindoContaParaCliente_Permite()
    {
        var handler = new OpenAccountHandler(_accounts, _numbers, _unitOfWork, TestUser.Admin, new FixedTimeProvider(TestData.Now));

        var result = await handler.Handle(new OpenAccountCommand(TestData.ValidCpf, "Ana"), Ct);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Handle_ComCpfInvalido_RetornaErroSemGerarNumero()
    {
        var result = await _handler.Handle(new OpenAccountCommand("123.456.789-00", "Ana"), Ct);

        result.Error.Should().Be(CpfErrors.Invalid);
        await _numbers.DidNotReceive().NextAsync(Arg.Any<CancellationToken>());
    }
}
