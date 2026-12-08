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

| ADR                                         | Decisão                                    |
| ------------------------------------------- | ------------------------------------------ |
| [0001](docs/adr/0001-monorepo.md)           | Monorepo                                   |
| [0002](docs/adr/0002-clean-architecture.md) | Clean Architecture + DDD tático            |
| [0003](docs/adr/0003-kafka-e-rabbitmq.md)   | Kafka para eventos, RabbitMQ para comandos |

## Stack

| Camada          | Tecnologias                                               |
| --------------- | --------------------------------------------------------- |
| Frontend        | Angular, TypeScript, Signals, NgRx SignalStore, Sass      |
| Backend         | .NET 10, ASP.NET Core, EF Core, MediatR, FluentValidation |
| Mensageria      | Apache Kafka (KRaft), RabbitMQ                            |
| Dados           | PostgreSQL, MongoDB, Redis                                |
| Segurança       | Keycloak, OAuth2/OIDC, JWT                                |
| Infra           | Docker, Kubernetes, Helm, Terraform, AWS                  |
| Observabilidade | OpenTelemetry, Prometheus, Grafana, Loki, Tempo           |
| CI/CD           | GitHub Actions                                            |

## Como rodar

### Pré-requisitos

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Node.js 22 LTS](https://nodejs.org) (Angular exige ≥ 20.19)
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
| Keycloak   | http://localhost:8080                                         | `admin` / `admin`           |
| Mailpit    | SMTP `localhost:1025` · UI http://localhost:8025              | —                           |

Outros comandos: `npm run infra:ps`, `infra:logs`, `infra:down`, `infra:reset` (apaga os volumes).

## Estrutura

```
frontend/          SPA Angular
services/          microsserviços .NET (um diretório por serviço)
building-blocks/   bibliotecas técnicas compartilhadas
serverless/        funções AWS Lambda
infra/             docker, k8s (Helm), terraform
tests/             e2e (Playwright) e carga (k6)
docs/              ADRs e diagramas
```

## Fluxo de trabalho

- **GitHub Flow:** branches curtas a partir de `main` (`feat/accounts-open-account`), PR com revisão e CI verde.
- **Conventional Commits** validados por hook: `feat(accounts): abrir conta corrente`.
- **Kanban** no GitHub Projects, com sprints semanais; issues usam os templates de história de usuário e bug.
