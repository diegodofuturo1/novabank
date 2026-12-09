# ADR-0009: Extrato como read model CQRS em MongoDB

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

O cliente precisa de um extrato: os lançamentos da conta (depósitos, saques, transferências), do mais recente para o mais antigo, com filtros e rolagem infinita (Fase 4.5). A Accounts guarda só o **saldo atual**: o histórico de movimentos existia apenas como eventos de domínio em memória, descartados depois do `SaveChanges`.

Ler o extrato direto do banco da Accounts acoplaria leitura e escrita: consultas pesadas de histórico disputariam o mesmo PostgreSQL que protege os saldos, e qualquer mudança de tela exigiria mexer no modelo de escrita.

## Decisão

### 1. CQRS entre serviços: a Accounts escreve, o Statement lê

```
Accounts ──(outbox)──► accounts.events ──► Statement (projeção) ──► MongoDB ──► GET /api/v1/statements/{id}
```

- A Accounts publica o **livro-razão** em `accounts.events`: `accounts.opened` e `accounts.entry_posted` (um por movimento, com o saldo depois dele).
- O Statement **projeta** esses eventos num MongoDB modelado para a tela: cada documento já traz descrição, direção (crédito/débito) e saldo. A leitura só filtra, ordena e devolve.
- O Statement é um serviço só de leitura, sem domínio a proteger: um projeto único organizado em `Projection/`, `Queries/` e `Endpoints/`, sem as 4 camadas da Accounts.

### 2. Publicação garantida: interceptor do EF Core + outbox

- Um `SaveChangesInterceptor` traduz os eventos de domínio das contas alteradas em linhas do outbox, no mesmo `SaveChanges`. Nenhum handler precisa lembrar de publicar: depósito, saque e transferência saem todos pelo mesmo ponto.
- Evento de domínio (interno, muda à vontade) e evento de integração (contrato público, versionado, com JSON Schema) são tipos separados.
- **Um tópico, dois tipos, chave = conta:** abertura e lançamentos de uma conta caem na mesma partição e chegam em ordem. O consumidor escolhe o tipo pelo campo `type` do envelope e **ignora tipos desconhecidos** (tolerant reader). Uma versão desconhecida de um tipo conhecido vai para o dead letter, em vez de ser lida errado.

### 3. MongoDB para o read model

- Documento por lançamento, índice composto `(accountId, postedAt desc, _id desc)` na mesma ordem da consulta.
- `Decimal128` para valores (o padrão do driver gravaria `decimal` como texto) e Guid no formato padrão (UUID).
- **Idempotência sem Inbox:** o `_id` do lançamento é o id do evento. Uma mensagem repetida tenta inserir o mesmo `_id` e é ignorada; a abertura de conta é um upsert. Funciona porque cada mensagem gera **uma** escrita (na Accounts, várias escritas precisam ir juntas, por isso lá existe o Inbox).
- O saldo atual não é um campo atualizado a cada evento (reprocessar uma mensagem antiga o faria voltar no tempo): é o `balanceAfter` do lançamento mais recente.

### 4. Paginação por cursor (keyset)

- `?cursor=` recebe o `nextCursor` da página anterior (texto opaco: instante + id do último item).
- Custa o mesmo em qualquer página, ao contrário de `skip`, e não repete nem pula linhas quando chegam lançamentos novos durante a rolagem. É o formato natural para o virtual scroll da 4.5.
- Filtros: período (`from` inclusivo, `to` exclusivo, ISO 8601 com fuso), `direction` (credit/debit), `kind`, `pageSize` (1 a 100).

### 5. Autorização no read model

O `accounts.opened` leva o CPF do titular. O Statement autoriza sem chamar a Accounts: titular (CPF do token igual ao da conta) ou admin. Conta inexistente e conta de outra pessoa dão a mesma resposta (404), para não revelar quais contas existem. O CPF nunca sai na resposta.

### 6. Carga inicial

Contas criadas antes desta versão nunca publicaram eventos. Uma migration da Accounts insere no outbox, para cada conta existente, a abertura e um lançamento `opening_balance` com o saldo atual. O histórico antigo não existe em lugar nenhum. Os ids são derivados do id da conta, então rodar a carga de novo não duplica nada.

## Alternativas consideradas

- **Consultar a Accounts (PostgreSQL) direto:** simples, mas acopla leitura pesada à escrita e exige guardar histórico no modelo de escrita.
- **Projetar `transfers.completed`:** não cobre depósito e saque e não tem o saldo depois do lançamento.
- **Event sourcing na Accounts:** o extrato sairia "de graça", mas muda o modelo de persistência inteiro. É desproporcional para o problema.
- **Paginação por offset (`page=3`):** mais simples de entender, mas lenta em páginas altas e instável com dados chegando.

## Consequências

- (+) Leitura e escrita escalam e evoluem separadamente; a tela do extrato muda sem tocar na Accounts.
- (+) O read model pode ser **reconstruído** do zero: apague a base `statement` e reconsuma `accounts.events` (novo consumer group). Isso exige retenção longa no tópico; com retenção curta, entra um snapshot (ver abaixo).
- (−) Consistência eventual: um lançamento aparece no extrato cerca de 1 segundo depois. A 4.5 deixa isso claro na tela.
- (−) O CPF trafega em mais um tópico e fica em mais uma base (LGPD): acesso restrito ao tópico e à base, e o CPF não sai na API.
- (−) A retenção do Kafka limita a reconstrução. Em produção: retenção maior ou compactada para `accounts.events`, ou snapshots periódicos do read model.
