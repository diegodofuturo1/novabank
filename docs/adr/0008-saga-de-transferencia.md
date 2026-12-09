# ADR-0008: Saga de transferência por coreografia, consumidores idempotentes (Inbox) e dead letter

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

Na Fase 4.1 a Transfers API passou a registrar pedidos e publicar `transfers.requested` (ADR-0007). Falta o resto da transação de negócio, que atravessa três serviços, cada um com o próprio banco:

1. **Antifraude** decide se a transferência pode acontecer;
2. **Accounts** move o dinheiro (débito na origem, crédito no destino);
3. **Transfers** registra o desfecho para o cliente acompanhar.

Não existe transação distribuída entre eles (2PC não escala e não funciona com Kafka). Precisamos de uma **saga**: uma sequência de transações locais conectadas por eventos.

## Decisão

### 1. Coreografia, não orquestração

```
transfers.requested ─► Fraud Worker ─┬─► transfers.approved ─► Accounts ─┬─► transfers.completed ─┐
                                     └─► transfers.rejected              └─► transfers.rejected ───┴─► Transfers
```

- Cada serviço reage a um evento e publica o próximo. Não há um coordenador central.
- Com 3 passos lineares, a coreografia é simples de seguir e não cria um serviço "cérebro" acoplado a todos.
- **Revisitar** se a saga ganhar ramificações, timeouts ou mais de ~5 passos: aí um orquestrador (máquina de estados explícita) fica mais legível.

### 2. Sem compensação: débito e crédito na mesma transação

- As duas contas vivem no mesmo serviço (Accounts) e no mesmo banco. O `FundsTransfer` (domain service) valida **as duas** contas e só então debita e credita, num único `SaveChanges`.
- O estado "debitado mas não creditado" **nunca existe**, então não há o que compensar. Uma recusa em qualquer passo significa que nenhum dinheiro foi movido.
- Essa é a melhor saga possível: evitar a necessidade de compensação. Se um dia o destino for externo (Pix para outro banco), entra o passo compensatório (estorno do débito) acionado por `transfers.credit-failed`.

### 3. Titularidade conferida por quem é dono do dado

A Transfers só conhece o CPF do token de quem pediu. É a Accounts, dona das contas, que confere se esse CPF é o titular da conta de origem (`transfer.not_account_holder`). Sem isso, qualquer cliente poderia transferir de contas alheias, uma BOLA assíncrona.

### 4. Consumidores idempotentes

- **Inbox** (`inbox_messages`, chave `(message_id, consumer)`): o consumidor grava o id da mensagem na mesma transação do efeito. Se a mensagem chegar de novo, ela é ignorada.
- **Ids determinísticos** (UUID v5 de `transferId + tipo`): se um passo for reprocessado e publicar a reação duas vezes, as cópias terão o mesmo id e o Inbox seguinte descarta a segunda.
- **Fraud Worker sem banco**: guarda a decisão por transferência no Redis e a **repete** em vez de recalcular, porque recalcular contaria duas vezes nos limites. Ele publica direto no Kafka e só avança o offset depois da confirmação do broker.
- **Transições idempotentes** na Transfers: concluir uma transferência já concluída não faz nada. Uma transição contraditória (concluir uma recusada) é tratada como erro técnico e vai para o dead letter.

### 5. Consumidor genérico com retry e dead letter

- `KafkaConsumerService<T>` (em `NovaBank.Messaging`): marca o offset **depois** do processamento, o que dá at-least-once.
- Falha técnica: novas tentativas com backoff exponencial (200, 400, 800 ms...), até `MaxAttempts` (5).
- Mensagem que nem desserializa, ou que esgotou as tentativas: vai para `novabank.dead-letter`, com headers `dlt-original-topic`, `dlt-original-offset`, `dlt-consumer-group` e `dlt-error`, e o consumo continua. Uma mensagem ruim não trava a partição.
- Um grupo de consumidores por responsabilidade (`fraud-worker`, `accounts-transfer-executor`, `transfers-apply-completed`, `transfers-apply-rejected`).

### 6. Antifraude: Strategy e fail-closed

- As regras implementam `IFraudRule` e são avaliadas na ordem de registro; a primeira recusa vence:
  1. `MaxAmountRule`, sem estado;
  2. `VelocityRule`, com janela fixa no Redis;
  3. `DailyLimitRule`, que soma em centavos e desfaz a soma se recusar.
- Com o Redis fora do ar, o worker **falha fechado**: tenta de novo e, se persistir, a mensagem vai para o dead letter. Aprovar sem checar fraude é pior que atrasar. Compare com a idempotência da Transfers, que falha aberta porque o banco a garante (ADR-0007).

## Alternativas consideradas

- **Orquestração** (Transfers ou um serviço novo comandando os passos): mais visível, mas com 3 passos lineares é cerimônia. Fica para sagas mais ramificadas.
- **Chamada HTTP síncrona Transfers → Accounts**: simples, mas acopla a disponibilidade dos serviços e perde o pedido se a Accounts estiver fora.
- **MassTransit Saga State Machine**: pronta e robusta, mas a v9 é comercial (ADR-0004) e esconderia os mecanismos que queremos aprender.
- **Kafka transactions (exactly-once)**: resolve só Kafka→Kafka; nossos efeitos vão para o PostgreSQL. Inbox + ids determinísticos cobrem o caso real.

## Consequências

- (+) Nenhuma transferência fica "pela metade": ou move tudo, ou nada.
- (+) Duplicatas, repetições e mensagens ruins são tratadas e testadas com Kafka real.
- (+) Cada serviço pode cair e voltar: as mensagens esperam no Kafka (lag) e são processadas depois.
- (−) Consistência eventual: o cliente vê `Requested` por ~1 segundo antes do desfecho (a 4.5 mostra isso na tela, com push via SignalR na 4.4).
- (−) Sem timeout de saga: se um serviço ficar fora por muito tempo, a transferência fica em `Requested`. Monitorar o lag dos consumidores (Fase 8) e reprocessar o dead letter são tarefas operacionais.
- (−) O fluxo é implícito (espalhado nos consumidores). O diagrama acima e os logs com correlation id são a documentação viva.
- (−) A tabela `inbox_messages` cresce: precisa de limpeza periódica (ids com mais de N dias), junto com a do outbox.
