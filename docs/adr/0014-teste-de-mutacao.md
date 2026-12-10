# ADR-0014: Teste de mutação nas regras de negócio (Stryker.NET e Stryker JS)

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

Cobertura de código diz quais linhas os testes **executam**, não quais eles **conferem**. Um teste que chama `isValidCpf("111.111.111-11")` e não olha o resultado cobre a função inteira e não protege nada.

O teste de mutação mede a outra coisa:

1. A ferramenta altera o código de propósito. Cada alteração é um **mutante**: troca `>` por `>=`, apaga uma chamada, inverte uma condição, esvazia uma string.
2. Ela roda os testes para cada mutante.
3. O resultado:
   - se algum teste falha, o mutante **morreu**;
   - se todos passam, ele **sobreviveu**, e há uma linha cujo resultado nenhum teste verifica.

O plano previa mutação como item opcional da Fase 5.

## Decisão

1. **Onde:** só onde os testes unitários são a rede de segurança de verdade.
   - **Backend (Stryker.NET):**
     - `NovaBank.Accounts.Domain` (Account, Cpf, AccountNumber, Money, FundsTransfer);
     - `NovaBank.Transfers.Domain` (Transfer);
     - as regras antifraude (`FraudRules.cs`).
   - **Front (Stryker JS):** `shared/utils`, `shared/validators` e `shared/pipes` (CPF, dinheiro, validadores, formatação).
2. **Onde não:**
   - Application, Infrastructure e Api são cobertas pelos testes de integração, com containers. Rodá-los centenas de vezes, um por mutante, seria inviável.
   - Mutar essas camadas só com os unitários gera **falsos sobreviventes** (DI, behaviors, `SaveChanges`): o placar mediria o tipo de teste, não a qualidade.
   - O mesmo vale para componentes Angular, que dependem do builder do Angular.
3. **Configuração:**
   - **.NET:** um config por alvo em `tests/mutation/*.json`, com o runner **MTP**. O xUnit v3 roda sobre a Microsoft Testing Platform; com o runner VSTest, a captura de cobertura falha e o placar sai 0%.
   - **Referência direta:** os projetos de teste unitário referenciam o Domain diretamente. O Stryker.NET só muta projetos referenciados diretamente, e os testes da pasta `Domain/` já testam esses tipos.
   - **Front:** um config de Vitest à parte (`vitest.mutation.config.ts`) roda só os specs de código puro, em Node, com o `@angular/compiler` carregado para o JIT. O builder do Angular não expõe um config que o Stryker consiga usar.
4. **Mínimo de 90%** (`thresholds.break`). O comando falha abaixo disso, no CI e localmente.
   - O workflow `mutation` roda quando mudam os alvos ou os seus testes, toda segunda-feira e sob demanda.
   - Ele publica os relatórios HTML.
5. **Mutantes que nenhum teste consegue matar são marcados no código**, com o motivo (`// Stryker disable once <mutador> : <motivo>`), nunca ignorados em massa no config. Há três tipos:
   - **Equivalentes:** o programa se comporta igual. Exemplos:
     - no dígito verificador da conta, trocar `body[i] - '0'` por `+ '0'` soma 48 × 44 ao total, e 44 é múltiplo de 11;
     - tirar o `^` de uma regex aplicada a um texto de tamanho já fixo.
   - **Limitação da ferramenta:** campos `static readonly` são inicializados uma vez por processo, antes de o mutante ser ativado. Os catálogos de erro (`AccountErrors`, `TransferErrors`…) ficam protegidos por um teste de catálogo (`ErrorCatalogTests`), que fixa cada `code`, porque o código do erro é contrato com o front.
   - **Código só de infraestrutura:** o construtor do EF Core e o `ToString` de depuração.
6. **Código morto vira remoção, não teste.** No `CpfPipe`, um `if (value.includes('*'))` nunca decidia nada, porque a checagem de 11 dígitos logo abaixo já cobria esse caso. Foi removido.

## Consequências

- **Positivas:**
  - A primeira rodada achou buracos reais, todos fechados com testes:
    - limite diário **por conta** e janela de velocidade com o tempo passando no antifraude;
    - comparação da `Idempotency-Key` campo a campo;
    - `Reject` idempotente;
    - CPF com o primeiro dígito verificador errado e CPF de 12 dígitos;
    - dígito verificador de conta que dá 10;
    - evento `AccountBlocked`;
    - códigos de erro.
  - Os placares subiram:
    - Accounts.Domain: de 69% para 100%;
    - Transfers.Domain: de 60% para 100%;
    - regras antifraude: de 79% para 100%;
    - front: de 87% para 100%.
  - Cada alvo roda em cerca de 20 s.
- **Negativas:**
  - Um item a mais no CI.
  - Testes conferem mensagens de exceção por palavra-chave (`*negativo*`), o que acopla um pouco ao texto.
  - O Vitest avulso do front não faz checagem de tipos; o `ng test` normal continua sendo a referência.
- **Riscos aceitos:** 100% hoje não é meta permanente. O mínimo é 90%, e um mutante novo sobrevivente deve ser lido antes de decidir entre escrever um teste e marcá-lo como equivalente.
