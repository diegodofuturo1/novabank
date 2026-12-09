using NovaBank.Accounts.Domain.Accounts;
using NovaBank.Accounts.Domain.Common;

namespace NovaBank.Accounts.UnitTests;

/// <summary>Builders de dados de teste (Test Data Builder / Object Mother).</summary>
internal static class TestData
{
    public const string ValidCpf = "52998224725";

    public const string OtherCpf = "11144477735";

    public static readonly DateTimeOffset Now = new(2026, 12, 8, 10, 0, 0, TimeSpan.Zero);

    public static Account NewAccount(decimal initialBalance = 0)
    {
        var account = Account.Open(AccountNumber.FromSequence(1), Cpf.Create(ValidCpf).Value, "Ana Souza", Now).Value;
        if (initialBalance > 0)
        {
            account.Deposit(Money.Create(initialBalance).Value, Now);
        }

        account.ClearDomainEvents();
        return account;
    }

    public static Money Brl(decimal amount) => Money.Create(amount).Value;
}

/// <summary>Relógio fixo: testes determinísticos não dependem da hora real.</summary>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>Dublê do usuário logado (no lugar das claims do token).</summary>
internal sealed record TestUser(string? Cpf, bool IsAdmin = false) : NovaBank.Accounts.Application.Abstractions.ICurrentUser
{
    /// <summary>Titular das contas criadas por <see cref="TestData.NewAccount"/>.</summary>
    public static readonly TestUser Owner = new(TestData.ValidCpf);

    /// <summary>Outro cliente, que não é titular.</summary>
    public static readonly TestUser Stranger = new(TestData.OtherCpf);

    /// <summary>Backoffice que não é titular.</summary>
    public static readonly TestUser Admin = new(TestData.OtherCpf, IsAdmin: true);
}
