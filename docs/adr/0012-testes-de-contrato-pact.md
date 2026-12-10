# ADR-0012: Testes de contrato com Pact (HTTP) e exemplos de schema (eventos)

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

O front fala com quatro APIs (Accounts, Transfers, Statement e Notifications), e os serviços trocam seis eventos pelo Kafka. Até aqui, os contratos tinham estas proteções:

- **HTTP:** os tipos TypeScript são gerados do OpenAPI (ADR 0005). Isso garante a **forma** declarada, mas não o comportamento. Exemplos: o OpenAPI não diz que a transferência responde **202** e não 200, que um destinatário inexistente vem com o `code` `account.recipient_not_found` (o front escolhe a mensagem por ele) nem que o `nextCursor` vem `null` na última página. Se o backend mudar algo assim, os dois lados continuam compilando e a quebra só aparece em produção.
- **Eventos:** o produtor valida o que publica contra o JSON Schema (ADR 0007). Ninguém prova o outro lado: que o **consumidor** entende tudo o que o schema permite. Um record com uma propriedade renomeada passa a ignorar o campo em silêncio (vira `null`).

## Decisão

### HTTP: Pact, "consumer-driven"

1. **O front escreve o contrato** (`frontend/src/app/core/api/contracts/*.pact.spec.ts`, Pact JS com PactV4 dentro do Vitest do Angular).
   - Cada interação chama o **cliente HTTP real** (`AccountsApi`, `TransfersApi`…) contra o servidor falso do Pact.
   - Os matchers dizem o que importa: `uuid`, `regex`, `number`, `eachLike`. O valor exato fica reservado para o que o front usa como regra, como o `code` do erro e os `null` de "ainda não processado".
   - A data usa regex, não formato fixo, porque o System.Text.Json corta os zeros da fração de segundo.
2. **Os pacts são versionados** em `frontend/pacts/`. O CI do front os regera do zero e falha se diferirem do commit (`git diff --exit-code`).
3. **Cada API verifica o pact** com PactNet 5, num teste da sua suíte de integração (`*ContractTests`).
   - A API sobe **de verdade**: Kestrel numa porta TCP, via `WebApplicationFactory.UseKestrel()` do .NET 10, com os mesmos containers dos outros testes.
   - O verificador do Pact é nativo e precisa de HTTP real: o TestServer em memória não serve.
4. **Estados do provider** (`given`): o nome do estado faz parte do contrato.
   - Um `IStartupFilter` só de teste expõe `/_pact/provider-states` e chama o handler do estado.
   - O handler semeia dados **pelo caminho de produção**: pela própria API na Accounts e na Transfers, publicando eventos no Kafka na Statement e na Notifications.
   - O handler devolve os ids criados, e o pact os usa com `fromProviderState` (`/api/v1/accounts/${accountId}`). Assim o contrato não depende de id fixo no banco.
5. **Autenticação:** o pact não carrega token, porque quem põe o `Authorization` é o interceptor do front, fora do teste de contrato. O handler do estado decide quem é o usuário, e o mesmo filtro injeta um JWT do `TestTokens` nas requisições do verificador. A validação do token continua a de produção.

A infraestrutura compartilhada fica em `building-blocks/NovaBank.Testing/Pact`.

### Eventos: exemplos no próprio JSON Schema

- Cada schema ganhou `examples`: uma mensagem mínima, sem `correlationId` e com os anuláveis em `null`, e uma completa.
- `EventContracts.FieldsLostByConsumerAsync<T>` faz três coisas:
  1. valida cada exemplo contra o próprio schema;
  2. lê o exemplo **como o consumidor lê** (`EventSerializer`);
  3. escreve de volta e lista qualquer campo que se perdeu. A comparação é por valor: `150.70` = `150.7` e `Z` = `+00:00`.
- Cada serviço consumidor tem um `ConsumedEventsContractTests` só para os eventos que consome.

## Alternativas consideradas

- **Pact Broker / PactFlow:** é o caminho para muitos times e repositórios (versões, `can-i-deploy`, webhooks). Num monorepo, o pact versionado ao lado do código dá a mesma garantia sem um servidor a mais. A troca é simples: `WithPactBrokerSource` no lugar de `WithFileSource`.
- **Pact também para eventos (message pacts):** coerente, mas duplicaria o JSON Schema, que já é a fonte da verdade dos eventos e é usado pelo produtor. Os exemplos no schema cobrem o lado do consumidor com uma peça a menos.
- **Só o OpenAPI (tipos gerados):** pega mudança de forma, não de comportamento (status, códigos de erro, `null`). Continua útil e complementa o Pact.
- **E2E para tudo:** pega mais coisa, mas é lento, frágil e aponta mal a causa. O Pact roda em segundos e diz qual campo de qual interação quebrou. O E2E fica para os fluxos principais (fase 5.3).

## Consequências

- São 16 interações cobrindo todas as chamadas que o front faz. Cada API verifica as suas em poucos segundos, reaproveitando os containers da suíte de integração.
- Validado por mutação:
  - trocar o `code` esperado no pact faz a Accounts falhar com `$.code -> Expected 'account.recipient_not_found'…`;
  - renomear o JSON de `RequestedBy` no record faz o consumidor falhar com `$.data.requestedBy: … lido nada`.
- Mudou a API de um jeito que quebra o front? O teste da API falha. Mudou o front e esqueceu de regerar o pact? O CI do front falha. Mudou o pact? O CI das APIs roda de novo (gatilho em `frontend/pacts/**`).
- A telemetria anônima do core do Pact fica desligada (`PACT_DO_NOT_TRACK`) nos dois lados.
- **Risco aceito:** o handler de estado depende dos nomes em `contracts/pact.ts` (`States`). Um nome sem handler faz a verificação falhar dizendo qual falta, então o erro é barulhento, não silencioso.
