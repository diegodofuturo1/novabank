# Testes de arquitetura

As regras de arquitetura do NovaBank escritas como testes ([ADR-0011](../../docs/adr/0011-testes-de-arquitetura.md)). Rodam com os demais (`dotnet test NovaBank.slnx`), em menos de 1 s e sem Docker:

```bash
dotnet test tests/architecture/NovaBank.ArchitectureTests
```

| Arquivo                         | O que garante                                                                                              |
| ------------------------------- | ---------------------------------------------------------------------------------------------------------- |
| `CleanArchitectureTests.cs`     | A Regra da Dependência em Accounts e Transfers (as setas apontam para o Domain)                            |
| `ConventionsTests.cs`           | Sem setter público no Domain, classes `sealed`, handlers e validadores no lugar certo, adapters `internal` |
| `ServiceBoundaryTests.cs`       | Serviços não referenciam outros serviços; building blocks independentes                                    |
| `SingleProjectServicesTests.cs` | Fronteiras por namespace em Statement, Notifications e Fraud                                               |
| `RulesSanityTests.cs`           | As regras falham onde devem falhar (senão poderiam estar olhando o lugar errado)                           |
| `Architecture.cs`               | Catálogo dos assemblies (por tipos âncora) e helpers                                                       |

Quando uma regra falha, a mensagem lista os tipos que a quebraram. Exemplo:

```
Accounts: adapters devem ser internal, but found {"NovaBank.Accounts.Infrastructure.Persistence.Queries.AccountQueries"}
```

**Serviço novo?** Adicione-o em `Architecture.cs` (`ServiceAssemblies` e, se for em camadas, `LayeredServices`).
