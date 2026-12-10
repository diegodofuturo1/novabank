# ADR-0013: Testes E2E com Playwright contra a stack inteira

- **Status:** Aceito
- **Data:** 2026-12-10

## Contexto

Os outros níveis da pirâmide provam cada peça separadamente:

- unidade e integração com Testcontainers, por serviço;
- arquitetura (ADR 0011);
- contrato, entre o front e as APIs e entre produtores e consumidores de eventos (ADR 0012).

Nenhum deles prova o sistema montado. Ficam de fora:

- o login real no Keycloak;
- o gateway na frente;
- a saga atravessando Kafka, antifraude e Accounts;
- o extrato projetado no MongoDB;
- a notificação chegando pelo RabbitMQ e pelo SignalR.

Uma configuração errada entre peças (rota do gateway, proxy do front, URL do Keycloak) passa em todos os outros testes. O plano do projeto pede E2E da jornada "login → transferência → extrato", rodando no pipeline.

## Decisão

1. **Playwright com TypeScript**, num projeto próprio em `tests/e2e/`, com o seu `package.json`, porque não é código do front nem de um serviço.
2. **Nada simulado.** O teste roda num Chromium contra:
   - o front servido pelo `ng serve`;
   - o gateway;
   - os microsserviços em container (`docker compose --profile apps`);
   - a infraestrutura real.
3. **Login pela página do Keycloak**, num projeto `setup`, uma vez por usuário. Os cookies da sessão são salvos com `storageState`, e os testes reaproveitam o SSO.
   - Não usamos _password grant_ para pegar token: seria abrir no realm um fluxo que a SPA não usa (e que foi recusado).
   - O token do app não é salvo: o `angular-auth-oidc-client` o guarda no `sessionStorage`, e cada teste faz a troca do código como em produção.
4. **Poucos cenários, só jornadas que nenhum outro nível cobre:**
   - transferência concluída, conferindo saldo, extrato e notificação dos dois lados;
   - transferência recusada pelo antifraude, conferindo o motivo na tela, o saldo intacto e o aviso.

   Validações de formulário e mensagens de erro ficam nos testes de componente; o formato das respostas fica no Pact.

5. **Determinismo sem limpar o banco:**
   - o setup abre a conta só se ela não existir;
   - os valores têm centavos aleatórios, que identificam os lançamentos da execução;
   - a consistência eventual é esperada com `expect(...).toPass()` e prazo, nunca com `sleep`.
6. **Em série (1 worker):** os testes compartilham os usuários do realm de desenvolvimento. Paralelizar exigiria um usuário por worker.
7. **Page Objects** em `tests/e2e/pages/`. Os seletores são por papel e nome acessível (`getByRole`, `getByLabel`), aproveitando a acessibilidade do front.
8. **Preflight no setup:** antes de tudo, confere que as rotas do gateway respondem 401 pelo proxy do front. Um `ng serve` antigo ou a stack fora do ar falham na hora, com uma mensagem que diz o que fazer.
9. **CI** (`.github/workflows/e2e.yml`):
   - roda quando muda o front, um serviço, a infra Docker ou os próprios testes;
   - cancela a execução anterior do mesmo PR;
   - retry 1 com trace (flaky fica visível no relatório);
   - publica o relatório HTML e, na falha, os logs dos containers.

## Consequências

- **Positivas:**
  - a jornada principal do banco é verificada de ponta a ponta a cada mudança relevante;
  - uma falha vem com trace: DOM, screenshots, rede e console de cada passo.
- **Negativas:**
  - é o job mais lento do CI, porque faz o build das 6 imagens .NET e sobe a infraestrutura;
  - depende de containers saudáveis, e uma falha pode ser de ambiente, não de código. O preflight e os logs do compose ajudam a separar uma coisa da outra.
- **Riscos aceitos:** os dados se acumulam no ambiente local (contas com saldo crescente), sem efeito nos testes. No CI, o ambiente nasce limpo a cada execução.
