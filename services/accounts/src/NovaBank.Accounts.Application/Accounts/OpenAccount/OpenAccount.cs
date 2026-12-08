using FluentValidation;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Accounts.OpenAccount;

// Vertical slice: comando + validador + handler do mesmo caso de uso ficam juntos.

public sealed record OpenAccountCommand(string Cpf, string HolderName) : ICommand<AccountResponse>;

/// <summary>Validação de formato (entrada HTTP). Regras de negócio ficam no domínio.</summary>
public sealed class OpenAccountValidator : AbstractValidator<OpenAccountCommand>
{
    public OpenAccountValidator()
    {
        RuleFor(x => x.Cpf).NotEmpty();
        RuleFor(x => x.HolderName).NotEmpty().MaximumLength(AccountErrors.HolderNameMaxLength);
    }
}

public sealed class OpenAccountHandler(
    IAccountRepository accounts,
    IAccountNumberGenerator numberGenerator,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : ICommandHandler<OpenAccountCommand, AccountResponse>
{
    public async Task<Result<AccountResponse>> Handle(OpenAccountCommand command, CancellationToken cancellationToken)
    {
        var cpf = Cpf.Create(command.Cpf);
        if (cpf.IsFailure)
        {
            return cpf.Error;
        }

        if (await accounts.ExistsByCpfAsync(cpf.Value, cancellationToken))
        {
            return AccountErrors.CpfAlreadyHasAccount;
        }

        var number = await numberGenerator.NextAsync(cancellationToken);
        var account = Account.Open(number, cpf.Value, command.HolderName, clock.GetUtcNow());
        if (account.IsFailure)
        {
            return account.Error;
        }

        accounts.Add(account.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return AccountResponse.From(account.Value);
    }
}
