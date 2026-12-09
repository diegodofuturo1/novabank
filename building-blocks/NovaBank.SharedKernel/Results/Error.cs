namespace NovaBank.SharedKernel.Results;

/// <summary>Categoria do erro — usada pela API para escolher o status HTTP.</summary>
public enum ErrorType
{
    Failure = 0,
    Validation = 1,
    NotFound = 2,
    Conflict = 3,
    BusinessRule = 4,

    /// <summary>Usuário autenticado, mas sem permissão para esta operação (HTTP 403).</summary>
    Forbidden = 5,
}

/// <summary>Erro de negócio esperado, com código estável (para o frontend) e mensagem legível.</summary>
public sealed record Error(string Code, string Message, ErrorType Type = ErrorType.Failure)
{
    public static readonly Error None = new(string.Empty, string.Empty);

    public static Error Validation(string code, string message) => new(code, message, ErrorType.Validation);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error BusinessRule(string code, string message) => new(code, message, ErrorType.BusinessRule);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);
}
