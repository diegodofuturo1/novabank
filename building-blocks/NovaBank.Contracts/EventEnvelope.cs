using System.Text.Json;
using System.Text.Json.Serialization;

namespace NovaBank.Contracts;

/// <summary>
/// Envelope de todo evento de integração (inspirado no CloudEvents). Os metadados ficam junto dos dados,
/// então a mensagem se explica sozinha em qualquer consumidor, log ou ferramenta (Kafka UI).
/// </summary>
/// <param name="Id">Identificador único da mensagem. Consumidores usam para descartar duplicatas (Inbox).</param>
/// <param name="Type">Nome do evento, igual ao tópico (ex.: "transfers.requested").</param>
/// <param name="Version">Versão do formato de <paramref name="Data"/>. Mudança incompatível = nova versão.</param>
/// <param name="OccurredAt">Quando o fato aconteceu no domínio (não quando foi publicado).</param>
/// <param name="CorrelationId">Liga o evento à requisição HTTP que o originou (logs de ponta a ponta).</param>
/// <param name="Data">O conteúdo do evento.</param>
public sealed record EventEnvelope<T>(
    Guid Id,
    string Type,
    int Version,
    DateTimeOffset OccurredAt,
    string? CorrelationId,
    T Data);

/// <summary>Serialização única de eventos: camelCase, números sempre como número, enums como texto.</summary>
public static class EventSerializer
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize<T>(EventEnvelope<T> envelope) => JsonSerializer.Serialize(envelope, Options);

    public static EventEnvelope<T>? Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<EventEnvelope<T>>(json, Options);
}
