# Accounts API

Microsserviço responsável por **contas correntes**: abertura, consulta de saldo e operações de caixa (depósito e saque).

## Endpoints (`/api/v1/accounts`)

Todas as rotas exigem `Authorization: Bearer <token do Keycloak>` (401 sem ele). Os health checks são públicos.

| Método | Rota                            | Quem pode                                      | Respostas                         |
| ------ | ------------------------------- | ---------------------------------------------- | --------------------------------- |
| POST   | `/`                             | `customer` no próprio CPF; `admin` em qualquer | 201, 400, 401, 403, 409           |
| GET    | `/{id}`                         | titular ou `admin` (outros recebem 404)        | 200, 401, 404                     |
| GET    | `/?cpf=&page=&pageSize=`        | `customer`: só as próprias; `admin`: todas     | 200, 400, 401, 403                |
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
- **Eventos de domínio** (`AccountOpened`, `MoneyDeposited`…) já são gerados. Na Fase 4 serão publicados no Kafka via Outbox.
