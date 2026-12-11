# ADR-0016: Imagens Docker, scan com Trivy e registro no GHCR

- **Status:** Aceito
- **Data:** 2026-12-11

## Contexto

Os seis serviços .NET já tinham Dockerfiles multi-stage com runtime _chiseled_ desde as fases 1 a 4, mas ninguém montava essas imagens fora da máquina de quem desenvolve. Faltavam três coisas para que um deploy fosse possível (Fase 6 do plano):

- uma imagem do front;
- um lugar para guardar as imagens (registro);
- uma barreira contra vulnerabilidades conhecidas nas imagens: o SonarCloud olha o código, não o sistema operacional nem os pacotes que vão dentro do container.

O front tinha um obstáculo: o endereço do Keycloak estava compilado no JavaScript (`AUTH_AUTHORITY`). Uma imagem assim só serve para um ambiente.

O CD (deploy em `dev` e `prod`) depende de um cluster Kubernetes, que nasce na Fase 7. Ele fica para lá.

## Decisão

1. **Workflow `images`, uma matriz com as 7 imagens** (6 serviços e o front), em paralelo e com `fail-fast: false`: uma imagem reprovada não esconde o resultado das outras.
2. **Em PR: monta e escaneia, sem publicar. Na `main`: publica se o scan passar.** O PR já mostra se uma dependência nova trouxe uma vulnerabilidade, antes do merge.
3. **Trivy, reprovando HIGH e CRITICAL com correção disponível** (`ignore-unfixed`). Uma vulnerabilidade sem correção não tem ação possível além de esperar; bloquear por ela travaria tudo sem ganho. Exceções aceitas vão no `.trivyignore`, com motivo e data para rever. A primeira foi a CVE-2026-136270 (`glibc`) nas imagens .NET: ela exige um programa _setuid_, que a base chiseled não tem, e sem `apt` só a Microsoft pode atualizar o pacote.
4. **A action do Trivy é fixada por commit, não por tag.** Em 2026, tags da `trivy-action` foram sequestradas para distribuir código malicioso. Uma tag pode ser movida para outro commit; um commit, não. As actions oficiais do GitHub e do Docker continuam por tag major (`@v4`), e o Dependabot (Fase 6.3) as atualiza.
5. **GHCR (GitHub Container Registry)**: mesmo login do repositório, publicação com o `GITHUB_TOKEN` (sem secret novo), gratuito para repositório público. O ECR entra na Fase 9, com a AWS.
6. **Tags `sha-<commit>` e `latest`.** O deploy usa sempre a `sha-<commit>`: ela é imutável e diz exatamente qual código está rodando. `latest` é só conveniência para rodar local. O versionamento semântico chega com o release-please (Fase 6.3).
7. **Front: nginx sem root servindo os estáticos, com configuração em tempo de execução.**
   - A base é a imagem oficial `nginx:1.30-alpine`, ajustada para rodar como o usuário `nginx`. A variante `nginx-unprivileged` estava meses atrasada nas correções do nginx: o primeiro scan achou 33 CVEs nela.
   - O build faz `apk upgrade`, para aplicar as correções do Alpine que saem antes de a imagem base ser republicada.
   - O CI sobe o container do front e confere `/healthz`, `/config.json` e uma rota da SPA (os serviços .NET precisam de banco e Kafka para subir, então ficam só com build e scan).
   - O `main.ts` baixa `/config.json` antes de iniciar o Angular (`core/config/runtime-config.ts`).
   - No `ng serve`, o arquivo vem de `public/config.json`.
   - Na imagem, o nginx gera a resposta da variável de ambiente `AUTH_AUTHORITY` (template do próprio nginx).
   - Assim a mesma imagem roda em qualquer ambiente.
8. **Cache de camadas no GitHub Actions** (`type=gha`, um escopo por imagem). O restore do NuGet e do npm só roda de novo quando as dependências mudam.

## Consequências

- **Positivas:**
  - Cada merge na `main` deixa as 7 imagens publicadas e rastreáveis até o commit.
  - Vulnerabilidade conhecida com correção não chega ao registro.
  - O front deixa de ter endereço de ambiente no código.
- **Negativas:**
  - Mais um workflow e alguns minutos de CI nos PRs que mexem em serviços ou no front.
  - Pacotes novos no GHCR nascem privados: na primeira publicação, é preciso torná-los públicos na página do pacote, se quiser baixar sem login.
  - O front faz uma requisição a mais (`/config.json`) antes de aparecer.
- **Riscos aceitos:** o banco de vulnerabilidades do Trivy muda todo dia. Um PR pode ficar vermelho por uma CVE publicada hoje numa imagem base que não mudou. A correção é atualizar a base ou registrar a exceção no `.trivyignore`.
