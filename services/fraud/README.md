# Fraud Worker

Worker sem HTTP: primeiro passo da saga de transferência. Consome `transfers.requested`, aplica as regras antifraude e publica `transfers.approved` ou `transfers.rejected`.

```
Kafka: transfers.requested ──► FraudCheckConsumer ──► FraudEngine ──┬─► transfers.approved  (→ Accounts)
                                     │                   │           └─► transfers.rejected  (→ Transfers)
                                     │                   └─ regras (Strategy), contadores no Redis
                                     └─ decisão por transferência no Redis (repetida, nunca recalculada)
```

## Regras (`Rules/FraudRules.cs`)

Avaliadas **na ordem**; a primeira recusa vence.

| Regra            | Recusa quando                              | Código                       | Padrão (appsettings `Fraud`) |
| ---------------- | ------------------------------------------ | ---------------------------- | ---------------------------- |
| `MaxAmountRule`  | valor acima do limite por transferência    | `fraud.amount_above_limit`   | 5.000                        |
| `VelocityRule`   | mais de N pedidos da mesma conta na janela | `fraud.too_many_transfers`   | 5 a cada 60 s                |
| `DailyLimitRule` | soma do dia (UTC) da conta passa do limite | `fraud.daily_limit_exceeded` | 20.000                       |

Para criar uma regra nova, implemente `IFraudRule` e registre em `FraudWorkerExtensions`. O motor não muda (Open/Closed).

## Garantias

- **Idempotente:** a decisão de cada transferência fica no Redis por 7 dias. Se a mensagem chegar de novo, a mesma decisão é republicada com o **mesmo id de evento** (UUID v5), e o Inbox do próximo serviço descarta a cópia.
- **Fail-closed:** se o Redis estiver fora, o consumidor tenta de novo (backoff) e, persistindo, manda a mensagem ao dead letter. Nunca aprova sem checar.
- **Dead letter:** mensagens que não desserializam vão direto para `novabank.dead-letter`.

## Rodando

```bash
npm run infra:up
dotnet run --project services/fraud/src/NovaBank.Fraud.Worker
```

Em container: `npm run apps:up` (serviço `fraud-worker`).

## Testes

`services/fraud/tests/NovaBank.Fraud.Tests`:

- unitários das regras, com contadores em memória e relógio fixo;
- integração com o host real, Redis e Kafka via Testcontainers: aprovação, recusa, mensagem repetida e dead letter.
