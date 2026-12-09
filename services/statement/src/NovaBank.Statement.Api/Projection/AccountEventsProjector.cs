using System.Text.Json;
using System.Text.Json.Nodes;
using NovaBank.Contracts;
using NovaBank.Contracts.Events;
using NovaBank.Messaging.Kafka;

namespace NovaBank.Statement.Api.Projection;

/// <summary>
/// Projeção: transforma os eventos de accounts.events em documentos do read model.
///
/// O tópico carrega MAIS DE UM tipo de evento (conta aberta, lançamento). O envelope chega com os dados
/// ainda "crus" (<see cref="JsonObject"/>) e o tipo decide como ler. Tipos desconhecidos são ignorados:
/// é o "tolerant reader". A Accounts pode começar a publicar um evento novo (ex.: conta bloqueada) sem
/// quebrar este consumidor; ele só passa a tratar o evento quando alguém escrever o caso aqui.
///
/// Idempotência sem Inbox: os documentos usam o id do evento (ou da conta) como _id, então reaplicar a
/// mesma mensagem não muda nada. Funciona porque cada mensagem gera UMA escrita; quando um efeito tem
/// várias escritas que precisam ir juntas (Accounts), aí entra o Inbox na mesma transação.
/// </summary>
internal sealed partial class AccountEventsProjector(StatementStore store, ILogger<AccountEventsProjector> logger)
    : IIntegrationEventConsumer<JsonObject>
{
    public const string ConsumerGroup = "statement-projector";

    public async Task HandleAsync(EventEnvelope<JsonObject> envelope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        switch (envelope.Type)
        {
            case AccountOpenedV1.EventType:
                EnsureVersion(envelope, AccountOpenedV1.Version);
                await store.UpsertAccountAsync(AccountView.From(Read<AccountOpenedV1>(envelope)), cancellationToken);
                break;

            case AccountEntryPostedV1.EventType:
                EnsureVersion(envelope, AccountEntryPostedV1.Version);
                var entry = EntryView.From(envelope.Id, Read<AccountEntryPostedV1>(envelope));
                if (!await store.TryInsertEntryAsync(entry, cancellationToken))
                {
                    LogDuplicate(envelope.Id);
                }

                break;

            default:
                LogIgnored(envelope.Type, envelope.Id);
                break;
        }
    }

    private static T Read<T>(EventEnvelope<JsonObject> envelope) =>
        envelope.Data.Deserialize<T>(EventSerializer.Options)
        ?? throw new InvalidOperationException($"Evento {envelope.Id} sem dados.");

    // Uma V2 tem formato diferente: ler como V1 gravaria dado errado. Falha (e vai para o dead letter).
    private static void EnsureVersion(EventEnvelope<JsonObject> envelope, int supported)
    {
        if (envelope.Version != supported)
        {
            throw new NotSupportedException($"{envelope.Type} v{envelope.Version} não suportado (esperado v{supported}).");
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Lançamento {EventId} já projetado: ignorado")]
    private partial void LogDuplicate(Guid eventId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Evento {Type} ({EventId}) não interessa ao extrato: ignorado")]
    private partial void LogIgnored(string type, Guid eventId);
}
