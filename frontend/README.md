# NovaBank Web (Angular)

SPA do NovaBank: login com Keycloak (OAuth2 + PKCE), dashboard com saldo, abertura de conta, depósito e saque, e backoffice para administradores.

## Rodar

Pré-requisitos: Node.js 24 LTS, a infraestrutura (`npm run infra:up`, que inclui o Keycloak), a [Accounts API](../services/accounts) e o [Gateway](../services/gateway) rodando.

```bash
cd frontend
npm install
npm start            # http://localhost:4200 (o proxy encaminha /api para o gateway em :5100)
```

**Entrar** leva à página de login do Keycloak. Usuários de teste (senha `Senha@123`): `ana` e `bruno` (clientes), `carla` (cliente e administradora). O Keycloak aceita retorno apenas para `http://localhost:4200`.

## Scripts

| Comando                | O que faz                                                                     |
| ---------------------- | ----------------------------------------------------------------------------- |
| `npm start`            | Servidor de desenvolvimento com proxy para a API (`proxy.conf.json`)          |
| `npm test`             | Testes unitários (Vitest) em modo watch                                       |
| `npm run test:ci`      | Testes uma vez, com cobertura (`coverage/`)                                   |
| `npm run lint`         | angular-eslint (TypeScript + templates + regras de acessibilidade)            |
| `npm run build`        | Build de produção (`dist/`), com orçamento de tamanho (budgets)               |
| `npm run api:generate` | Baixa o OpenAPI da API em execução e regenera os tipos TypeScript do contrato |

## Estrutura

```
src/
├── app/
│   ├── core/       singletons: cliente da API, interceptors, auth (OIDC), tema, notificações
│   ├── shared/     reutilizáveis: pipes, validadores, inputs com máscara (CVA), diretivas, UI
│   ├── layout/     shell da área logada (header + navegação responsiva)
│   ├── features/   uma pasta por funcionalidade, cada página carregada sob demanda (lazy)
│   │   ├── auth/       login (botão que leva ao Keycloak)
│   │   ├── dashboard/  saldo e contas
│   │   ├── accounts/   abrir conta, detalhe, depósito/saque + AccountsStore
│   │   └── admin/      backoffice (só papel admin)
│   └── testing/    fábricas de dados para testes
└── styles/         Sass 7-1: tokens, temas claro/escuro, componentes BEM (ver styles/README.md)
```

## Decisões

- **Angular 22**: standalone, zoneless e `OnPush` são o padrão. O estado de tela usa signals.
- **Estado:** NgRx SignalStore. `AccountsStore` é global (as contas do usuário); `AdminAccountsStore` vive só enquanto o backoffice está aberto.
- **Contrato tipado:** os tipos vêm do OpenAPI da API (`openapi/accounts-v1.json` → `accounts.schema.ts`). Se o backend mudar um campo, o build quebra no front.
- **Autenticação:** `angular-auth-oidc-client` (Authorization Code + PKCE, renovação por refresh token). O `AuthStore` é a fachada: o resto do app não conhece a biblioteca. Papéis no front só controlam a experiência; quem garante a segurança é a API (ver [ADR 0006](../docs/adr/0006-seguranca-oauth2-gateway.md)).
- **Erros:** o `errorInterceptor` transforma toda falha da API em `ApiError`. Rede, 5xx e 429 viram toast global; 401 encerra a sessão e volta ao login; os demais 4xx ficam com a tela, que traduz o `code` do ProblemDetails em mensagem.
- **CSP:** o build de produção gera uma Content-Security-Policy com hash dos scripts (`autoCsp` no `angular.json`).
- **Acessibilidade:** WCAG 2.2 AA verificado com axe-core em todas as telas nos dois temas; Lighthouse 100 em acessibilidade.

> **Windows:** se `ng test` falhar com _"Vitest failed to find the runner"_, o terminal abriu o projeto com a letra do drive em minúscula (`c:\`). Use `npm test`, que corrige isso (ver `scripts/ng-test.mjs`).
