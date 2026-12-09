# Plano de Projeto — "NovaBank": Plataforma Bancária Digital

Projeto de portfólio feito para cobrir **todos** os requisitos obrigatórios e diferenciais da vaga de Desenvolvedor(a) Fullstack (Angular + .NET, setor bancário).

---

## 1. Análise da vaga

| Categoria                     | Tecnologias / Competências                                                                   |
| ----------------------------- | -------------------------------------------------------------------------------------------- |
| **Frontend (foco principal)** | Angular, TypeScript, JavaScript, HTML5, CSS3, Sass                                           |
| **Backend**                   | .NET / C#, APIs REST (construção e consumo)                                                  |
| **Arquitetura**               | Microsserviços, Arquitetura Orientada a Eventos (EDA), alta disponibilidade, alta volumetria |
| **Mensageria**                | RabbitMQ **e** Kafka                                                                         |
| **Dados**                     | Banco relacional **e/ou** NoSQL                                                              |
| **Infra / DevOps**            | Docker, Kubernetes, CI/CD, Git, AWS, Serverless, DevOps/SRE                                  |
| **Segurança**                 | OAuth2, JWT                                                                                  |
| **Operação**                  | Observabilidade e monitoramento                                                              |
| **Engenharia**                | SOLID, Clean Code, Design Patterns, metodologias ágeis                                       |
| **Domínio**                   | Mercado financeiro / bancário                                                                |

**Ênfase da vaga:** "forte atuação em Angular" → o frontend deve ser a vitrine do projeto (arquitetura, performance, responsividade, estado, testes), sem negligenciar o backend.

---

## 2. Visão do produto

Um **banco digital simplificado** com:

- Cadastro e login de clientes (OAuth2/OIDC)
- Abertura de conta corrente e consulta de saldo
- Transferências entre contas (estilo Pix) com idempotência e antifraude
- Extrato em tempo real
- Notificações (e-mail simulado + push em tempo real no app)
- Geração de comprovante em PDF (serverless)
- Painel administrativo (backoffice) com métricas operacionais

O domínio bancário naturalmente exige consistência, auditoria, idempotência e alta volumetria — o que justifica cada tecnologia da vaga.

---

## 3. Arquitetura alvo

```
                     ┌──────────────────────────┐
                     │  Angular SPA (S3 + CDN)  │
                     └────────────┬─────────────┘
                                  │ HTTPS + JWT
                     ┌────────────▼─────────────┐        ┌──────────────┐
                     │  API Gateway (YARP)      │◄──────►│  Keycloak    │
                     │  rate limit / auth       │        │ OAuth2/OIDC  │
                     └──┬────────┬────────┬─────┘        └──────────────┘
                        │        │        │
          ┌─────────────▼┐ ┌─────▼──────┐ ┌▼──────────────┐
          │ Accounts API │ │Transfers   │ │ Statement API │
          │ (PostgreSQL) │ │API (Postgres│ │ (MongoDB)     │
          └──────┬───────┘ │ + Outbox)  │ └───────▲───────┘
                 │         └─────┬──────┘         │
                 │               │ eventos de domínio
                 ▼               ▼                │
          ╔══════════════════════════════════════════════╗
          ║              Apache Kafka (event stream)     ║
          ╚══════════════════════════════════════════════╝
                 │               │                │
          ┌──────▼──────┐  ┌─────▼──────┐   ┌─────▼──────────┐
          │ Fraud Worker│  │ Ledger     │   │ Notification    │
          │ (Redis)     │  │ Projector  │   │ Dispatcher      │
          └─────────────┘  └────────────┘   └─────┬──────────┘
                                                  │ comandos/tarefas
                                         ╔════════▼═════════╗
                                         ║ RabbitMQ (+ DLQ) ║
                                         ╚═══╤══════════╤═══╝
                                  ┌──────────▼──┐   ┌───▼──────────────┐
                                  │ Email Worker│   │ SignalR Hub (push│
                                  └─────────────┘   │ tempo real)      │
                                                    └──────────────────┘
          AWS: Lambda (.NET) gera comprovante PDF → S3 (via SQS/EventBridge)
          Observabilidade: OpenTelemetry → Prometheus / Grafana / Loki / Tempo
```

### Por que Kafka **e** RabbitMQ?

- **Kafka** → _event streaming_ de domínio (`TransferRequested`, `TransferCompleted`, `AccountOpened`): alto throughput, retenção, _replay_, múltiplos consumidores independentes, particionamento por conta (ordenação garantida). Base da EDA.
- **RabbitMQ** → _filas de tarefas/comandos_ (envio de e-mail, push): roteamento por exchange, retry com backoff, Dead Letter Queue, consumo competitivo.

Saber justificar essa escolha é um ótimo ponto de entrevista.

---

## 4. Stack definida

| Camada          | Escolha                                                                                                                                                                                                      |
| --------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| Frontend        | Angular 22 (standalone, zoneless, Signals, OnPush padrão, control flow `@if/@for`), TypeScript strict, Sass (arquitetura 7-1 / BEM), Angular Material ou CDK + design system próprio, NgRx SignalStore, RxJS |
| Backend         | .NET 10 (LTS) / C# 14, ASP.NET Core Minimal APIs + Controllers, Clean Architecture, DDD tático, MediatR 12 (CQRS — ver ADR-0004), FluentValidation, EF Core                                                  |
| Gateway         | YARP                                                                                                                                                                                                         |
| Auth            | Keycloak (OAuth2 / OpenID Connect, PKCE), JWT Bearer                                                                                                                                                         |
| Mensageria      | Kafka (Confluent.Kafka ou MassTransit Rider), RabbitMQ (MassTransit)                                                                                                                                         |
| Dados           | PostgreSQL (contas/transferências), MongoDB (extrato — read model), Redis (cache, idempotência, antifraude)                                                                                                  |
| Resiliência     | Polly (retry, circuit breaker, timeout), Outbox/Inbox pattern                                                                                                                                                |
| Tempo real      | SignalR                                                                                                                                                                                                      |
| Testes          | xUnit v3, AwesomeAssertions, NSubstitute, Testcontainers, Pact (contrato), Vitest + Testing Library (Angular), Playwright (E2E), k6 (carga)                                                                  |
| Containers      | Docker, Docker Compose                                                                                                                                                                                       |
| Orquestração    | Kubernetes (kind/minikube local; EKS opcional), Helm                                                                                                                                                         |
| CI/CD           | GitHub Actions, GHCR/ECR, Trivy, SonarCloud                                                                                                                                                                  |
| Cloud / IaC     | AWS (Lambda, S3, CloudFront, SQS, ECR, Secrets Manager), Terraform                                                                                                                                           |
| Observabilidade | OpenTelemetry, Serilog, Prometheus, Grafana, Loki, Tempo/Jaeger                                                                                                                                              |
| Gestão          | GitHub Projects (Kanban), Issues, ADRs, Conventional Commits, Trunk-based / GitHub Flow                                                                                                                      |

---

## 5. Estrutura do repositório (monorepo)

```
novabank/
├── frontend/                      # Angular (workspace na própria pasta)
├── services/
│   ├── gateway/                     # YARP
│   ├── accounts/                    # src/{Api,Application,Domain,Infrastructure} + tests/
│   ├── transfers/
│   ├── statement/
│   ├── fraud-worker/
│   └── notifications/
├── building-blocks/                 # SharedKernel, ServiceDefaults (JWT, correlation id, headers), Testing; depois mensageria e outbox
├── serverless/
│   └── receipt-lambda/              # Lambda .NET
├── infra/
│   ├── docker/                      # docker-compose.*.yml
│   ├── k8s/helm/                    # charts
│   └── terraform/                   # AWS
├── tests/
│   ├── e2e/                         # Playwright
│   └── load/                        # k6
├── docs/
│   ├── adr/                         # Architecture Decision Records
│   └── diagrams/
└── .github/workflows/
```

---

## 6. Fases de implementação

Cada fase termina com algo **funcional e demonstrável**. Duração estimada considerando dedicação parcial (~10–15h/semana).

---

### Fase 0 — Fundação e práticas ágeis _(≈ 1 semana)_

**Objetivo:** preparar o terreno e o processo.

- Repositório Git (GitHub Flow, branch protection, PR template, Conventional Commits, Husky + commitlint)
- GitHub Projects em formato **Kanban** com épicos = fases; sprints de 1 semana (Scrum-like)
- `docs/adr/0001-monorepo.md`, `0002-clean-architecture.md`, `0003-kafka-vs-rabbitmq.md`
- `docker-compose.infra.yml` com PostgreSQL, MongoDB, Redis, Kafka (KRaft), RabbitMQ, Keycloak
- `.editorconfig`, `Directory.Build.props`, analyzers .NET, ESLint + Prettier
- README com visão, arquitetura e como rodar

**Tecnologias cobertas:** Git, Docker, Agile (Scrum/Kanban)
**Pronto quando:** `docker compose up` sobe toda a infraestrutura; board com backlog priorizado.

---

### Fase 1 — Primeiro microsserviço: Accounts API _(≈ 2 semanas)_

**Objetivo:** estabelecer o padrão de backend que todos os serviços seguirão.

- Clean Architecture (Domain / Application / Infrastructure / Api)
- DDD tático: `Account` (aggregate root), `Money` (value object), `Cpf`, domain events
- CQRS com MediatR: `OpenAccountCommand`, `GetBalanceQuery`
- EF Core + PostgreSQL, migrations, controle de concorrência otimista (`xmin`/rowversion)
- REST bem modelado: versionamento (`/api/v1`), ProblemDetails (RFC 9457), paginação, HATEOAS leve opcional
- FluentValidation, Result pattern, middleware global de exceções
- OpenAPI/Swagger (Scalar)
- Health checks (`/health/live`, `/health/ready`)
- Testes: unitários (domínio) + integração com **Testcontainers**

**Design Patterns aplicados:** Repository, Unit of Work, Mediator, Factory, Specification, Decorator (pipeline behaviors de log/validação).
**Tecnologias cobertas:** .NET/C#, REST, relacional, SOLID, Clean Code, Design Patterns
**Pronto quando:** API documentada, cobertura de domínio > 80%, roda em container.

---

### Fase 2 — Frontend Angular: fundação _(≈ 2–3 semanas)_ ⭐

**Objetivo:** demonstrar domínio forte de Angular — esta é a fase mais importante para a vaga.

- Angular 22 com **standalone components**, **Signals**, `@if/@for/@defer`, `inject()`
- Estrutura por features: `core/` (interceptors, guards, serviços singleton), `shared/` (UI kit), `features/` (accounts, transfers, statement, admin)
- **Lazy loading** por rota, `@defer` para blocos pesados, preloading strategy
- Estado: **NgRx SignalStore** (ou Signals + services), RxJS para streams
- Consumo de API REST: `HttpClient` tipado, interceptors (erro, loading, correlation-id), cliente gerado via OpenAPI (orval / ng-openapi-gen)
- **Sass**: arquitetura 7-1, design tokens em CSS custom properties, temas claro/escuro, mixins de breakpoints, BEM
- **Responsividade** mobile-first, acessibilidade (ARIA, foco, contraste — WCAG AA)
- Reactive Forms tipados, validadores customizados (CPF, valor monetário), máscaras
- Pipes customizados (moeda BRL, CPF mascarado), diretivas (ex.: `appHasRole`)
- `ChangeDetectionStrategy.OnPush` em todos os componentes; zoneless opcional
- i18n pt-BR (datas, moeda)
- Testes unitários (Vitest + Angular Testing Library); Storybook opcional para o UI kit

**Telas:** login (mock), dashboard com saldo, abertura de conta, layout shell responsivo.
**Tecnologias cobertas:** Angular, TypeScript, JavaScript, HTML5, CSS3, Sass, consumo de REST
**Pronto quando:** app consome Accounts API, Lighthouse ≥ 90 (performance/acessibilidade), testes passando.

---

### Fase 3 — Segurança: OAuth2, JWT e API Gateway _(≈ 1–2 semanas)_

**Objetivo:** autenticação/autorização de nível corporativo.

- **Keycloak** configurado como realm-as-code (export JSON): clients `novabank-web` (public + PKCE) e `novabank-api`, roles `customer` / `admin`
- Angular: `angular-auth-oidc-client` — Authorization Code Flow + PKCE, refresh token silencioso, guards funcionais, interceptor que injeta o Bearer token
- **API Gateway com YARP**: roteamento, validação de JWT centralizada, rate limiting (`System.Threading.RateLimiting`), CORS, correlation-id
- Serviços .NET: `AddJwtBearer`, políticas de autorização por role/claim, autorização por recurso (cliente só vê a própria conta)
- Headers de segurança (CSP, HSTS), proteção contra OWASP Top 10, secrets fora do código (user-secrets / env)

**Tecnologias cobertas:** OAuth2, JWT, segurança, microsserviços (gateway)
**Pronto quando:** fluxo login → token → chamada protegida funciona ponta a ponta; admin e cliente veem telas diferentes.

---

### Fase 4 — Microsserviços e mensageria (EDA) _(≈ 3–4 semanas)_

**Objetivo:** o coração do sistema distribuído.

**4.1 Transfers API + Kafka**

- `POST /transfers` com **Idempotency-Key** (Redis)
- Persistência + **Transactional Outbox** → publisher em background envia ao Kafka
- Tópicos: `transfers.requested`, `transfers.completed`, `transfers.rejected`, `accounts.events`
- Particionamento por `accountId` (ordenação), schema dos eventos versionado (JSON Schema ou Avro + Schema Registry)

**4.2 Saga de transferência (coreografia ou orquestração)**

- `Fraud Worker` consome `transfers.requested`, aplica regras (limite, velocidade de transações em Redis) → aprova/rejeita
- `Accounts` debita/credita e publica `transfers.completed`
- Compensação em caso de falha; **Inbox pattern** para consumo idempotente

**4.3 Statement Service (CQRS read side)**

- Projeta eventos do Kafka em **MongoDB** (NoSQL) — extrato otimizado para leitura
- API de extrato paginada com filtros

**4.4 Notifications + RabbitMQ**

- Dispatcher consome Kafka e publica **comandos** no RabbitMQ (MassTransit)
- Workers: e-mail (MailHog/Mailpit), push
- Retry com backoff exponencial, **Dead Letter Queue**, tela de reprocessamento no admin
- **SignalR** envia notificação em tempo real ao Angular

**4.5 Frontend**

- Fluxo de transferência (wizard multi-step, confirmação, status em tempo real via SignalR)
- Extrato com scroll virtual (`cdk-virtual-scroll`) e filtros
- Central de notificações

**Tecnologias cobertas:** Microsserviços, Kafka, RabbitMQ, EDA, NoSQL, relacional, Design Patterns (Outbox, Saga, CQRS, Observer, Strategy p/ regras antifraude)
**Pronto quando:** uma transferência atravessa todos os serviços, aparece no extrato e gera notificação; derrubar um serviço não perde mensagens.

---

### Fase 5 — Qualidade e testes _(≈ 1–2 semanas, contínua)_

- Pirâmide de testes completa:
  - Unitários (.NET xUnit / Angular Vitest)
  - Integração com Testcontainers (Postgres, Mongo, Kafka, RabbitMQ)
  - **Testes de contrato** entre serviços/eventos (Pact)
  - Testes de arquitetura (NetArchTest — garante regras da Clean Architecture)
  - **E2E com Playwright** (login → transferência → extrato)
- Análise estática: SonarCloud, quality gate, cobertura
- Mutation testing opcional (Stryker.NET / Stryker JS)

**Tecnologias cobertas:** qualidade, Clean Code, SOLID (verificável)
**Pronto quando:** quality gate verde; E2E rodando em pipeline.

---

### Fase 6 — CI/CD com GitHub Actions _(≈ 1 semana)_

- **CI** em todo PR: build, lint, testes, cobertura, SonarCloud, `paths-filter` por serviço (monorepo)
- Build de imagens Docker multi-stage (imagens _chiseled_/distroless para .NET), scan com **Trivy**
- Push para GHCR (e/ou AWS ECR)
- **CD**: deploy automático em ambiente `dev` (cluster K8s) após merge na `main`; `prod` com aprovação manual (environments)
- Versionamento semântico automático (release-please), CHANGELOG
- Dependabot / Renovate

**Tecnologias cobertas:** CI/CD, Docker, Git, DevOps
**Pronto quando:** merge na `main` → imagem publicada → deploy automático.

---

### Fase 7 — Kubernetes _(≈ 2 semanas)_

- Cluster local com **kind** (ou minikube); EKS opcional na fase 9
- **Helm charts** por serviço + umbrella chart
- Deployments, Services, Ingress (NGINX), ConfigMaps, Secrets (External Secrets/Sealed Secrets)
- **Liveness/readiness/startup probes** usando os health checks
- Requests/limits, **HPA** (autoscaling por CPU e por lag do Kafka via KEDA), PodDisruptionBudget
- Rolling update / estratégia blue-green ou canary (Argo Rollouts opcional)
- GitOps opcional com **Argo CD**

**Tecnologias cobertas:** Kubernetes, alta disponibilidade, DevOps
**Pronto quando:** sistema completo roda no cluster; matar um pod não derruba o serviço.

---

### Fase 8 — Observabilidade e monitoramento _(≈ 1–2 semanas)_

- **OpenTelemetry** em todos os serviços .NET (traces, métricas, logs) e no Angular (web tracing)
- Propagação de contexto pelos headers HTTP **e** pelas mensagens Kafka/RabbitMQ (trace distribuído de ponta a ponta)
- Logs estruturados com **Serilog** → Loki
- Métricas → **Prometheus**; traces → **Tempo/Jaeger**; dashboards no **Grafana**
- Métricas de negócio: transferências/min, taxa de rejeição antifraude, lag de consumidores, tamanho da DLQ
- Alertas (Alertmanager) e dashboards RED/USE versionados como código

**Tecnologias cobertas:** observabilidade, monitoramento, SRE
**Pronto quando:** é possível seguir uma transferência do clique no Angular até o e-mail enviado em um único trace.

---

### Fase 9 — AWS e Serverless _(≈ 2 semanas)_

- **Terraform** para toda a infraestrutura AWS (state remoto em S3 + lock)
- **Lambda em .NET** (Native AOT) para gerar comprovante PDF:
  `transfers.completed` → bridge → **SQS** → Lambda → PDF no **S3** → URL pré-assinada
- Frontend Angular hospedado em **S3 + CloudFront**
- **ECR** para imagens; **Secrets Manager** para credenciais
- API Gateway (AWS) + Lambda para um endpoint público leve (ex.: cotação de câmbio com cache)
- Opcional (atenção a custos): **EKS** ou ECS Fargate, Amazon MSK / Amazon MQ, RDS, DocumentDB
- Pipeline com autenticação **OIDC GitHub → AWS** (sem chaves fixas)

> 💡 Mantenha o núcleo em K8s local e use na AWS apenas os serviços dentro do free tier (Lambda, S3, SQS, CloudFront) para controlar custos. Documente no README como seria o deploy completo em EKS.

**Tecnologias cobertas:** AWS, Serverless, IaC, DevOps
**Pronto quando:** comprovante PDF gerado via Lambda e baixado pelo Angular.

---

### Fase 10 — Alta volumetria, resiliência e SRE _(≈ 1–2 semanas)_

- **Testes de carga com k6** (ex.: 1.000 transferências/s), relatório antes/depois das otimizações
- Otimizações: cache Redis, índices, `AsNoTracking`, compiled queries, batching de consumo Kafka, aumento de partições/consumers
- **Polly**: retry, circuit breaker, timeout, bulkhead nas chamadas síncronas
- Rate limiting e backpressure
- Definição de **SLIs/SLOs** (ex.: p99 de transferência < 300 ms, disponibilidade 99,9%) e _error budget_ no Grafana
- **Chaos engineering** leve (Chaos Mesh ou matar pods/brokers) validando recuperação
- Runbooks e postmortem simulado em `docs/`

**Tecnologias cobertas:** alta disponibilidade, alta volumetria, SRE, performance
**Pronto quando:** relatório de carga publicado no README com métricas e SLOs atingidos.

---

## 7. Matriz de cobertura (vaga × fase)

| Requisito da vaga                        | F0  | F1  | F2  | F3  | F4  | F5  | F6  | F7  | F8  | F9  | F10 |
| ---------------------------------------- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Angular / TS / JS / HTML5 / CSS3 / Sass  |     |     | ✅  | ✅  | ✅  | ✅  |     |     | ✅  | ✅  |     |
| .NET / C#                                |     | ✅  |     | ✅  | ✅  | ✅  |     |     | ✅  | ✅  | ✅  |
| APIs REST (construção e consumo)         |     | ✅  | ✅  | ✅  | ✅  |     |     |     |     | ✅  |     |
| Microsserviços                           |     | ✅  |     | ✅  | ✅  |     |     | ✅  |     |     |     |
| RabbitMQ                                 | ✅  |     |     |     | ✅  | ✅  |     | ✅  | ✅  |     |     |
| Kafka                                    | ✅  |     |     |     | ✅  | ✅  |     | ✅  | ✅  | ✅  | ✅  |
| CI/CD                                    |     |     |     |     |     | ✅  | ✅  | ✅  |     | ✅  |     |
| Docker                                   | ✅  | ✅  |     |     |     |     | ✅  | ✅  |     |     |     |
| Kubernetes                               |     |     |     |     |     |     |     | ✅  | ✅  |     | ✅  |
| Git                                      | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  |
| Relacional / NoSQL                       | ✅  | ✅  |     |     | ✅  | ✅  |     |     |     |     | ✅  |
| SOLID / Clean Code / Design Patterns     |     | ✅  | ✅  |     | ✅  | ✅  |     |     |     |     |     |
| Ágil (Scrum / Kanban)                    | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  | ✅  |
| _Dif._ AWS                               |     |     |     |     |     |     | ✅  |     |     | ✅  |     |
| _Dif._ Mercado financeiro                | ✅  | ✅  | ✅  | ✅  | ✅  |     |     |     |     | ✅  | ✅  |
| _Dif._ EDA                               |     |     |     |     | ✅  |     |     |     | ✅  | ✅  |     |
| _Dif._ Observabilidade                   |     | ✅  |     |     |     |     |     |     | ✅  |     | ✅  |
| _Dif._ OAuth2 / JWT                      |     |     |     | ✅  |     |     |     |     |     |     |     |
| _Dif._ Serverless                        |     |     |     |     |     |     |     |     |     | ✅  |     |
| _Dif._ DevOps / SRE                      |     |     |     |     |     |     | ✅  | ✅  | ✅  | ✅  | ✅  |
| _Dif._ Alta disponibilidade / volumetria |     |     |     |     | ✅  |     |     | ✅  |     |     | ✅  |

---

## 8. Cronograma resumido

| Fase                            | Duração            | Acumulado |
| ------------------------------- | ------------------ | --------- |
| 0 — Fundação                    | 1 sem              | 1         |
| 1 — Accounts API                | 2 sem              | 3         |
| 2 — Angular base ⭐             | 2–3 sem            | 6         |
| 3 — Segurança                   | 1–2 sem            | 8         |
| 4 — Microsserviços + mensageria | 3–4 sem            | 12        |
| 5 — Qualidade                   | 1–2 sem (contínua) | 13        |
| 6 — CI/CD                       | 1 sem              | 14        |
| 7 — Kubernetes                  | 2 sem              | 16        |
| 8 — Observabilidade             | 1–2 sem            | 18        |
| 9 — AWS / Serverless            | 2 sem              | 20        |
| 10 — Volumetria / SRE           | 1–2 sem            | ~22       |

**Atalho para entrevista em breve (MVP de ~6 semanas):** Fases 0 → 1 → 2 → 3 → versão reduzida da 4 (Transfers + Kafka + Notificação via RabbitMQ) → CI básico da 6 com Docker Compose. Isso já cobre todos os **requisitos obrigatórios** exceto Kubernetes, que pode entrar como manifests simples logo em seguida.

---

## 9. Como apresentar o projeto

- README com GIF da aplicação, diagrama de arquitetura, decisões (ADRs) e "como rodar em 1 comando"
- Seção "Trade-offs" (ex.: por que coreografia vs. orquestração, por que Mongo para extrato)
- Screenshot do trace distribuído e do dashboard Grafana
- Relatório do k6
- Link para o board Kanban público mostrando a evolução por sprints
