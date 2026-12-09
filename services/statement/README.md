# Statement API

Extrato da conta: o **lado de leitura** do CQRS ([ADR-0009](../../docs/adr/0009-extrato-cqrs-mongodb.md)). Projeta os eventos de `accounts.events` num MongoDB e expõe a consulta. Não tem regra de negócio; quem protege saldos é a Accounts.

```
Kafka: accounts.events ──► AccountEventsProjector ──► MongoDB (statement)
        accounts.opened         │  tolerant reader        ├─ accounts  (titular, para autorizar)
        accounts.entry_posted   │  _id = id do evento     └─ entries   (linhas do extrato, desnormalizadas)
                                ▼
                     GET /api/v1/statements/{accountId}
```

## Endpoint

`GET /api/v1/statements/{accountId}`: titular da conta ou admin; os demais recebem 404.

| Parâmetro   | Exemplo                     | Descrição                                                                 |
| ----------- | --------------------------- | ------------------------------------------------------------------------- |
| `from`      | `2026-12-01T00:00:00-03:00` | início do período (inclusivo)                                             |
| `to`        | `2027-01-01T00:00:00-03:00` | fim do período (exclusivo)                                                |
| `direction` | `debit`                     | `credit` ou `debit`                                                       |
| `kind`      | `transfer_in`               | `deposit`, `withdrawal`, `transfer_in`, `transfer_out`, `opening_balance` |
| `pageSize`  | `20`                        | 1 a 100 (padrão 20)                                                       |
| `cursor`    | `NjM5...`                   | o `nextCursor` da página anterior                                         |

Resposta (resumida):

```json
{
  "account": { "id": "…", "branch": "0001", "number": "00000001-9", "holderName": "Ana Souza" },
  "balance": 1200.0,
  "currency": "BRL",
  "items": [
    {
      "id": "…",
      "postedAt": "2026-12-09T18:40:12.345+00:00",
      "kind": "transfer_out",
      "direction": "debit",
      "description": "Transferência enviada para a conta 00000003-5",
      "amount": 9.5,
      "balanceAfter": 1200.0,
      "transferId": "…",
      "counterpartAccountNumber": "00000003-5"
    }
  ],
  "nextCursor": null
}
```

`balance` é o saldo depois do lançamento mais recente e não depende dos filtros. `nextCursor: null` indica a última página.

## Garantias

- **Idempotente:** lançamento repetido é ignorado (mesmo `_id`); a abertura de conta é um upsert.
- **Ordem:** a chave da mensagem é a conta, então os eventos de uma conta chegam em ordem.
- **Tolerant reader:** tipos de evento desconhecidos são ignorados. Uma versão nova de um tipo conhecido, ou um `kind` desconhecido, vai para `novabank.dead-letter`.
- **Consistência eventual:** cerca de 1 segundo entre o movimento na Accounts e a linha no extrato.

## Rodando

```bash
npm run infra:up
dotnet run --project services/statement/src/NovaBank.Statement.Api   # http://localhost:5103/scalar
```

Em container: `npm run apps:up` (serviço `statement-api`). Pelo gateway: `http://localhost:5100/api/v1/statements/{id}`.

**Reconstruir o read model:** apague a base `statement` no Mongo e o consumer group `statement-projector` no Kafka (Kafka UI). Na subida, o serviço reconsome `accounts.events` desde o início.

## Testes

`services/statement/tests/NovaBank.Statement.Tests`:

- unitários: cursor, validação dos filtros, descrição e direção dos lançamentos, regra de quem pode ler;
- integração com MongoDB e Kafka via Testcontainers: projeção, duplicata, paginação com lançamentos no mesmo instante, filtros, autorização, tolerant reader e dead letter.
