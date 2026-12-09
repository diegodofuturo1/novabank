# ADR-0007: Transactional Outbox, idempotência por Idempotency-Key e contratos de eventos versionados

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

A Fase 4 introduz a Transfers API, o primeiro serviço que conversa com outros por eventos (ADR-0003: Kafka para eventos). Três problemas aparecem juntos:

1. **Dual write.** Gravar a transferência no PostgreSQL e publicar no Kafka são duas operações em sistemas diferentes, sem transação comum. Se o processo cair entre elas, temos dado sem evento (ninguém debita) ou evento sem dado (transferência fantasma).
2. **Retentativas do cliente.** Rede móvel cai, timeout estoura, usuário clica duas vezes. Um POST de dinheiro repetido não pode virar duas transferências.
3. **Contrato entre serviços.** O formato do evento é a "API pública" assíncrona da Transfers. Mudá-lo sem querer quebra consumidores de outros times, e só descobriríamos em produção.

## Decisão

### 1. Transactional Outbox

- O `TransfersDbContext.SaveChangesAsync` converte os eventos de domínio dos agregados em linhas de `outbox_messages` **antes** de gravar: uma transação, um commit.
- O `OutboxPublisher<TContext>` (BackgroundService, em `NovaBank.Messaging`) lê lotes pendentes com `FOR UPDATE SKIP LOCKED`, publica e marca `processed_at`. Várias réplicas podem rodar sem publicar a mesma linha em paralelo.
- Falha ao publicar: incrementa `attempts`, grava `last_error` e **interrompe o lote**, para não publicar mensagens mais novas na frente das antigas. Depois de `MaxAttempts` (10) a mensagem sai da fila e gera log `Critical` (proteção contra mensagem envenenada).
- Índice parcial `WHERE processed_at IS NULL`: a busca continua barata mesmo com milhões de linhas já processadas.
- Produtor Kafka com `Acks=All` e `EnableIdempotence`. A **chave** da mensagem é a conta de origem: mesma conta, mesma partição, ordem garantida.
- Garantia resultante: **pelo menos uma vez**. Consumidores precisam ser idempotentes (Inbox, Fase 4.2), usando o `id` do envelope.

### 2. Idempotência em duas camadas

- Header `Idempotency-Key` obrigatório no POST, no estilo de Stripe/Adyen e do draft IETF `httpapi-idempotency-key-header`. A chave vale **por usuário** (`sub` do token).
- **Redis** (`IdempotencyFilter` + `RedisIdempotencyStore`): `SET NX` com TTL de 30s marca "em processamento", e a resposta (status, corpo, `Location`) fica guardada 24h junto com o SHA-256 do corpo da requisição. Repetição igual devolve a resposta original com `Idempotent-Replayed: true`; corpo diferente dá 422; concorrente dá 409 + `Retry-After`.
- Respostas 5xx e exceções **liberam** a chave (o cliente pode tentar de novo). Respostas 2xx/4xx de negócio ficam guardadas.
- **PostgreSQL**: índice único `(requested_by, idempotency_key)` e consulta prévia no handler. É a garantia final.
- Redis fora do ar: **fail-open**. A API segue sem o cache e o banco impede a duplicata. Um cache auxiliar não pode derrubar o caminho do dinheiro.

### 3. Contratos versionados

- Projeto `NovaBank.Contracts` com os eventos de integração (`TransferRequestedV1`), separados dos eventos de domínio. O `TransferEventMapper` faz a tradução.
- Envelope inspirado no CloudEvents: `id`, `type`, `version`, `occurredAt`, `correlationId`, `data`. Headers Kafka: `message-id`, `event-type`, `correlation-id`.
- JSON Schema (draft-07, `additionalProperties: false`) em `Contracts/Schemas`. Um teste de contrato valida o JSON real contra ele.
- Mudança incompatível = novo tipo (`V2`) publicado em paralelo; nunca alterar a V1 em uso.
- Validação em testes com **NJsonSchema** (MIT). O JsonSchema.Net foi descartado por ter passado a uma licença comercial (OSMF EULA), conforme o ADR-0004.

### 4. API assíncrona (202 Accepted)

A Transfers **não chama a Accounts** de forma síncrona. Ela registra o pedido e responde 202 com `Location`. Se a Accounts estiver fora, o pedido não se perde: fica no Kafka até ser consumido.

## Alternativas consideradas

- **Publicar direto no Kafka após o commit**: simples, mas perde eventos se o processo cair entre o commit e o envio.
- **CDC (Debezium) lendo o WAL do PostgreSQL**: elimina o polling e é ótimo em escala, mas exige Kafka Connect e mais infraestrutura. Fica como evolução.
- **MassTransit/Wolverine com outbox pronto**: o MassTransit v9 passou a ter licença comercial (ADR-0004). Implementar à mão também tem valor didático.
- **Idempotência só no banco**: correta, mas não devolve a resposta original nem protege contra concorrência antes do INSERT. O Redis dá a resposta exata e barata.

## Consequências

- (+) Nenhum evento perdido: testado com o Kafka parado (o evento é entregue quando ele volta).
- (+) Retentativas seguras: testado com 8 requisições simultâneas com a mesma chave (só uma transferência).
- (+) Contrato verificado em CI.
- (−) Atraso de até `PollingIntervalMs` (1s) entre o commit e a publicação.
- (−) Duplicatas são possíveis (at-least-once): todo consumidor precisa de Inbox.
- (−) A tabela de outbox cresce; falta uma rotina de limpeza das linhas processadas (Fase 6, observabilidade/operação).
- (−) A coluna `payload` é `jsonb`, que reordena as chaves do JSON. O conteúdo é equivalente, mas os bytes no Kafka não são os mesmos gerados pelo serializador.
- (−) O CPF trafega no evento (dado pessoal): tópico interno, ACLs no Kafka e retenção limitada em produção.
