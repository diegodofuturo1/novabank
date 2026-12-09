# ADR-0004: Bibliotecas que mudaram para licença comercial

- **Status:** Aceito
- **Data:** 2026-12-08

## Contexto

Entre 2025 e 2026, várias bibliotecas populares do ecossistema .NET deixaram de ser totalmente gratuitas nas versões novas:

| Biblioteca       | Última versão livre   | Situação nas versões novas                                       |
| ---------------- | --------------------- | ---------------------------------------------------------------- |
| MediatR          | 12.5.0 (Apache-2.0)   | 13+ exige licença comercial (gratuita só para pequenas empresas) |
| AutoMapper       | 14.x (MIT)            | 15+ exige licença comercial                                      |
| FluentAssertions | 7.x (Apache-2.0)      | 8+ exige licença comercial para uso comercial                    |
| MassTransit      | 8.x (Apache-2.0)      | 9+ comercial                                                     |
| JsonSchema.Net   | versões antigas (MIT) | versões novas sob OSMF EULA (comercial)                          |

Num banco, usar uma biblioteca fora dos termos da licença é risco jurídico. O NovaBank precisa ser um exemplo realista.

## Decisão

- **MediatR:** fixado em **12.5.0** via `Directory.Packages.props`. A API que usamos (`IRequest`, `IPipelineBehavior`) é estável e simples; se um dia precisarmos sair, a troca fica isolada nas interfaces `ICommand`/`IQuery` da Application.
- **AutoMapper:** **não usamos.** O mapeamento é manual (`AccountResponse.From(account)`): explícito, rápido e verificado pelo compilador.
- **FluentAssertions → AwesomeAssertions:** fork comunitário Apache-2.0 com a mesma API (`.Should()`).
- **MassTransit (Fase 4):** avaliar no início da fase. Opções: v8 (livre, suporte até o fim de 2026), Wolverine, ou o cliente RabbitMQ oficial direto.
  - _Atualização (Fase 4.1):_ o Outbox do Kafka foi implementado à mão (ADR-0007), sem MassTransit.
  - _Atualização (Fase 4.4):_ RabbitMQ com o cliente oficial **RabbitMQ.Client 7** (ADR-0010). O MassTransit 8 perde o suporte no fim de 2026.
- **JsonSchema.Net → NJsonSchema (MIT):** usado só nos testes de contrato dos eventos (ADR-0007).

## Alternativas consideradas

- **Pagar as licenças** — inviável para um projeto de portfólio.
- **Escrever um mediator próprio** — é pouco código, mas não agrega nada ao aprendizado neste momento.
- **Mediator (martinothamar)**, gerado por source generator e com licença MIT — boa alternativa, com mais desempenho. Fica registrada caso o MediatR 12 se torne um problema.

## Consequências

- ✅ Nenhuma dependência com licença restritiva.
- ⚠️ O MediatR 12.5.0 não recebe novas funcionalidades. Correções de segurança precisam ser monitoradas (Dependabot na Fase 6 vai sugerir o 13+; essas sugestões devem ser ignoradas).
- 💡 Ponto de entrevista: sempre verificar a licença de dependências (aba _License_ no nuget.org) antes de adotá-las.
