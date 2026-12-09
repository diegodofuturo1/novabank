namespace NovaBank.Messaging;

/// <summary>
/// Correlation id "ambiente" fora de uma requisição HTTP. O <see cref="Kafka.KafkaConsumerService{T}"/> preenche
/// com o id da mensagem que está processando: assim os eventos que o handler gerar (via outbox) herdam o
/// mesmo id, e a operação continua rastreável de ponta a ponta.
///
/// <see cref="AsyncLocal{T}"/> acompanha o fluxo assíncrono (cada mensagem tem o seu valor, mesmo com awaits),
/// sem vazar para outras mensagens processadas em paralelo.
/// </summary>
public static class CorrelationContext
{
    private static readonly AsyncLocal<string?> CurrentValue = new();

    public static string? Current => CurrentValue.Value;

    /// <summary>Define o id até o retorno ser descartado (use com <c>using</c>).</summary>
    public static IDisposable Begin(string? correlationId)
    {
        var previous = CurrentValue.Value;
        CurrentValue.Value = correlationId;
        return new Restore(previous);
    }

    private sealed class Restore(string? previous) : IDisposable
    {
        public void Dispose() => CurrentValue.Value = previous;
    }
}

/// <summary>Provider padrão para quem não está numa requisição HTTP (workers, consumidores).</summary>
public sealed class AmbientCorrelationIdProvider : ICorrelationIdProvider
{
    public string? CorrelationId => CorrelationContext.Current;
}
