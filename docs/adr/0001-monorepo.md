# ADR-0001: Monorepo para frontend, serviços e infraestrutura

- **Status:** Aceito
- **Data:** 2026-12-07

## Contexto

O NovaBank é composto por um SPA Angular, vários microsserviços .NET, uma função serverless e código de infraestrutura (Docker, Helm, Terraform). O projeto é desenvolvido por um time pequeno, e mudanças frequentemente atravessam várias partes (ex.: novo evento Kafka altera produtor, consumidor e frontend).

## Decisão

Manter tudo em um **único repositório Git**, com uma pasta por contexto (`frontend/`, `services/<nome>/`, `serverless/`, `infra/`, `docs/`).

- Uma solução .NET (`NovaBank.slnx`) com configurações comuns em `Directory.Build.props`.
- Versões NuGet centralizadas em `Directory.Packages.props` (Central Package Management).
- Pipelines de CI usam filtros por caminho para buildar/deployar apenas o que mudou.
- Cada serviço continua **independentemente deployável** (imagem e chart próprios); nenhum serviço referencia o projeto de outro — apenas `building-blocks/` (código técnico) e contratos de eventos.

## Alternativas consideradas

- **Polyrepo (um repositório por serviço)** — isolamento total e permissões granulares, porém alto custo de coordenação, versionamento de contratos e duplicação de pipelines para um time pequeno.

## Consequências

- ✅ Mudanças atômicas entre serviços, refatorações fáceis e visibilidade total.
- ✅ Padrões (lint, analyzers, build) aplicados uniformemente.
- ⚠️ Risco de acoplamento indevido entre serviços — mitigado por testes de arquitetura (Fase 5) e pela regra de não referenciar projetos de outros serviços.
- ⚠️ CI precisa ser seletiva para não ficar lenta.
