# ADR-0006: Segurança: Keycloak (OAuth2/OIDC), JWT validado em duas camadas e API Gateway com YARP

- **Status:** Aceito
- **Data:** 2026-12-08

## Contexto

Até a Fase 2 o login era simulado: qualquer pessoa informava qualquer CPF e a API aceitava tudo. Precisamos de:

1. **Autenticação** real, sem a SPA manipular senhas;
2. **Autorização** em dois níveis: por papel (cliente × backoffice) e por recurso (o cliente só enxerga e movimenta as próprias contas);
3. Uma **porta de entrada única** para os microsserviços que virão (Transfers, Statement), com proteções transversais: limite de taxa, CORS, rastreabilidade.

## Decisão

### Identidade: Keycloak, realm como código

- Realm `novabank` versionado em `infra/k8s/helm/novabank/files/keycloak/novabank-realm.json` e importado na primeira subida.
- Client `novabank-web` **público** com **Authorization Code + PKCE (S256)**. Implicit e password grant desligados, como recomenda o OAuth 2.1.
- Client `novabank-api` só como audiência: o token precisa trazer `aud: novabank-api`.
- Claims no token: `roles` (lista simples), `cpf` (atributo do usuário) e `preferred_username`.
- O atributo `cpf` é **somente leitura para o usuário** (user profile: `edit: [admin]`). Se o usuário pudesse editá-lo, trocaria o CPF e passaria a ser "dono" das contas de outra pessoa.
- O access token vale 5 minutos. O refresh token é **rotativo**: cada um vale uma única vez, então um refresh token vazado e reutilizado é detectado.

### Frontend: `angular-auth-oidc-client`

- O `AuthStore` vira uma fachada sobre a biblioteca: guards, telas e diretivas não mudaram de interface.
- Renovação silenciosa por refresh token, sem iframe, que bloqueadores de cookies de terceiros quebram.
- O token vai só para `/api/` (`secureRoutes`). O correlation id e o tratamento de 401 também valem só para a nossa API, para não disparar preflight de CORS no Keycloak.
- O destino pós-login (`returnUrl`) passa por `safeInternalUrl`, para evitar _open redirect_.

### Backend: JWT validado em duas camadas (defesa em profundidade)

- **Gateway (YARP):** recusa token ausente ou inválido antes de consumir recursos dos serviços. Também faz _rate limiting_ (token bucket por usuário, ou por IP sem token), CORS com origens explícitas, correlation id e headers de segurança.
- **Cada serviço** valida o token de novo (assinatura, `iss`, `aud`, `exp`). A rede interna não é tratada como confiável (_zero trust_): se alguém chegar ao serviço sem passar pelo gateway, continua barrado.
- O código comum (JWT, correlation id, headers) fica em `building-blocks/NovaBank.ServiceDefaults`.

### Autorização na Accounts API

- **Seguro por padrão:** a _fallback policy_ exige usuário autenticado. Endpoint público precisa de `AllowAnonymous` explícito (health checks, OpenAPI em dev).
- **Por papel:** abrir conta, depositar e sacar exigem `customer`.
- **Por recurso** (OWASP API1: BOLA), na camada Application, por meio da porta `ICurrentUser`:
  - **Ver:** o titular ou um admin. Para os demais a conta "não existe" (**404**), para não confirmar que o id é válido.
  - **Movimentar:** só o titular. O admin que não é titular recebe **403**.
  - **Listar:** para o cliente, o filtro por CPF é **obrigatório e vem do token**. Pedir outro CPF retorna 403.

## Alternativas consideradas

- **BFF (Backend for Frontend) com cookie `HttpOnly`:** os tokens ficariam no servidor, fora do alcance de JavaScript, e um XSS não conseguiria roubá-los. É a recomendação mais forte para SPAs bancárias e fica registrada para a Fase 6. Não foi adotada agora porque exige um backend com sessão e proteção CSRF. Mitigações atuais: tokens de 5 min, refresh rotativo, `sessionStorage` (some ao fechar a aba) e CSP no build de produção (`autoCsp`: só executam os scripts do próprio Angular, identificados por hash).
- **Validar o JWT só no gateway e repassar headers `X-User-*`:** é mais simples, mas qualquer acesso direto ao serviço forjaria a identidade. Descartado.
- **Ocelot como gateway:** tem menos manutenção ativa. O YARP é mantido pela Microsoft, é configurável por `appsettings` e extensível em C#.
- **IdentityServer / Duende:** licença comercial (ver ADR 0004).
- **Autorização por recurso no endpoint:** espalharia a regra pela camada HTTP. Na Application ela é testável com dublês e vale para qualquer entrada futura (mensageria, gRPC).

## Consequências

- ✅ O fluxo login → token → chamada protegida funciona ponta a ponta, com testes automatizados de 401, 403, 404 (BOLA), token expirado, token falsificado e audiência errada.
- ✅ Testes de integração sem Keycloak: `NovaBank.Testing` emite JWTs assinados com uma chave local, validados pelas **mesmas regras** de produção.
- ✅ Microsserviços novos herdam a segurança chamando `AddNovaBankJwtBearer` e `UseNovaBankHttpDefaults`.
- ⚠️ Mudanças no JSON do realm não são aplicadas a um Keycloak já iniciado. É preciso reimportar (ver `infra/k8s/helm/novabank/files/keycloak/README.md`).
- ⚠️ Em Docker, o emissor (`iss`) é a URL pública (`KC_HOSTNAME`), e os serviços buscam as chaves pela rede interna (`KC_HOSTNAME_BACKCHANNEL_DYNAMIC`).
- ⚠️ O bundle inicial do frontend cresceu cerca de 24 kB gzip: a biblioteca OIDC precisa estar presente antes da primeira navegação.
