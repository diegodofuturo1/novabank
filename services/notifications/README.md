# Notifications API

Avisa o cliente quando uma transferência termina: em tempo real no app (SignalR), por e-mail e numa central de notificações ([ADR-0010](../../docs/adr/0010-notificacoes-rabbitmq-signalr.md)).

```
Kafka: transfers.completed / rejected ──► Dispatcher ──► notifications (PostgreSQL)
                                              │
                         RabbitMQ: exchange "notifications" (direct)
                              ├─ email ─► notifications.email ─► SendEmailHandler ─► SMTP (Mailpit em dev)
                              └─ push  ─► notifications.push  ─► PushNotificationHandler ─► SignalR /hubs/notifications
                                  falhou? ─► W.retry.1000ms / 5000ms / 30000ms (TTL) ─► volta para W
                                  esgotou? ─► W.dlq (admin reprocessa)
```

## Endpoints

| Método e rota                                                  | Quem    | O que faz                                                      |
| -------------------------------------------------------------- | ------- | -------------------------------------------------------------- |
| `GET /api/v1/notifications?limit=20`                           | usuário | minhas notificações (mais novas primeiro) e `unreadCount`      |
| `POST /api/v1/notifications/{id}/read`                         | usuário | marca como lida (404 se não for sua)                           |
| `POST /api/v1/notifications/read-all`                          | usuário | marca todas como lidas                                         |
| `GET /api/v1/notifications/admin/dead-letters`                 | admin   | mensagens paradas em cada DLQ                                  |
| `POST /api/v1/notifications/admin/dead-letters/{queue}/replay` | admin   | devolve a DLQ para a fila de trabalho (tentativas zeradas)     |
| `/hubs/notifications` (SignalR)                                | usuário | evento `notification` em tempo real; token em `?access_token=` |

## Garantias

- **Nada se perde:** o offset do Kafka só avança depois que o RabbitMQ confirma os comandos (publisher confirms). Mensagens e filas são duráveis; os workers usam ack manual.
- **Sem duplicar:** a notificação tem id derivado da transferência; o worker de e-mail confere se já enviou.
- **Retry por mensagem:** 1s, 5s e 30s (`RabbitMq:RetryDelaysMs`), depois DLQ. Uma mensagem com erro não trava as outras.
- **E-mail:** vem da claim `email` do token, gravada quando o usuário usa o app. Sem contato conhecido, a notificação fica só na central.

## Rodando

```bash
npm run infra:up
dotnet run --project services/notifications/src/NovaBank.Notifications.Api   # http://localhost:5104/scalar
```

- E-mails: Mailpit em http://localhost:8025
- Filas: painel do RabbitMQ em http://localhost:15672 (usuário e senha do `.env`)
- Em container: `npm run apps:up` (serviço `notifications-api`)

## Testes

`services/notifications/tests/NovaBank.Notifications.Tests`:

- unitários: formatação em reais, notificação, contato, leitura do header de tentativas, binding das esperas de retry;
- integração com PostgreSQL, Kafka, RabbitMQ e Mailpit via Testcontainers: central, e-mail, evento repetido, push por WebSocket com o token na query string, hub sem token, DLQ e reprocessamento, marcar como lida.
