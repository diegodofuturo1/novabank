# ADR-0005: Frontend: estado com SignalStore e contrato tipado via OpenAPI

- **Status:** Aceito
- **Data:** 2026-12-08

## Contexto

O frontend Angular precisa de:

1. um jeito previsível de guardar estado compartilhado entre telas (contas e saldo do usuário);
2. tipos TypeScript que acompanhem o backend sem cópia manual (um campo renomeado na API não pode virar `undefined` em produção).

O Angular 22 é zoneless e usa `OnPush` por padrão: a tela só atualiza quando um signal muda. Isso favorece soluções de estado baseadas em signals.

## Decisão

**Estado: NgRx SignalStore (`@ngrx/signals`).**

- Store global (`providedIn: 'root'`) para dados do usuário: `AuthStore` e `AccountsStore`.
- Store por componente (`providers: [AdminAccountsStore]`) para estado de uma tela só: nasce e morre com ela.
- Leituras com `rxMethod` (RxJS: `switchMap`, `debounceTime`); escritas com `async/await`, porque a tela precisa do resultado para navegar ou mostrar erro.
- `withEntities` para coleções: atualizar o saldo de uma conta não recria a lista.

**Contrato: tipos gerados do OpenAPI com `openapi-typescript`.**

- `npm run api:generate` baixa `/openapi/v1.json` da API e gera `src/app/core/api/accounts.schema.ts`.
- O JSON fica versionado (`frontend/openapi/accounts-v1.json`): a diferença no PR mostra a mudança de contrato.
- O cliente HTTP (`AccountsApi`) continua escrito à mão, fino e tipado com os tipos gerados.
- Para o contrato sair limpo, a API usa `JsonNumberHandling.Strict` (senão `decimal` vira `number | string`) e serializa enums como texto (`'Active' | 'Blocked' | 'Closed'`).

## Alternativas consideradas

- **NgRx Store clássico (actions/reducers/effects):** robusto, mas verboso para o tamanho do app. Fica registrado para o caso de precisarmos de DevTools com time-travel ou de muitos fluxos cruzados.
- **Services com signals puros:** simples, mas cada service reinventa loading/erro/entidades. O SignalStore padroniza isso com pouco código.
- **Gerar também o cliente HTTP (ng-openapi-gen, orval):** mais automação, porém gera muito código e acopla a forma das chamadas ao gerador. Os tipos já resolvem o problema principal.
- **Escrever as interfaces à mão:** é o que mais quebra silenciosamente quando o backend muda.

## Consequências

- ✅ Uma mudança de contrato no backend aparece como erro de compilação no frontend.
- ✅ Stores testáveis sem HTTP (a API é trocada por um dublê no TestBed).
- ⚠️ Regenerar os tipos exige a API rodando. Na Fase 6 o CI vai gerar o OpenAPI no build da API e falhar se o arquivo versionado estiver desatualizado.
- ⚠️ `openapi-typescript` 7 ainda declara TypeScript 5 como peer; por isso roda via `npx`, fora das dependências do projeto.
