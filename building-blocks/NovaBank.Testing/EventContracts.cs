using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using NJsonSchema;
using NovaBank.Contracts;

namespace NovaBank.Testing;

/// <summary>
/// Contratos de EVENTOS, lado do consumidor. O produtor já prova que o que publica segue o JSON Schema; aqui o
/// consumidor prova que entende TUDO o que o schema permite: cada exemplo do schema (mínimo e completo) é lido
/// exatamente como o serviço lê (<see cref="EventSerializer"/>) e nenhum campo pode se perder no caminho.
/// </summary>
/// <remarks>
/// Pega, por exemplo: propriedade renomeada no record (o campo do JSON é ignorado e vira null/0), tipo
/// incompatível (texto onde o record espera número), enum que não aceita um valor novo do schema.
/// </remarks>
public static class EventContracts
{
    /// <summary>Os exemplos do schema, cada um já validado contra o próprio schema (exemplo inválido não vale).</summary>
    public static async Task<IReadOnlyList<string>> ExamplesOfAsync(string eventType, CancellationToken cancellationToken)
    {
        var path = ContractSchemas.PathOf(eventType);
        var schema = await JsonSchema.FromFileAsync(path, cancellationToken);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, cancellationToken));

        var examples = document.RootElement.GetProperty("examples").EnumerateArray().Select(e => e.GetRawText()).ToList();
        for (var i = 0; i < examples.Count; i++)
        {
            var errors = schema.Validate(examples[i]);
            if (errors.Count > 0)
            {
                throw new InvalidOperationException(
                    $"O exemplo {i} de {eventType} não segue o próprio schema: {string.Join("; ", errors)}");
            }
        }

        return examples;
    }

    /// <summary>
    /// Lê cada exemplo como o consumidor lê e escreve de volta: devolve os campos que não sobreviveram
    /// (lista vazia = o consumidor entende o contrato inteiro).
    /// </summary>
    public static async Task<IReadOnlyList<string>> FieldsLostByConsumerAsync<TData>(
        string eventType, CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        var examples = await ExamplesOfAsync(eventType, cancellationToken);
        for (var i = 0; i < examples.Count; i++)
        {
            EventEnvelope<TData>? envelope;
            try
            {
                envelope = EventSerializer.Deserialize<TData>(examples[i]);
            }
            catch (JsonException ex)
            {
                problems.Add($"exemplo {i}: o consumidor não consegue ler ({ex.Message})");
                continue;
            }

            var readBack = JsonSerializer.SerializeToNode(envelope, EventSerializer.Options);
            Compare(JsonNode.Parse(examples[i]), readBack, $"exemplo {i}: $", problems);
        }

        return problems;
    }

    /// <summary>Compara só o que está no exemplo: campo a mais no record não é problema, campo perdido é.</summary>
    private static void Compare(JsonNode? expected, JsonNode? actual, string path, List<string> problems)
    {
        switch (expected)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    Compare(value, (actual as JsonObject)?[key], $"{path}.{key}", problems);
                }

                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    Compare(array[i], (actual as JsonArray) is { } a && i < a.Count ? a[i] : null, $"{path}[{i}]", problems);
                }

                break;
            case null when actual is not null:
                problems.Add($"{path}: esperado null, lido {actual.ToJsonString()}");
                break;
            case JsonValue value when !SameValue(value, actual as JsonValue):
                problems.Add($"{path}: esperado {value.ToJsonString()}, lido {actual?.ToJsonString() ?? "nada"}");
                break;
        }
    }

    /// <summary>Mesmo VALOR, não mesmo texto: 150.70 = 150.7 e "10:00Z" = "10:00+00:00".</summary>
    private static bool SameValue(JsonValue expected, JsonValue? actual)
    {
        if (actual is null)
        {
            return false;
        }

        if (expected.GetValueKind() == JsonValueKind.Number && actual.GetValueKind() == JsonValueKind.Number)
        {
            return expected.GetValue<decimal>() == actual.GetValue<decimal>();
        }

        if (expected.GetValueKind() == JsonValueKind.String && actual.GetValueKind() == JsonValueKind.String)
        {
            var (e, a) = (expected.GetValue<string>(), actual.GetValue<string>());
            return string.Equals(e, a, StringComparison.Ordinal) || SameInstant(e, a);
        }

        return JsonNode.DeepEquals(expected, actual);
    }

    private static bool SameInstant(string expected, string actual) =>
        expected.Contains('T', StringComparison.Ordinal)
        && DateTimeOffset.TryParse(expected, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var e)
        && DateTimeOffset.TryParse(actual, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var a)
        && e == a;
}
