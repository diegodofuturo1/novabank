# Gateway (YARP)

Porta de entrada única do frontend para os microsserviços. Cuida das responsabilidades **transversais** e deixa a regra de negócio, inclusive a autorização fina ("esta conta é sua?"), para cada serviço.

```
Navegador ──► Gateway :5100 ─┬─► Accounts API  :5101  (/api/v1/accounts/**)
                 │            └─► Transfers API :5102  (/api/v1/transfers/**)
                 │
                 ├─ CORS: só origens configuradas (libera o header Idempotency-Key)
                 ├─ JWT: assinatura, emissor, audiência e validade (401 se inválido)
                 ├─ Rate limiting: token bucket por usuário (429 + Retry-After)
                 ├─ Correlation id: cria ou valida X-Correlation-Id e repassa ao serviço
                 └─ Headers de segurança: nosniff, CSP, frame DENY, no-referrer, no-store
```

## Rodar

```bash
dotnet run --project services/gateway/src/NovaBank.Gateway   # http://localhost:5100
```

Requer o Keycloak (`npm run infra:up`), a Accounts API em `http://localhost:5101` e a Transfers API em `http://localhost:5102`.

## Configuração (`appsettings.json`)

| Seção          | O que define                                                                                        |
| -------------- | --------------------------------------------------------------------------------------------------- |
| `ReverseProxy` | Rotas (`/api/v1/accounts/**`, `/api/v1/transfers/**`) e destinos (clusters). Cada rota exige token. |
| `Auth`         | Realm do Keycloak (`Authority`) e audiência exigida (`novabank-api`)                                |
| `Cors`         | Origens permitidas. Em dev o Angular usa proxy (mesma origem) e nem precisa                         |
| `RateLimiting` | Balde de 20 fichas, recarga de 10 por segundo, por usuário (ou IP, sem token)                       |

Para adicionar um microsserviço: uma rota e um cluster novos no `ReverseProxy`. Nenhum código muda.

## Por que validar o token aqui E no serviço?

**Defesa em profundidade.** O gateway barra cedo o tráfego sem token, sem gastar recursos dos serviços. Cada serviço valida de novo porque não confia na rede (_zero trust_): se alguém chegar ao serviço por fora do gateway, continua barrado. Ver [ADR 0006](../../docs/adr/0006-seguranca-oauth2-gateway.md).

## Testes

`tests/NovaBank.Gateway.Tests` sobe o gateway em memória e um serviço falso de verdade (Kestrel numa porta livre) que devolve o que recebeu. Assim dá para provar o que foi encaminhado: token, correlation id, caminho. Também cobrem 401, CORS, headers e 429.
