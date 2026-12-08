# ADR-0003: Kafka para eventos de domínio, RabbitMQ para comandos/tarefas

- **Status:** Aceito
- **Data:** 2026-12-07

## Contexto

O sistema precisa de dois estilos de comunicação assíncrona:

1. **Eventos de domínio** ("algo aconteceu": `TransferCompleted`, `AccountOpened`) consumidos por vários serviços independentes (extrato, antifraude, notificações, comprovantes), com alto volume, ordem por conta e possibilidade de reprocessar o histórico.
2. **Tarefas/comandos** ("faça isto": enviar e-mail, enviar push) consumidos por um pool de workers, com retry, atraso e tratamento de mensagens envenenadas.

## Decisão

- **Apache Kafka** é o _backbone_ de eventos (EDA):
  - Tópicos por fluxo: `accounts.events`, `transfers.requested`, `transfers.completed`, `transfers.rejected`.
  - Chave da mensagem = `accountId` → todos os eventos de uma conta caem na mesma partição, garantindo ordem.
  - Retenção permite _replay_ para reconstruir read models (ex.: extrato no MongoDB).
  - Publicação via **Transactional Outbox** para garantir consistência entre banco e broker.
- **RabbitMQ** é usado para **filas de trabalho**:
  - Exchanges/filas por tipo de comando (`notifications.email`, `notifications.push`).
  - Retry com backoff exponencial e **Dead Letter Queue** para inspeção e reprocessamento.
  - Consumo competitivo entre réplicas de workers.
- Consumidores são **idempotentes** (Inbox pattern), pois ambos os brokers oferecem entrega _at-least-once_.

## Alternativas consideradas

- **Somente Kafka** — possível, mas retry/DLQ/atrasos por mensagem exigem tópicos auxiliares e mais código.
- **Somente RabbitMQ** — sem replay nativo e com menor throughput para streams de alto volume; Streams do RabbitMQ existem, mas o ecossistema Kafka é o padrão de mercado para EDA em bancos.

## Consequências

- ✅ Cada ferramenta é usada no que faz de melhor; fica clara a distinção entre evento e comando.
- ✅ Novos consumidores de eventos podem ser adicionados sem alterar produtores.
- ⚠️ Dois brokers para operar e monitorar — mitigado por Docker/Kubernetes e dashboards na Fase 8.
- ⚠️ Exige disciplina na modelagem: eventos no passado e imutáveis; comandos no imperativo.
