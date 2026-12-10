# Testes E2E (Playwright)

A jornada do usuário num navegador de verdade, contra a stack inteira: Keycloak, gateway, as APIs, Kafka, RabbitMQ e os bancos. Decisões em [ADR 0013](../../docs/adr/0013-testes-e2e-playwright.md).

| Cenário                                    | O que confere                                                                  |
| ------------------------------------------ | ------------------------------------------------------------------------------ |
| Transferência concluída                    | Depósito, a saga até "concluída", saldos, extrato dos dois lados e notificação |
| Transferência recusada (acima de R$ 5.000) | Motivo do antifraude na tela, saldo intacto e notificação de recusa            |

## Rodar

```bash
npm run apps:up                 # na raiz: infraestrutura + microsserviços em container

cd tests/e2e
npm ci
npx playwright install chromium # uma vez
npm test                        # sobe o ng serve sozinho (ou reaproveita um aberto na 4200)
```

| Comando               | Para que serve                                                              |
| --------------------- | --------------------------------------------------------------------------- |
| `npm run test:ui`     | Modo UI: linha do tempo, DOM de cada passo, rede. O melhor jeito de depurar |
| `npm run test:headed` | Mostra o navegador                                                          |
| `npm run report`      | Abre o último relatório HTML (com os traces das falhas)                     |
| `npm run typecheck`   | Confere os tipos                                                            |

| Variável       | Padrão                  | Para que serve                                                         |
| -------------- | ----------------------- | ---------------------------------------------------------------------- |
| `E2E_CHANNEL`  | Chromium do Playwright  | `chrome` ou `msedge` usa o navegador instalado (sem baixar o Chromium) |
| `E2E_BASE_URL` | `http://localhost:4200` | Front já publicado em outro lugar (aí o `ng serve` não é iniciado)     |
| `E2E_PASSWORD` | `Senha@123`             | Senha dos usuários de teste, se o realm for outro                      |

O front precisa estar na porta **4200**, a única que o client `novabank-web` do Keycloak aceita como redirect.

## Se falhar no preflight

O primeiro passo confere que cada rota responde **401** pelo proxy do front (o gateway pedindo login):

- **404:** o `ng serve` aberto na 4200 é de antes de alguma mudança no `proxy.conf.json`. Reinicie-o.
- **Erro de conexão:** a stack não está no ar (`npm run apps:up`) ou o gateway ainda está subindo.

## Estrutura

```
specs/auth.setup.ts      preflight + login de cada usuário no Keycloak (salva a sessão em .auth/)
specs/transfer.spec.ts   os cenários
pages/                   Page Objects (uma classe por tela)
support/                 fixture loginAs, usuários e dinheiro
```
