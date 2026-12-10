using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Domain.Accounts;

/// <summary>Catálogo de erros do agregado Account. Códigos estáveis para o frontend tratar.</summary>
// Stryker disable String : campos static readonly são inicializados uma vez por processo, antes de o mutante
// ser ativado (o Stryker não consegue testá-los). Os códigos e mensagens ficam protegidos pelo ErrorCatalogTests.
public static class AccountErrors
{
    public const int HolderNameMaxLength = 120;

    public static readonly Error HolderNameRequired =
        Error.Validation("account.holder_name_required", "O nome do titular é obrigatório.");

    public static readonly Error HolderNameTooLong =
        Error.Validation("account.holder_name_too_long", $"O nome do titular deve ter no máximo {HolderNameMaxLength} caracteres.");

    public static readonly Error InsufficientFunds =
        Error.BusinessRule("account.insufficient_funds", "Saldo insuficiente.");

    public static readonly Error NotActive =
        Error.BusinessRule("account.not_active", "A conta não está ativa.");

    public static readonly Error CpfAlreadyHasAccount =
        Error.Conflict("account.cpf_already_has_account", "Já existe uma conta para este CPF.");

    /// <summary>Busca de destinatário sem resultado (não existe ou não está ativa: o motivo não é revelado).</summary>
    public static readonly Error RecipientNotFound =
        Error.NotFound("account.recipient_not_found", "Nenhuma conta ativa com esta agência e número.");

    public static Error NotFound(Guid accountId) =>
        Error.NotFound("account.not_found", $"Conta '{accountId}' não encontrada.");
}
