using System.Globalization;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.Accounts.Domain.Common;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.UnitTests.Domain;

/// <summary>
/// O <c>code</c> de cada erro é CONTRATO: o front escolhe a mensagem e o comportamento por ele
/// (ex.: <c>account.recipient_not_found</c>). Os outros testes comparam o erro com a própria constante
/// (<c>Should().Be(AccountErrors.X)</c>), então renomear o código não quebrava nada; o teste de mutação mostrou isso.
/// Aqui cada código fica fixado, e toda mensagem tem que existir (é o que o usuário lê).
/// </summary>
public sealed class ErrorCatalogTests
{
    public static TheoryData<string, Error> Catalog => new()
    {
        { "account.holder_name_required", AccountErrors.HolderNameRequired },
        { "account.holder_name_too_long", AccountErrors.HolderNameTooLong },
        { "account.insufficient_funds", AccountErrors.InsufficientFunds },
        { "account.not_active", AccountErrors.NotActive },
        { "account.cpf_already_has_account", AccountErrors.CpfAlreadyHasAccount },
        { "account.recipient_not_found", AccountErrors.RecipientNotFound },
        { "account.not_found", AccountErrors.NotFound(Guid.Empty) },
        { "cpf.invalid", CpfErrors.Invalid },
        { "transfer.source_not_found", TransferExecutionErrors.SourceNotFound },
        { "transfer.destination_not_found", TransferExecutionErrors.DestinationNotFound },
        { "transfer.not_account_holder", TransferExecutionErrors.NotAccountHolder },
        { "transfer.destination_not_active", TransferExecutionErrors.DestinationNotActive },
        { "transfer.same_account", TransferExecutionErrors.SameAccount },
        { "transfer.invalid_amount", TransferExecutionErrors.InvalidAmount },
        { "money.must_be_positive", MoneyErrors.MustBePositive },
        { "money.too_many_decimals", MoneyErrors.TooManyDecimals },
        { "money.unsupported_currency", MoneyErrors.UnsupportedCurrency("USD") },
    };

    [Theory]
    [MemberData(nameof(Catalog))]
    public void Erro_TemCodigoEstavelEMensagem(string code, Error error)
    {
        error.Code.Should().Be(code);
        error.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void MensagensComValor_MostramOValor()
    {
        var id = Guid.NewGuid();

        AccountErrors.NotFound(id).Message.Should().Contain(id.ToString());
        AccountErrors.HolderNameTooLong.Message.Should()
            .Contain(AccountErrors.HolderNameMaxLength.ToString(CultureInfo.InvariantCulture));
        MoneyErrors.UnsupportedCurrency("USD").Message.Should().Contain("USD");
    }
}
