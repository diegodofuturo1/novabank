using FluentValidation;
using NovaBank.Transfers.Application.Abstractions;
using NovaBank.Transfers.Application.Transfers;
using NovaBank.Transfers.Domain.Transfers;
using NSubstitute;

namespace NovaBank.Transfers.UnitTests.Application;

public sealed class TransferHandlersTests
{
    private readonly ITransferRepository _transfers = Substitute.For<ITransferRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RequestTransferHandler Request(ICurrentUser? user = null) =>
        new(_transfers, _unitOfWork, user ?? TestUser.Ana, new RequestTransferValidator(), new FixedTimeProvider(TestData.Now));

    private static RequestTransferCommand Command(decimal amount = 150.75m, string key = "chave-0001") =>
        new(TestData.Source, TestData.Destination, amount, key);

    [Fact]
    public async Task Request_PedidoNovo_RegistraEPersisteUmaVez()
    {
        var result = await Request().HandleAsync(Command(), Ct);

        result.Value.Status.Should().Be(TransferStatus.Requested);
        result.Value.Amount.Should().Be(150.75m);
        _transfers.Received(1).Add(Arg.Is<Transfer>(t => t.RequestedBy == "user-ana" && t.IdempotencyKey == "chave-0001"));
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Request_ChaveJaUsadaComMesmosDados_DevolveAExistenteSemCriarOutra()
    {
        var existing = TestData.NewTransfer();
        _transfers.FindByIdempotencyKeyAsync("user-ana", "chave-0001", Arg.Any<CancellationToken>()).Returns(existing);

        var result = await Request().HandleAsync(Command(), Ct);

        result.Value.Id.Should().Be(existing.Id);
        _transfers.DidNotReceiveWithAnyArgs().Add(null!);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Request_ChaveJaUsadaComOutrosDados_RetornaKeyReused()
    {
        _transfers.FindByIdempotencyKeyAsync("user-ana", "chave-0001", Arg.Any<CancellationToken>()).Returns(TestData.NewTransfer());

        var result = await Request().HandleAsync(Command(amount: 999m), Ct);

        result.Error.Should().Be(TransferErrors.IdempotencyKeyReused);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Request_UsuarioSemCpf_RetornaForbidden()
    {
        var result = await Request(new TestUser("user-x", Cpf: null)).HandleAsync(Command(), Ct);

        result.Error.Should().Be(TransferErrors.RequesterWithoutCpf);
    }

    [Fact]
    public async Task Request_ValorComTresCasas_LancaValidationException()
    {
        var act = () => Request().HandleAsync(Command(amount: 1.001m), Ct);

        await act.Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task Get_DonoEnxerga()
    {
        var transfer = TestData.NewTransfer(requestedBy: "user-ana");
        _transfers.GetByIdAsync(transfer.Id, Arg.Any<CancellationToken>()).Returns(transfer);

        var result = await new GetTransferHandler(_transfers, TestUser.Ana).HandleAsync(transfer.Id, Ct);

        result.Value.Id.Should().Be(transfer.Id);
    }

    [Fact]
    public async Task Get_OutroClienteRecebeNotFound_NaoRevelaQueExiste()
    {
        var transfer = TestData.NewTransfer(requestedBy: "user-ana");
        _transfers.GetByIdAsync(transfer.Id, Arg.Any<CancellationToken>()).Returns(transfer);

        var result = await new GetTransferHandler(_transfers, TestUser.Bruno).HandleAsync(transfer.Id, Ct);

        result.Error.Should().Be(TransferErrors.NotFound(transfer.Id));
    }

    [Fact]
    public async Task Get_AdminEnxergaQualquerUma()
    {
        var transfer = TestData.NewTransfer(requestedBy: "user-ana");
        _transfers.GetByIdAsync(transfer.Id, Arg.Any<CancellationToken>()).Returns(transfer);

        var result = await new GetTransferHandler(_transfers, TestUser.Admin).HandleAsync(transfer.Id, Ct);

        result.IsSuccess.Should().BeTrue();
    }
}
