# ADR-0011: Testes de arquitetura com NetArchTest

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

As regras de arquitetura do NovaBank estão escritas nos ADRs (0002 Clean Architecture, 0003 mensageria, 0009 e 0010 serviços de projeto único) e nos code reviews. Isso funciona enquanto todos lembram delas. Com seis serviços e cinco building blocks, uma referência errada passa despercebida, por exemplo:

- um `using Microsoft.EntityFrameworkCore` num caso de uso;
- um serviço referenciando o assembly de outro;
- um adapter público instanciado fora da injeção de dependência.

O compilador só impede referências entre **projetos** que não existem. Ele não vê o uso de **tipos** e bibliotecas dentro de um projeto, nem as fronteiras por namespace dos serviços de projeto único.

## Decisão

Um projeto de testes, `tests/architecture/NovaBank.ArchitectureTests`, roda com os demais testes (`dotnet test NovaBank.slnx`, inclusive no CI) e transforma as regras em testes:

| Grupo                     | Regras                                                                                                                                                                                                              |
| ------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Clean Architecture        | Domain não conhece outras camadas nem frameworks; Application não conhece Infrastructure, Api, EF Core, Kafka, Redis, MongoDB, RabbitMQ ou ASP.NET; Infrastructure não conhece a Api; endpoints não acessam o banco |
| Convenções                | Domain sem setter público; classes concretas de Domain e Application `sealed`; handlers só na Application; validadores terminam em `Validator`; adapters da Infrastructure `internal`                               |
| Fronteiras de serviço     | Nenhum serviço referencia outro; building blocks não conhecem serviços; `Contracts` e `SharedKernel` só dependem da BCL                                                                                             |
| Serviços de projeto único | Regras de antifraude não conhecem Redis; o `Domain` da Notifications não conhece persistência nem entrega; no Statement só a `Projection` fala com o MongoDB                                                        |

- **Biblioteca:** `NetArchTest.eNhancedEdition`, o fork mantido do NetArchTest (o original está parado desde 2021). A API é a mesma e é MIT. As regras de assembly (quem referencia quem) usam reflexão pura.
- **Tipos âncora:** cada assembly é localizado por um tipo (`typeof(Account).Assembly`). Se o tipo mudar de lugar, o teste não compila, em vez de passar olhando para o assembly errado.
- **Regra que não testa nada falha:** `ShouldPass` exige que a seleção tenha tipos, e `RulesSanityTests` aplica as regras onde elas **têm** que falhar (por exemplo, EF Core na Infrastructure). Isso pega namespaces digitados errado.
- **Exceções explícitas, no próprio teste:**
  - `IExceptionHandler` é a convenção do ASP.NET, então o `GlobalExceptionHandler` fica na Api.
  - O `DbContext` é público porque o `dotnet ef` e o health check o usam.
  - Código gerado (atributo `CompilerGenerated`, migrations) fica fora.

## Consequências

- Na primeira execução, a regra de adapters `internal` encontrou o `RedisIdempotencyStore` público por descuido. Ele foi corrigido.
- Validado por mutação manual: um setter público no `Account` e um `AccountQueries` público fazem as regras certas falharem, com o nome do tipo na mensagem.
- Os testes rodam em menos de 1 s e não precisam de Docker.
- Uma regra nova vale para todos os serviços listados em `Architecture.cs`. Serviço novo precisa ser adicionado ali, e o teste de fronteiras ajuda a lembrar.

## Alternativas consideradas

- **ArchUnitNET:** mais expressivo (regras sobre camadas declaradas, diagramas PlantUML), mas a API é mais verbosa e o plano do projeto cita o NetArchTest. As duas cobrem o que precisamos.
- **Só project references e code review:** não pegam o uso de tipos nem as fronteiras por namespace.
- **Analyzers Roslyn customizados:** feedback no editor, mas muito mais código para manter.
