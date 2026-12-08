# Accounts API

Microsserviço responsável por **contas correntes**: abertura, consulta de saldo e operações de caixa (depósito e saque).

## Endpoints (`/api/v1/accounts`)

| Método | Rota                            | Descrição               | Respostas               |
| ------ | ------------------------------- | ----------------------- | ----------------------- |
| POST   | `/`                             | Abre uma conta          | 201, 400, 409           |
| GET    | `/{id}`                         | Consulta conta e saldo  | 200, 404                |
| GET    | `/?cpf=&page=&pageSize=`        | Lista contas (paginado) | 200, 400                |
| POST   | `/{id}/deposits`                | Deposita                | 200, 400, 404, 422      |
| POST   | `/{id}/withdrawals`             | Saca                    | 200, 400, 404, 409, 422 |
| GET    | `/health/live`, `/health/ready` | Liveness / readiness    | 200, 503                |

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

| Status | Quando                                                                 |
| ------ | ---------------------------------------------------------------------- |
| 400    | Entrada inválida (FluentValidation ou Value Object inválido, ex.: CPF) |
| 404    | Conta não encontrada                                                   |
| 409    | CPF já cadastrado ou conflito de concorrência (tente de novo)          |
| 422    | Regra de negócio violada (saldo insuficiente, conta inativa)           |

## Arquitetura

```
src/
├── NovaBank.Accounts.Domain          Account (agregado), Money, Cpf, AccountNumber (value objects), eventos
├── NovaBank.Accounts.Application     Commands/Queries (MediatR), validadores, behaviors, portas
├── NovaBank.Accounts.Infrastructure  EF Core + PostgreSQL, repositório, sequence, queries
└── NovaBank.Accounts.Api             Minimal APIs, ProblemDetails, OpenAPI/Scalar, health checks
tests/
├── NovaBank.Accounts.UnitTests         domínio + handlers (NSubstitute) + validadores
└── NovaBank.Accounts.IntegrationTests  API real + PostgreSQL via Testcontainers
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
