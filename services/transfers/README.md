# Transfers API

Microsserviço que **recebe pedidos de transferência** entre contas e acompanha o seu desfecho. Ele registra o pedido e publica `transfers.requested`. Antifraude, débito e crédito acontecem depois, na saga (ADR-0008), e a Transfers consome o resultado (`transfers.completed` / `transfers.rejected`) para atualizar o status.

```
Cliente ──POST + Idempotency-Key──► Gateway ──► Transfers API ──┬─► PostgreSQL: transfers + outbox_messages (1 transação)
                                                                │
                                                                └─► Redis: chave de idempotência
                                      OutboxPublisher (background) ──► Kafka: transfers.requested
```

## Endpoints (`/api/v1/transfers`)

| Método | Rota                            | Quem pode                           | Respostas                    |
| ------ | ------------------------------- | ----------------------------------- | ---------------------------- |
| POST   | `/`                             | `customer` com CPF no token         | 202, 400, 401, 403, 409, 422 |
| GET    | `/{id}`                         | quem pediu ou `admin` (outros: 404) | 200, 401, 404                |
| GET    | `/health/live`, `/health/ready` | público                             | 200, 503                     |

O POST responde **202 Accepted** com `Location: /api/v1/transfers/{id}` e `status: "Requested"`: o pedido foi aceito, mas o resultado ainda não existe. Cerca de 1 segundo depois, o GET mostra o desfecho:

| `status`    | Significado                                           | Campos extras                                               |
| ----------- | ----------------------------------------------------- | ----------------------------------------------------------- |
| `Requested` | aguardando a saga                                     |                                                             |
| `Completed` | dinheiro movido                                       | `processedAt`                                               |
| `Rejected`  | recusada pelo antifraude ou pela Accounts; nada mudou | `processedAt`, `rejectionCode` (estável), `rejectionReason` |

### Idempotência

O POST **exige** o header `Idempotency-Key`, gerado pelo cliente por operação (um UUID, por exemplo) e reenviado igual em toda retentativa.

| Situação                                               | Resposta                                                   |
| ------------------------------------------------------ | ---------------------------------------------------------- |
| Primeira vez                                           | executa; 202                                               |
| Mesma chave e mesmo corpo (retentativa)                | a **mesma** resposta, com `Idempotent-Replayed: true`      |
| Mesma chave enquanto a primeira ainda executa          | 409 `idempotency.in_progress` + `Retry-After: 1`           |
| Mesma chave com outro corpo                            | 422 `idempotency.key_reused`                               |
| Sem a chave, ou fora do formato `[A-Za-z0-9_-]{8,100}` | 400 `idempotency.key_required` / `idempotency.key_invalid` |

Duas camadas de proteção:

1. **Redis** (rápido): `SET NX` com TTL de 30s marca a chave como "em processamento"; a resposta pronta fica guardada por 24h.
2. **PostgreSQL** (verdade final): índice único em `(requested_by, idempotency_key)`. Se o Redis cair, a API **falha aberta** (segue sem cache) e o banco segura a duplicata.

## Arquitetura

```
src/
├── NovaBank.Transfers.Domain          Transfer (agregado), TransferRequested (evento de domínio), erros
├── NovaBank.Transfers.Application     casos de uso (handlers injetados direto, sem MediatR), validador, portas
├── NovaBank.Transfers.Infrastructure  EF Core + outbox, repositório, RedisIdempotencyStore, TransferEventMapper
└── NovaBank.Transfers.Api             Minimal APIs, IdempotencyFilter, JWT + políticas, ProblemDetails, Scalar
tests/
├── NovaBank.Transfers.UnitTests         domínio, handlers, contrato do evento (JSON Schema)
└── NovaBank.Transfers.IntegrationTests  API real + PostgreSQL, Redis e Kafka via Testcontainers
```

Peças compartilhadas em `building-blocks/`:

- **NovaBank.Contracts**: eventos de integração versionados (`TransferRequestedV1`), envelope e JSON Schemas.
- **NovaBank.Messaging**: `OutboxMessage`, `OutboxPublisher<TContext>` e o produtor Kafka.

## Rodando

```bash
npm run infra:up
dotnet run --project services/transfers/src/NovaBank.Transfers.Api   # http://localhost:5102/scalar
```

Exemplos em [transfers.http](src/NovaBank.Transfers.Api/transfers.http). Para ver os eventos, use o Kafka UI em http://localhost:8085 (tópico `transfers.requested`).

## Decisões de implementação

- **Transactional Outbox**: a transferência e o evento são gravados na mesma transação; um `BackgroundService` publica depois. Entrega _at-least-once_, na ordem. Detalhes no [ADR-0007](../../docs/adr/0007-outbox-idempotencia-e-contratos.md).
- **Chave da mensagem = conta de origem**: eventos da mesma conta caem na mesma partição e são consumidos em ordem.
- **Evento de domínio ≠ evento de integração**: `TransferRequested` (interno) é traduzido para `TransferRequestedV1` (contrato público) pelo `TransferEventMapper`.
- **O CPF de quem pediu vai no evento**: a Accounts confere a titularidade antes de debitar. É dado pessoal (LGPD): tópico interno, acesso restrito.
- **Consumidores do desfecho** com Inbox (`inbox_messages`): o mesmo evento aplicado duas vezes não muda nada. Desfecho contraditório (recusar uma concluída) vai para o dead letter.
