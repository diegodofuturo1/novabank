using FluentValidation;
using NovaBank.Accounts.Application.Abstractions;
using NovaBank.Accounts.Domain.Accounts;
using NovaBank.SharedKernel.Results;

namespace NovaBank.Accounts.Application.Accounts.FindRecipient;

/// <summary>
/// "Para quem vai o dinheiro?" O cliente digita agência e número; a resposta traz o id (que a Transfers API
/// precisa) e o nome MASCARADO, para ele confirmar que é a pessoa certa antes de enviar (como o "confirme o
/// favorecido" dos apps de banco).
///
/// Por que não reaproveitar o GET /accounts/{id}? Ele devolve saldo e CPF, e só para o titular (anti-BOLA).
/// Aqui o cliente consulta a conta de OUTRA pessoa, então a resposta tem o mínimo: nada de saldo, CPF ou status.
/// </summary>
public sealed record FindRecipientQuery(string Branch, string Number) : IQuery<RecipientResponse>;

public sealed record RecipientResponse(Guid Id, string Branch, string Number, string HolderName)
{
    public static RecipientResponse From(Account account) =>
        new(account.Id, account.Branch, account.Number.Value, MaskName(account.HolderName));

    /// <summary>"Bruno Lima Santos" → "Bruno L. S.": dá para reconhecer sem expor o nome completo.</summary>
    public static string MaskName(string fullName)
    {
        var parts = (fullName ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0
            ? string.Empty
            : string.Join(' ', [parts[0], .. parts.Skip(1).Select(p => $"{char.ToUpperInvariant(p[0])}.")]);
    }
}

public sealed class FindRecipientValidator : AbstractValidator<FindRecipientQuery>
{
    public FindRecipientValidator()
    {
        RuleFor(x => x.Branch)
            .Matches("^[0-9]{4}$").WithMessage("A agência tem 4 dígitos.");
        RuleFor(x => x.Number)
            .Must(n => AccountNumber.TryParse(n, out _)).WithMessage("Número de conta inválido. Confira os dígitos.");
    }
}

public sealed class FindRecipientHandler(IAccountQueries queries) : IQueryHandler<FindRecipientQuery, RecipientResponse>
{
    public async Task<Result<RecipientResponse>> Handle(FindRecipientQuery query, CancellationToken cancellationToken)
    {
        // O validador (pipeline) já barrou formato inválido; a checagem aqui protege quem chamar o handler direto
        if (!AccountNumber.TryParse(query.Number, out var number))
        {
            return AccountErrors.RecipientNotFound;
        }

        var account = await queries.FindActiveByNumberAsync(query.Branch, number!, cancellationToken);
        return account is null ? AccountErrors.RecipientNotFound : RecipientResponse.From(account);
    }
}
