# Teste de mutação

O Stryker altera o código de propósito (cada alteração é um **mutante**) e roda os testes. Se algum teste falha, o mutante morreu. Se todos passam, ele sobreviveu, e existe uma linha que os testes executam sem conferir o resultado. Decisões em [ADR 0014](../../docs/adr/0014-teste-de-mutacao.md).

| Alvo (config)           | O que é mutado                                      | Testes usados                                |
| ----------------------- | --------------------------------------------------- | -------------------------------------------- |
| `accounts-domain.json`  | `NovaBank.Accounts.Domain`                          | `NovaBank.Accounts.UnitTests`                |
| `transfers-domain.json` | `NovaBank.Transfers.Domain`                         | `NovaBank.Transfers.UnitTests`               |
| `fraud-rules.json`      | `Rules/FraudRules.cs` do Fraud Worker               | `FraudRulesTests` (sem os de integração)     |
| front                   | `shared/utils`, `shared/validators`, `shared/pipes` | specs puros, via `vitest.mutation.config.ts` |

## Rodar

```bash
dotnet tool restore          # uma vez: instala o Stryker.NET (dotnet-tools.json)
npm run mutation:dotnet      # os alvos .NET (ou: npm run mutation:dotnet -- fraud)
npm run mutation:web         # o front
```

Os relatórios HTML ficam em `StrykerOutput/<alvo>/reports/` (.NET) e `frontend/reports/mutation/` (front). Abaixo de **90%**, o comando falha.

## Um mutante sobreviveu: e agora?

```bash
node tests/mutation/survivors.mjs StrykerOutput/<alvo>/reports/mutation-report.json
```

Para cada um, a pergunta é: **que comportamento esta linha garante e que teste mostraria a diferença?**

1. **Falta um teste** (o caso mais comum): escreva o teste que falharia com o mutante. Exemplo: `&&` virando `||` na comparação da Idempotency-Key sobrevivia porque nenhum caso mudava só a conta de origem.
2. **O código é morto:** remova o código. Exemplo: o `includes('*')` do `CpfPipe`.
3. **O mutante é equivalente** (o programa se comporta igual): marque-o na linha, com o motivo:
   ```csharp
   // Stryker disable once Arithmetic : soma 48 x 44 ao total, e 44 é múltiplo de 11
   ```
   ```ts
   // Stryker disable next-line Regex
   ```
   Nunca desligue um mutador no config inteiro: isso esconde também os casos que não são equivalentes.
