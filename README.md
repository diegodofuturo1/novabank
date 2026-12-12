# NovaBank

Plataforma bancária digital construída com **Angular** e **.NET** sobre uma arquitetura de **microsserviços orientada a eventos**, usando **Kafka**, **RabbitMQ**, **Docker**, **Kubernetes** e **AWS**.

> Projeto de portfólio em evolução. Plano completo e roadmap: [PLANO-PROJETO.md](PLANO-PROJETO.md).

## Funcionalidades (alvo)

- Login com OAuth2 / OpenID Connect (Keycloak)
- Abertura de conta e consulta de saldo
- Transferências entre contas com idempotência e antifraude
- Extrato em tempo real e notificações (e-mail + push via SignalR)
- Comprovante em PDF gerado por função serverless (AWS Lambda)
- Backoffice com métricas operacionais

## Arquitetura

```
Angular SPA ──► API Gateway (YARP) ──► Accounts · Transfers · Statement
                     │                         │
                  Keycloak                  Kafka (eventos de domínio)
                                               │
                         Fraud · Ledger projector · Notification dispatcher
                                                        │
                                              RabbitMQ (comandos) ──► Email / Push
```

Decisões arquiteturais documentadas em [docs/adr](docs/adr):

| ADR                                                      | Decisão                                              |
| -------------------------------------------------------- | ---------------------------------------------------- |
| [0001](docs/adr/0001-monorepo.md)                        | Monorepo                                             |
| [0002](docs/adr/0002-clean-architecture.md)              | Clean Architecture + DDD tático                      |
| [0003](docs/adr/0003-kafka-e-rabbitmq.md)                | Kafka para eventos, RabbitMQ para comandos           |
| [0004](docs/adr/0004-licencas-de-bibliotecas.md)         | Bibliotecas que mudaram para licença comercial       |
| [0005](docs/adr/0005-frontend-estado-e-contrato.md)      | Frontend: SignalStore e contrato tipado via OpenAPI  |
| [0006](docs/adr/0006-seguranca-oauth2-gateway.md)        | Segurança: Keycloak, JWT em duas camadas e YARP      |
| [0007](docs/adr/0007-outbox-idempotencia-e-contratos.md) | Outbox, Idempotency-Key e contratos de eventos       |
| [0008](docs/adr/0008-saga-de-transferencia.md)           | Saga por coreografia, Inbox e dead letter            |
| [0009](docs/adr/0009-extrato-cqrs-mongodb.md)            | Extrato: read model CQRS em MongoDB                  |
| [0010](docs/adr/0010-notificacoes-rabbitmq-signalr.md)   | Notificações: RabbitMQ, retry com TTL, DLQ, SignalR  |
| [0011](docs/adr/0011-testes-de-arquitetura.md)           | Testes de arquitetura com NetArchTest                |
| [0012](docs/adr/0012-testes-de-contrato-pact.md)         | Testes de contrato: Pact (HTTP) e exemplos de schema |
| [0013](docs/adr/0013-testes-e2e-playwright.md)           | Testes E2E com Playwright contra a stack inteira     |
| [0014](docs/adr/0014-teste-de-mutacao.md)                | Teste de mutação nas regras de negócio (Stryker)     |
| [0015](docs/adr/0015-sonarcloud-quality-gate.md)         | Análise estática e quality gate no SonarCloud        |

## Status

| Fase | Entrega                                                                                                                                | Status |
| ---- | -------------------------------------------------------------------------------------------------------------------------------------- | ------ |
| 0    | Fundação: monorepo, infraestrutura Docker, padrões                                                                                     | ✅     |
| 1    | [Accounts API](services/accounts): Clean Architecture, DDD, CQRS, EF Core + PostgreSQL                                                 | ✅     |
| 2    | [Frontend Angular](frontend): Signals, SignalStore, Sass 7-1, a11y, Vitest                                                             | ✅     |
| 3    | Segurança: [Keycloak](infra/k8s/helm/novabank/files/keycloak) (OAuth2 + PKCE), JWT, [Gateway YARP](services/gateway)                   | ✅     |
| 4    | Microsserviços e mensageria: Transfers, Kafka, Saga, RabbitMQ                                                                          | ✅     |
| 4.1  | [Transfers API](services/transfers): Transactional Outbox → Kafka, Idempotency-Key (Redis + banco)                                     | ✅     |
| 4.2  | Saga de transferência: [Fraud Worker](services/fraud), débito/crédito na Accounts, Inbox, dead letter                                  | ✅     |
| 4.3  | [Statement API](services/statement): extrato projetado em MongoDB (CQRS), paginação por cursor                                         | ✅     |
| 4.4  | [Notifications](services/notifications): Kafka → RabbitMQ, e-mail, push SignalR, retry e DLQ                                           | ✅     |
| 4.5  | [Telas](frontend): transferência em passos com status ao vivo, extrato com scroll virtual, notificações                                | ✅     |
| 5    | Qualidade e testes: arquitetura, contrato, E2E, quality gate                                                                           | ✅     |
| 5.1  | [Testes de arquitetura](tests/architecture): Clean Architecture, convenções e fronteiras entre serviços (NetArchTest)                  | ✅     |
| 5.2  | [Testes de contrato](docs/adr/0012-testes-de-contrato-pact.md): Pact entre o front e as 4 APIs, eventos lidos como o consumidor lê     | ✅     |
| 5.3  | [Testes E2E](tests/e2e): Playwright com login no Keycloak, transferência concluída e recusada, extrato e notificação                   | ✅     |
| 5.4  | [SonarCloud](docs/sonarcloud.md): análise estática e quality gate no código novo, cobertura de unitários + integração                  | ✅     |
| 5.5  | [Teste de mutação](tests/mutation): Stryker.NET nos Domains e no antifraude, Stryker JS nas regras puras do front, mínimo de 90%       | ✅     |
| 6    | CI/CD: imagens publicadas, CI por serviço, versionamento automático (o deploy entra na Fase 7)                                         | ✅     |
| 6.1  | [Imagens Docker](docs/adr/0016-imagens-docker-e-registro.md): 7 imagens, scan com Trivy, publicação no GHCR                            | ✅     |
| 6.2  | [CI por serviço](docs/adr/0017-ci-por-servico.md): paths-filter, matriz só com os serviços alterados, check de resumo                  | ✅     |
| 6.3  | [Dependências e releases](docs/adr/0018-dependencias-e-releases.md): Dependabot, imagens base por digest, release-please com CHANGELOG | ✅     |
| 7    | Kubernetes: o sistema no cluster, alta disponibilidade e deploy contínuo                                                               | 🚧     |
| 7.1  | [Helm e kind](infra/k8s): chart genérico + umbrella, Ingress (Traefik), ConfigMaps/Secrets, sondas, E2E no cluster no CI               | ✅     |

Roadmap completo em [PLANO-PROJETO.md](PLANO-PROJETO.md) e no [board do projeto](https://github.com/users/diegodofuturo1/projects/1).

## Stack

| Camada          | Tecnologias                                                     |
| --------------- | --------------------------------------------------------------- |
| Frontend        | Angular 22, TypeScript, Signals, NgRx SignalStore, Sass, Vitest |
| Backend         | .NET 10, ASP.NET Core, EF Core, MediatR, FluentValidation       |
| Mensageria      | Apache Kafka (KRaft), RabbitMQ                                  |
| Dados           | PostgreSQL, MongoDB, Redis                                      |
| Segurança       | Keycloak, OAuth2/OIDC, JWT                                      |
| Infra           | Docker, Kubernetes, Helm, Terraform, AWS                        |
| Observabilidade | OpenTelemetry, Prometheus, Grafana, Loki, Tempo                 |
| CI/CD           | GitHub Actions                                                  |

## Como rodar

### Pré-requisitos

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Node.js 24 LTS](https://nodejs.org) (Angular 22 exige ^22.22, ^24.15 ou ≥ 26)
- [Docker Desktop](https://www.docker.com/products/docker-desktop)

### 1. Instalar ferramentas do repositório

```bash
npm install          # instala Husky (git hooks), commitlint e Prettier
```

### 2. Subir a infraestrutura local

```bash
cp infra/docker/.env.example infra/docker/.env
npm run infra:up
```

| Serviço    | Endereço                                                      | Credenciais (dev)           |
| ---------- | ------------------------------------------------------------- | --------------------------- |
| PostgreSQL | `localhost:5432` (bancos `accounts`, `transfers`, `keycloak`) | `novabank` / `novabank_dev` |
| MongoDB    | `localhost:27017`                                             | `novabank` / `novabank_dev` |
| Redis      | `localhost:6379`                                              | senha `novabank_dev`        |
| Kafka      | `localhost:9092`                                              | —                           |
| Kafka UI   | http://localhost:8085                                         | —                           |
| RabbitMQ   | `localhost:5672` · UI http://localhost:15672                  | `novabank` / `novabank_dev` |
| Keycloak   | http://localhost:8080 (realm `novabank`)                      | `admin` / `admin`           |
| Mailpit    | SMTP `localhost:1025` · UI http://localhost:8025              | —                           |

Outros comandos: `npm run infra:ps`, `infra:logs`, `infra:down`, `infra:reset` (apaga os volumes).

### 3. Rodar as APIs, o Fraud Worker e o Gateway

Em seis terminais:

```bash
dotnet run --project services/accounts/src/NovaBank.Accounts.Api   # http://localhost:5101
dotnet run --project services/transfers/src/NovaBank.Transfers.Api # http://localhost:5102
dotnet run --project services/fraud/src/NovaBank.Fraud.Worker      # sem HTTP (consome o Kafka)
dotnet run --project services/statement/src/NovaBank.Statement.Api # http://localhost:5103
dotnet run --project services/notifications/src/NovaBank.Notifications.Api # http://localhost:5104
dotnet run --project services/gateway/src/NovaBank.Gateway          # http://localhost:5100
```

- O frontend fala só com o **gateway** (5100), que valida o token e encaminha para a Accounts API (`/api/v1/accounts`), a Transfers API (`/api/v1/transfers`), a Statement API (`/api/v1/statements`) ou a Notifications API (`/api/v1/notifications` e o hub `/hubs/notifications`).
- Documentação interativa (Scalar): http://localhost:5101/scalar. Use o botão **Authorize** para entrar no Keycloak e testar as rotas protegidas.
- As migrations são aplicadas automaticamente em desenvolvimento.
- Exemplos de requisição: [accounts.http](services/accounts/src/NovaBank.Accounts.Api/accounts.http), [transfers.http](services/transfers/src/NovaBank.Transfers.Api/transfers.http), [statement.http](services/statement/src/NovaBank.Statement.Api/statement.http) e [notifications.http](services/notifications/src/NovaBank.Notifications.Api/notifications.http)
- Os eventos da saga (`transfers.requested` → `approved` → `completed`/`rejected`) aparecem no Kafka UI: http://localhost:8085
- Os comandos de notificação aparecem no RabbitMQ (http://localhost:15672) e os e-mails no Mailpit (http://localhost:8025)
- Rodar em container: `npm run apps:up` (e `npm run apps:down` para remover)

Usuários de teste do Keycloak (senha `Senha@123`):

| Usuário | Papéis          | CPF            |
| ------- | --------------- | -------------- |
| `ana`   | customer        | 529.982.247-25 |
| `bruno` | customer        | 111.444.777-35 |
| `carla` | customer, admin | 390.533.447-05 |

### 4. Rodar o frontend

```bash
cd frontend && npm install && npm start
```

- App: http://localhost:4200. **Entrar** leva à página de login do Keycloak; use um dos usuários acima (`carla` vê o backoffice).
- O `ng serve` encaminha `/api` para o gateway (`proxy.conf.json`), então gateway e Accounts API precisam estar rodando.
- Detalhes em [frontend/README.md](frontend/README.md).

### 5. Testes

```bash
dotnet test NovaBank.slnx    # unitários + integração + gateway (Testcontainers sobe PostgreSQL, Redis e Kafka descartáveis; requer Docker)
npm run web:test             # frontend: Vitest com cobertura
```

E2E (Playwright) com a stack no ar (`npm run apps:up`): veja [tests/e2e](tests/e2e/README.md).

Teste de mutação das regras de negócio (`npm run mutation:dotnet` e `npm run mutation:web`): veja [tests/mutation](tests/mutation/README.md).

Análise estática e quality gate: workflow `sonar` no SonarCloud, veja [docs/sonarcloud.md](docs/sonarcloud.md).

Para criar uma migration nova:

```bash
dotnet tool restore
dotnet ef migrations add NomeDaMigration -p services/accounts/src/NovaBank.Accounts.Infrastructure -s services/accounts/src/NovaBank.Accounts.Api -o Persistence/Migrations
```

### 6. Tudo no Kubernetes (opcional)

O sistema inteiro num cluster local (kind), instalado pelo Helm chart. Requer Docker, kind e helm.

```bash
npm run k8s:up       # http://novabank.localhost
npm run k8s:down
```

Detalhes em [infra/k8s](infra/k8s/README.md).

## Estrutura

```
frontend/          SPA Angular
services/          microsserviços .NET (um diretório por serviço)
building-blocks/   bibliotecas técnicas compartilhadas
serverless/        funções AWS Lambda
infra/             docker, k8s (Helm), terraform
tests/             arquitetura, e2e (Playwright), mutação (Stryker) e carga (k6)
docs/              ADRs e diagramas
```

## Fluxo de trabalho

- **GitHub Flow:** branches curtas a partir de `main` (`feat/accounts-open-account`), PR com revisão e CI verde.
- **Conventional Commits** validados por hook: `feat(accounts): abrir conta corrente`.
- **Kanban** no GitHub Projects, com sprints semanais; issues usam os templates de história de usuário e bug.
