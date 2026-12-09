# NovaBank Web (Angular)

SPA do NovaBank: login (simulado até a Fase 3), dashboard com saldo, abertura de conta, depósito e saque, e backoffice para administradores.

## Rodar

Pré-requisitos: Node.js 24 LTS e a [Accounts API](../services/accounts) rodando em `http://localhost:5101`.

```bash
cd frontend
npm install
npm start            # http://localhost:4200 (o proxy encaminha /api para a Accounts API)
```

Para entrar, informe qualquer nome e um CPF válido (ex.: `529.982.247-25`). Escolha **Administrador** para ver o backoffice.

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
│   ├── core/       singletons: cliente da API, interceptors, auth, tema, notificações
│   ├── shared/     reutilizáveis: pipes, validadores, inputs com máscara (CVA), diretivas, UI
│   ├── layout/     shell da área logada (header + navegação responsiva)
│   ├── features/   uma pasta por funcionalidade, cada página carregada sob demanda (lazy)
│   │   ├── auth/       login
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
- **Erros:** o `errorInterceptor` transforma toda falha em `ApiError`. Rede e 5xx viram toast global; 4xx ficam com a tela, que traduz o `code` do ProblemDetails em mensagem.
- **Acessibilidade:** WCAG 2.2 AA verificado com axe-core em todas as telas nos dois temas; Lighthouse 100 em acessibilidade.

> **Windows:** se `ng test` falhar com _"Vitest failed to find the runner"_, o terminal abriu o projeto com a letra do drive em minúscula (`c:\`). Use `npm test`, que corrige isso (ver `scripts/ng-test.mjs`).
