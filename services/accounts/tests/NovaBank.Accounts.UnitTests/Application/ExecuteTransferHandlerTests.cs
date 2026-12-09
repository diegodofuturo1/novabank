using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Application.Accounts.ExecuteTransfer;
using NovaBank.Accounts.Domain.Accounts;
using NSubstitute;

namespace NovaBank.Accounts.UnitTests.Application;

public sealed class ExecuteTransferHandlerTests
{
    private readonly IAccountRepository _accounts = Substitute.For<IAccountRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ITransferOutcomePublisher _outcomes = Substitute.For<ITransferOutcomePublisher>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ExecuteTransferHandler Handler() => new(_accounts, _unitOfWork, _outcomes, new FixedTimeProvider(TestData.Now));

    private Account Existing(decimal balance)
    {
        var account = TestData.NewAccount(initialBalance: balance);
        _accounts.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);
        return account;
    }

    private static TransferExecution Transfer(Guid source, Guid destination, decimal amount = 40, string cpf = TestData.ValidCpf) =>
        new(Guid.NewGuid(), source, destination, amount, "BRL", "user-ana", cpf, "corr-12345678");

    [Fact]
    public async Task Valida_MoveODinheiroPublicaCompletedEGrava()
    {
        var source = Existing(100);
        var destination = Existing(0);
        var transfer = Transfer(source.Id, destination.Id);

        var result = await Handler().Handle(new ExecuteTransferCommand(transfer), Ct);

        result.Value.Completed.Should().BeTrue();
        source.Balance.Amount.Should().Be(60);
        destination.Balance.Amount.Should().Be(40);
        _outcomes.Received(1).Completed(transfer);
        _outcomes.DidNotReceiveWithAnyArgs().Rejected(null!, null!, null!);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SaldoInsuficiente_PublicaRejectedETambemGrava()
    {
        var source = Existing(10);
        var destination = Existing(0);
        var transfer = Transfer(source.Id, destination.Id, amount: 40);

        var result = await Handler().Handle(new ExecuteTransferCommand(transfer), Ct);

        result.Value.ReasonCode.Should().Be("account.insufficient_funds");
        _outcomes.Received(1).Rejected(transfer, "account.insufficient_funds", Arg.Any<string>());
        // Recusa também é gravada: o desfecho (outbox) e o inbox precisam ir para o banco
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        source.Balance.Amount.Should().Be(10);
    }

    [Fact]
    public async Task QuemPediuNaoEOTitular_Recusa()
    {
        var source = Existing(100);
        var destination = Existing(0);

        var result = await Handler().Handle(new ExecuteTransferCommand(Transfer(source.Id, destination.Id, cpf: TestData.OtherCpf)), Ct);

        result.Value.ReasonCode.Should().Be(TransferExecutionErrors.NotAccountHolder.Code);
        source.Balance.Amount.Should().Be(100);
    }

    [Fact]
    public async Task OrigemInexistente_Recusa()
    {
        var destination = Existing(0);

        var result = await Handler().Handle(new ExecuteTransferCommand(Transfer(Guid.NewGuid(), destination.Id)), Ct);

        result.Value.ReasonCode.Should().Be(TransferExecutionErrors.SourceNotFound.Code);
    }

    [Fact]
    public async Task DestinoInexistente_Recusa()
    {
        var source = Existing(100);

        var result = await Handler().Handle(new ExecuteTransferCommand(Transfer(source.Id, Guid.NewGuid())), Ct);

        result.Value.ReasonCode.Should().Be(TransferExecutionErrors.DestinationNotFound.Code);
        source.Balance.Amount.Should().Be(100);
    }

    [Fact]
    public async Task ValorInvalido_Recusa()
    {
        var source = Existing(100);
        var destination = Existing(0);

        var result = await Handler().Handle(new ExecuteTransferCommand(Transfer(source.Id, destination.Id, amount: 1.001m)), Ct);

        result.Value.ReasonCode.Should().Be(TransferExecutionErrors.InvalidAmount.Code);
    }
}
