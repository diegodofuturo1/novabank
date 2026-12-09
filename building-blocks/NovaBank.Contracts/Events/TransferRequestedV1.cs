namespace NovaBank.Contracts.Events;

/// <summary>
/// Um cliente pediu uma transferência. Publicado pela Transfers API em <see cref="Topics.TransfersRequested"/>,
/// com chave = <see cref="SourceAccountId"/>: eventos da mesma conta de origem caem na mesma partição
/// e são consumidos na ordem em que aconteceram.
/// Consumidores (Fase 4.2): Fraud Worker (aprova/rejeita) e Accounts (debita/credita).
/// </summary>
/// <param name="TransferId">Id da transferência na Transfers API.</param>
/// <param name="SourceAccountId">Conta de origem (debitada).</param>
/// <param name="DestinationAccountId">Conta de destino (creditada).</param>
/// <param name="Amount">Valor, com até 2 casas decimais.</param>
/// <param name="Currency">Moeda ISO 4217 (por enquanto sempre BRL).</param>
/// <param name="RequestedBy">"sub" do token de quem pediu (id do usuário no Keycloak).</param>
/// <param name="RequesterCpf">
/// CPF de quem pediu. A Accounts confere se ele é o titular da conta de origem antes de debitar.
/// É dado pessoal (LGPD): o tópico é interno, com acesso restrito, e a retenção é limitada.
/// </param>
public sealed record TransferRequestedV1(
    Guid TransferId,
    Guid SourceAccountId,
    Guid DestinationAccountId,
    decimal Amount,
    string Currency,
    string RequestedBy,
    string RequesterCpf)
{
    public const string EventType = Topics.TransfersRequested;
    public const int Version = 1;
}
