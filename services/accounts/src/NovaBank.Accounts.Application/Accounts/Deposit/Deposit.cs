using FluentValidation;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.Accounts.Domain.Common;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Accounts.Deposit;

public sealed record DepositCommand(Guid AccountId, decimal Amount) : ICommand<BalanceResponse>;

public sealed class DepositValidator : AbstractValidator<DepositCommand>
{
    public DepositValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty();
        RuleFor(x => x.Amount).GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
    }
}

public sealed class DepositHandler(IAccountRepository accounts, IUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<DepositCommand, BalanceResponse>
{
    public async Task<Result<BalanceResponse>> Handle(DepositCommand command, CancellationToken cancellationToken)
    {
        var amount = Money.Create(command.Amount);
        if (amount.IsFailure)
        {
            return amount.Error;
        }

        var account = await accounts.GetByIdAsync(command.AccountId, cancellationToken);
        if (account is null)
        {
            return AccountErrors.NotFound(command.AccountId);
        }

        var result = account.Deposit(amount.Value, clock.GetUtcNow());
        if (result.IsFailure)
        {
            return result.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return BalanceResponse.From(account);
    }
}
