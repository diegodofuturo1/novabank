using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.Accounts.Domain.Common;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Accounts.ExecuteTransfer;

/// <summary>Passo da saga executado pela Accounts: mover o dinheiro de uma transferência aprovada.</summary>
public sealed record ExecuteTransferCommand(TransferExecution Transfer) : ICommand<TransferExecutionOutcome>;

public sealed record TransferExecutionOutcome(bool Completed, string? ReasonCode)
{
    public static readonly TransferExecutionOutcome Success = new(true, null);

    public static TransferExecutionOutcome Rejected(Error error) => new(false, error.Code);
}

/// <summary>
/// Débito e crédito numa única transação, com o desfecho (completed ou rejected) gravado no outbox junto.
///
/// Recusar NÃO é falha técnica: é um desfecho de negócio que precisa ser publicado. Por isso o handler sempre
/// retorna sucesso (com o desfecho dentro) e sempre grava. Exceções ficam para problemas técnicos
/// (banco fora, conflito de concorrência), que o consumidor Kafka tenta de novo.
/// </summary>
public sealed class ExecuteTransferHandler(
    IAccountRepository accounts,
    IUnitOfWork unitOfWork,
    ITransferOutcomePublisher outcomes,
    TimeProvider clock) : ICommandHandler<ExecuteTransferCommand, TransferExecutionOutcome>
{
    public async Task<Result<TransferExecutionOutcome>> Handle(ExecuteTransferCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var transfer = command.Transfer;

        var error = await TryExecuteAsync(transfer, cancellationToken);
        if (error is null)
        {
            outcomes.Completed(transfer);
        }
        else
        {
            outcomes.Rejected(transfer, error.Code, error.Message);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken); // saldos + desfecho (outbox) + inbox, juntos
        return error is null ? TransferExecutionOutcome.Success : TransferExecutionOutcome.Rejected(error);
    }

    private async Task<Error?> TryExecuteAsync(TransferExecution transfer, CancellationToken cancellationToken)
    {
        var amount = Money.Create(transfer.Amount, transfer.Currency);
        if (amount.IsFailure)
        {
            return TransferExecutionErrors.InvalidAmount;
        }

        var source = await accounts.GetByIdAsync(transfer.SourceAccountId, cancellationToken);
        if (source is null)
        {
            return TransferExecutionErrors.SourceNotFound;
        }

        // A Transfers só sabe quem pediu (CPF do token); quem confere a titularidade é o dono dos dados: a Accounts
        if (source.HolderCpf.Value != transfer.RequesterCpf)
        {
            return TransferExecutionErrors.NotAccountHolder;
        }

        var destination = await accounts.GetByIdAsync(transfer.DestinationAccountId, cancellationToken);
        if (destination is null)
        {
            return TransferExecutionErrors.DestinationNotFound;
        }

        var result = FundsTransfer.Execute(source, destination, amount.Value, transfer.TransferId, clock.GetUtcNow());
        return result.IsFailure ? result.Error : null;
    }
}
