# ADR-0010: Notificações com RabbitMQ (cliente oficial), retry em filas com TTL, DLQ e SignalR

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

Quando uma transferência termina, o cliente precisa saber: no app aberto (tempo real), por e-mail e numa central de notificações. O ADR-0003 definiu Kafka para **eventos** (fatos, em ordem, relidos por vários serviços) e RabbitMQ para **comandos** (tarefas independentes, com retry por mensagem e consumo competitivo). O ADR-0004 deixou para esta fase a escolha da biblioteca do RabbitMQ: o MassTransit 9 é comercial e o 8, gratuito, perde o suporte no fim de 2026.

## Decisão

### 1. Dispatcher: evento (Kafka) → comandos (RabbitMQ)

```
transfers.completed / rejected ─► Dispatcher ─► grava a notificação (PostgreSQL)
                                              ├─► comando "push"  ─► worker push  ─► SignalR ─► app aberto
                                              └─► comando "email" ─► worker e-mail ─► SMTP (Mailpit em dev)
```

- A notificação tem id **determinístico** (UUID v5 do id da transferência + tipo): o mesmo evento nunca gera duas.
- **Sem outbox entre o banco e o RabbitMQ.** O offset do Kafka só avança depois que os dois comandos foram confirmados pelo broker (publisher confirms). Se algo falhar no meio, o evento é relido, a notificação não duplica (id) e os comandos são reenviados. O próprio Kafka faz o papel do outbox.
- Os comandos levam só o id da notificação (claim check): mensagem pequena, sem dado pessoal no broker.

### 2. RabbitMQ.Client 7 direto, não MassTransit

- Licença sem risco (Apache-2.0/MPL-2.0) e suporte ativo. Segue a linha das fases anteriores (outbox, inbox e consumidor Kafka escritos à mão): o objetivo é enxergar exchange, fila, ack, prefetch, TTL e dead-letter.
- O que o MassTransit daria pronto, e aqui foi escrito: topologia, retry com espera, DLQ e serialização. São ~300 linhas em `Rabbit/`.
- **Revisitar** se o número de filas e workers crescer: Wolverine (MIT) ou MassTransit pago reduzem o código de infraestrutura.

### 3. Topologia, retry e DLQ

- Exchange `notifications` (direct) → filas `notifications.email` e `notifications.push`, duráveis, mensagens persistentes.
- **Ack manual** e **prefetch** 10: a mensagem só sai da fila depois de processada, e várias réplicas dividem o trabalho.
- **Retry com espera:** a mensagem que falhou é republicada numa fila de espera **por atraso** (`W.retry.1000ms`, `5000ms`, `30000ms`), sem consumidor, com `x-message-ttl`. Quando expira, o `x-dead-letter-exchange` a devolve para a fila de trabalho. Uma fila por atraso, e não TTL por mensagem numa fila só, porque o RabbitMQ só confere o TTL de quem está na frente da fila (head-of-line blocking).
- **DLQ** (`W.dlq`): esgotadas as 4 tentativas, ou se a mensagem nem desserializa. Os headers levam o erro e o número de tentativas.
- **Reprocessamento:** endpoints de admin listam quantas mensagens estão paradas e devolvem a DLQ para a fila de trabalho, com as tentativas zeradas. A cópia é confirmada antes do ack na DLQ, então nada se perde. A tela fica para a 4.5.

### 4. Entrega

- **Push com SignalR:** hub `/hubs/notifications`, autenticado pelo mesmo JWT. O usuário é identificado pelo `sub`, então todas as abas dele recebem. Push é melhor esforço: quem não está com o app aberto vê a notificação na central.
- **Token na query string só em `/hubs`:** o WebSocket do navegador não envia o header `Authorization`, então o cliente SignalR manda `?access_token=`. A regra fica no `AddNovaBankJwtBearer` (gateway e serviços) e vale apenas para `/hubs`: em qualquer outra rota, token na URL vazaria em logs, no histórico e no `Referer`.
- **E-mail com MailKit:** o worker confere `EmailSentAt` antes de enviar. Se cair entre enviar e gravar, o e-mail sai duas vezes. SMTP não participa de transação: dá para reduzir a janela, não eliminá-la.
- **Contato:** os eventos só trazem o `sub`. O e-mail vem da claim `email` do token, gravada quando o usuário usa o app (hub ou central). Sem contato conhecido, a notificação fica só na central.

## Alternativas consideradas

- **MassTransit 8:** menos código e muito citado em vagas, mas sem suporte a partir de 2027; seria uma migração forçada em semanas.
- **Wolverine:** MIT e moderno, mas esconde o mecanismo que queremos aprender e é menos conhecido.
- **Só Kafka (sem RabbitMQ):** retry por mensagem com espera exige tópicos de retry e trava a partição; o RabbitMQ faz isso nativamente.
- **Retry com `x-delayed-message` (plugin):** um TTL por mensagem sem head-of-line blocking, mas exige plugin no broker. Filas por atraso usam só recursos nativos.
- **Outbox também no Notifications:** redundante, porque o Kafka já guarda o evento até os comandos serem confirmados.

## Consequências

- (+) Cada e-mail ou push falha e é tentado de novo sozinho, sem travar os outros; o que não tem jeito fica visível na DLQ.
- (+) Derrubar o RabbitMQ não perde nada: o offset do Kafka não avança e o dispatcher tenta de novo quando ele volta.
- (−) Mais um broker para operar (já previsto no ADR-0003).
- (−) Com várias réplicas da API, o SignalR precisa de backplane (Redis) para alcançar conexões em outra réplica.
- (−) A DLQ precisa de alarme (Fase 8): mensagem parada lá é um cliente sem aviso.
- (−) O destinatário de uma transferência ainda não é notificado: os eventos não trazem o `sub` dele. Fica para quando a Accounts publicar o titular por usuário.
