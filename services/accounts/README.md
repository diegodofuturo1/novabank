# Accounts API

Microsserviço responsável por **contas correntes**: abertura, consulta de saldo e operações de caixa (depósito e saque).

## Endpoints (`/api/v1/accounts`)

Todas as rotas exigem `Authorization: Bearer <token do Keycloak>` (401 sem ele). Os health checks são públicos.

| Método | Rota                            | Quem pode                                      | Respostas                         |
| ------ | ------------------------------- | ---------------------------------------------- | --------------------------------- |
| POST   | `/`                             | `customer` no próprio CPF; `admin` em qualquer | 201, 400, 401, 403, 409           |
| GET    | `/{id}`                         | titular ou `admin` (outros recebem 404)        | 200, 401, 404                     |
| GET    | `/?cpf=&page=&pageSize=`        | `customer`: só as próprias; `admin`: todas     | 200, 400, 401, 403                |
| GET    | `/recipient?branch=&number=`    | `customer` (destinatário de transferência)     | 200, 400, 401, 403, 404           |
| POST   | `/{id}/deposits`                | só o titular (`customer`)                      | 200, 400, 401, 403, 404, 422      |
| POST   | `/{id}/withdrawals`             | só o titular (`customer`)                      | 200, 400, 401, 403, 404, 409, 422 |
| GET    | `/health/live`, `/health/ready` | público                                        | 200, 503                          |

Erros seguem o padrão **ProblemDetails (RFC 9457)**, com um `code` estável para o frontend:

```json
{
  "status": 422,
  "title": "Regra de negócio violada",
  "detail": "Saldo insuficiente.",
  "code": "account.insufficient_funds",
  "traceId": "0HNQL74BRACR6:00000001"
}
```

| Status | Quando                                                                   |
| ------ | ------------------------------------------------------------------------ |
| 400    | Entrada inválida (FluentValidation ou Value Object inválido, ex.: CPF)   |
| 401    | Sem token, ou token inválido (assinatura, emissor, audiência, validade)  |
| 403    | Sem o papel exigido, ou operação em recurso de outra pessoa (`access.*`) |
| 404    | Conta não encontrada, ou conta de outro cliente (não revela que existe)  |
| 409    | CPF já cadastrado ou conflito de concorrência (tente de novo)            |
| 422    | Regra de negócio violada (saldo insuficiente, conta inativa)             |

## Arquitetura

```
src/
├── NovaBank.Accounts.Domain          Account (agregado), Money, Cpf, AccountNumber (value objects), eventos
├── NovaBank.Accounts.Application     Commands/Queries (MediatR), validadores, behaviors, portas, AccountAccess
├── NovaBank.Accounts.Infrastructure  EF Core + PostgreSQL, repositório, sequence, queries
└── NovaBank.Accounts.Api             Minimal APIs, JWT + políticas, ProblemDetails, OpenAPI/Scalar, health checks
tests/
├── NovaBank.Accounts.UnitTests         domínio + handlers (NSubstitute) + validadores
└── NovaBank.Accounts.IntegrationTests  API real + PostgreSQL via Testcontainers + tokens de teste (SecurityTests)
```

Fluxo de uma requisição:

```
HTTP → Endpoint → MediatR → LoggingBehavior → ValidationBehavior → Handler → Agregado (regras)
                                                                       ↓
                                                     Repository / UnitOfWork (EF Core) → PostgreSQL
```

## Decisões de implementação

- **Dinheiro em `decimal`**, coluna `numeric(18,2)`. Nunca `double`.
- **Concorrência otimista** pela coluna de sistema `xmin` do PostgreSQL. Dois saques simultâneos não deixam o saldo negativo: um deles recebe 409. Há um teste de integração que dispara 10 saques em paralelo.
- **Número da conta** vem de uma `SEQUENCE` do banco, com dígito verificador módulo 11.
- **IDs Guid v7**: ordenáveis por tempo, o que evita fragmentar o índice.
- **CPF mascarado** em todas as respostas (LGPD).
- **Eventos de domínio** (`AccountOpened`, `MoneyDeposited`, `TransferDebited`…) viram eventos de integração em `accounts.events` (ver abaixo).

## Saga de transferência (Fase 4.2)

A Accounts executa o passo que move o dinheiro ([ADR-0008](../../docs/adr/0008-saga-de-transferencia.md)):

```
Kafka: transfers.approved ──► TransferApprovedConsumer (Inbox) ──► ExecuteTransferHandler ──► FundsTransfer
                                                                          │
                     outbox: transfers.completed  ou  transfers.rejected ◄┘  (mesma transação dos saldos)
```

- **`FundsTransfer`** (domain service) valida as duas contas antes de mexer em qualquer saldo; débito e crédito vão no mesmo `SaveChanges`. Não existe "debitado sem creditar", então a saga não precisa de compensação.
- **Titularidade:** o CPF de quem pediu (vindo do token, na Transfers) precisa ser o titular da conta de origem.
- **Recusas** são desfechos de negócio publicados em `transfers.rejected`: `account.insufficient_funds`, `account.not_active`, `transfer.not_account_holder`, `transfer.source_not_found`, `transfer.destination_not_found`, `transfer.destination_not_active`.
- **Concorrência:** transferências simultâneas da mesma conta são serializadas pela partição do Kafka (chave = conta de origem). O `xmin` cobre o crédito concorrente no destino (o conflito vira nova tentativa).

## Livro-razão para o extrato (Fase 4.3)

Toda alteração de conta gravada vira evento em `accounts.events`, pelo outbox, na mesma transação do saldo ([ADR-0009](../../docs/adr/0009-extrato-cqrs-mongodb.md)):

| Evento de domínio                      | Evento de integração                                                             |
| -------------------------------------- | -------------------------------------------------------------------------------- |
| `AccountOpened`                        | `accounts.opened` (com titular e CPF)                                            |
| `MoneyDeposited` / `MoneyWithdrawn`    | `accounts.entry_posted` (deposit / withdrawal)                                   |
| `TransferDebited` / `TransferCredited` | `accounts.entry_posted` (transfer_out / transfer_in, com a conta da outra ponta) |

- Quem faz a tradução é o **`AccountEventsOutboxInterceptor`** (interceptor do EF Core): qualquer handler que altere uma conta publica sem precisar lembrar. `AccountBlocked` ainda não vira contrato (nenhum consumidor precisa).
- Chave da mensagem = id da conta: a abertura sempre chega antes dos lançamentos, e eles chegam em ordem.
- O correlation id vem do header HTTP ou, nos consumidores, da mensagem que está sendo processada (`CorrelationContext`).
- **Carga inicial:** a migration `AccountLedgerBackfill` põe no outbox as contas que já existiam (abertura + `opening_balance` com o saldo atual), com ids determinísticos.

## Destinatário de transferência (Fase 4.5)

O cliente só enxerga as próprias contas (anti-BOLA), mas para transferir precisa do **id** da conta de outra pessoa. Este endpoint é a exceção controlada: recebe agência e número (o dígito verificador é conferido antes de ir ao banco) e devolve **só** `id`, agência, número e o nome **mascarado** (`Bruno L. S.`), para o cliente confirmar o favorecido. Sem saldo, CPF ou status; conta inexistente e conta inativa dão o mesmo 404 (`account.recipient_not_found`).
