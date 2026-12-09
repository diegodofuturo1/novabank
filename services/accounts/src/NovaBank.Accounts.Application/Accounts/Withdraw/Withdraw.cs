using FluentValidation;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.Accounts.Domain.Common;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Accounts.Withdraw;

public sealed record WithdrawCommand(Guid AccountId, decimal Amount) : ICommand<BalanceResponse>;

public sealed class WithdrawValidator : AbstractValidator<WithdrawCommand>
{
    public WithdrawValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
    }
}

/// <summary>
/// Saque. Se dois saques simultâneos lerem o mesmo saldo, a concorrência otimista (coluna xmin do Postgres)
/// faz o segundo SaveChanges falhar — a API responde 409 e o cliente tenta de novo com o saldo atualizado.
/// </summary>
public sealed class WithdrawHandler(
    IAccountRepository accounts, IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
    : ICommandHandler<WithdrawCommand, BalanceResponse>
{
    public async Task<Result<BalanceResponse>> Handle(WithdrawCommand command, CancellationToken cancellationToken)
    {
        var amount = Money.Create(command.Amount);
        if (amount.IsFailure)
        {
            return amount.Error;
        }

        var loaded = await accounts.GetForMovementAsync(command.AccountId, currentUser, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var account = loaded.Value;
        var result = account.Withdraw(amount.Value, clock.GetUtcNow());
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return BalanceResponse.From(account);
    }
}
