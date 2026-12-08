# ADR-0002: Clean Architecture + DDD tático nos microsserviços .NET

- **Status:** Aceito
- **Data:** 2026-12-07

## Contexto

Os serviços concentram regras de negócio bancárias (saldo, limites, transferências) que precisam ser corretas, testáveis e independentes de banco de dados, broker ou framework web. Também queremos um padrão único para que qualquer pessoa navegue em qualquer serviço.

## Decisão

Cada microsserviço segue **Clean Architecture** em quatro projetos:

```
services/<nome>/
├── src/
│   ├── NovaBank.<Nome>.Domain          # entidades, value objects, eventos de domínio — sem dependências
│   ├── NovaBank.<Nome>.Application     # casos de uso (CQRS com MediatR), portas (interfaces), validação
│   ├── NovaBank.<Nome>.Infrastructure  # EF Core, Kafka, RabbitMQ, Redis — implementa as portas
│   └── NovaBank.<Nome>.Api             # endpoints REST, composição (DI), middlewares
└── tests/
    ├── NovaBank.<Nome>.UnitTests
    └── NovaBank.<Nome>.IntegrationTests
```

Regra de dependência: `Api → Application → Domain` e `Infrastructure → Application`. O domínio não conhece nada externo.

No domínio usamos **DDD tático**: agregados com invariantes protegidas, value objects imutáveis (`Money`, `Cpf`), eventos de domínio e o padrão Result para falhas de negócio esperadas (exceções só para o inesperado).

## Alternativas consideradas

- **Arquitetura em camadas tradicional (N-tier)** — mais simples, mas tende a acoplar regra de negócio ao EF Core.
- **Vertical Slice Architecture** — ótima para serviços CRUD-heavy; pode ser adotada _dentro_ da camada Application (uma pasta por feature) sem conflitar com esta decisão.

## Consequências

- ✅ Domínio 100% testável por testes unitários rápidos.
- ✅ Troca de infraestrutura (ex.: Postgres → outro banco) isolada.
- ⚠️ Mais projetos e mapeamentos — aceito em troca de clareza; serviços triviais podem usar uma versão reduzida justificada em ADR.
- Regras de dependência serão verificadas automaticamente com NetArchTest (Fase 5).
