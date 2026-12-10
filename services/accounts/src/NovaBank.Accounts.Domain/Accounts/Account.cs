using NovaBank.Accounts.Domain.Common;
using NovaBank.SharedKernel.Domain;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Domain.Accounts;

/// <summary>
/// Agregado Conta Corrente. Toda alteração passa pelos métodos desta classe, que protegem as invariantes:
/// <list type="bullet">
///   <item>o saldo nunca fica negativo;</item>
///   <item>só contas ativas movimentam dinheiro;</item>
///   <item>todo movimento gera um evento de domínio.</item>
/// </list>
/// Os setters são privados: não existe <c>account.Balance = 1000</c> fora daqui.
/// </summary>
public sealed class Account : AggregateRoot<Guid>
{
    public const string DefaultBranch = "0001";

    private Account(Guid id, AccountNumber number, Cpf holderCpf, string holderName, DateTimeOffset openedAt)
        : base(id)
    {
        Number = number;
        Branch = DefaultBranch;
        HolderCpf = holderCpf;
        HolderName = holderName;
        Balance = Money.Zero;
        Status = AccountStatus.Active;
        OpenedAt = openedAt;
    }

    // Construtor usado apenas pelo EF Core para materializar a entidade (coberto pelos testes de integração).
    // Stryker disable once all : os testes unitários não passam pelo EF Core
    private Account()
        : base(Guid.Empty)
    {
        Number = null!;
        Branch = DefaultBranch;
        HolderCpf = null!;
        HolderName = null!;
        Balance = Money.Zero;
    }

    public string Branch { get; private set; }

    public AccountNumber Number { get; private set; }

    public Cpf HolderCpf { get; private set; }

    public string HolderName { get; private set; }

    public Money Balance { get; private set; }

    public AccountStatus Status { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>Factory method: a única forma de criar uma conta nova.</summary>
    public static Result<Account> Open(AccountNumber number, Cpf holderCpf, string? holderName, DateTimeOffset now)
    {
        var name = holderName?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            return AccountErrors.HolderNameRequired;
        }

        if (name.Length > AccountErrors.HolderNameMaxLength)
        {
            return AccountErrors.HolderNameTooLong;
        }

        var account = new Account(Guid.CreateVersion7(now), number, holderCpf, name, now);
        account.Raise(new AccountOpened(account.Id, number.Value, now));
        return account;
    }

    public Result Deposit(Money amount, DateTimeOffset now)
    {
        if (Status != AccountStatus.Active)
        {
            return Result.Failure(AccountErrors.NotActive);
        }

        Balance = Balance.Add(amount);
        Raise(new MoneyDeposited(Id, amount.Amount, Balance.Amount, now));
        return Result.Success();
    }

    public Result Withdraw(Money amount, DateTimeOffset now)
    {
        if (Status != AccountStatus.Active)
        {
            return Result.Failure(AccountErrors.NotActive);
        }

        if (Balance.IsLessThan(amount))
        {
            return Result.Failure(AccountErrors.InsufficientFunds);
        }

        Balance = Balance.Subtract(amount);
        Raise(new MoneyWithdrawn(Id, amount.Amount, Balance.Amount, now));
        return Result.Success();
    }

    /// <summary>Débito de transferência. Só o <see cref="FundsTransfer"/> chama (ele já validou as duas contas).</summary>
    internal void DebitTransfer(Money amount, Guid transferId, Account destination, DateTimeOffset now)
    {
        Balance = Balance.Subtract(amount);
        Raise(new TransferDebited(Id, transferId, destination.Id, destination.Number.Value, amount.Amount, Balance.Amount, now));
    }

    /// <summary>Crédito de transferência. Só o <see cref="FundsTransfer"/> chama.</summary>
    internal void CreditTransfer(Money amount, Guid transferId, Account source, DateTimeOffset now)
    {
        Balance = Balance.Add(amount);
        Raise(new TransferCredited(Id, transferId, source.Id, source.Number.Value, amount.Amount, Balance.Amount, now));
    }

    public Result Block(DateTimeOffset now)
    {
        if (Status != AccountStatus.Active)
        {
            return Result.Failure(AccountErrors.NotActive);
        }

        Status = AccountStatus.Blocked;
        Raise(new AccountBlocked(Id, now));
        return Result.Success();
    }
}
