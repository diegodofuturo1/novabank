# ADR-0018: Atualização de dependências (Dependabot) e releases automáticos (release-please)

- **Status:** Aceito
- **Data:** 2026-12-12

## Contexto

Duas coisas ainda dependiam de alguém lembrar:

- **Atualizar dependências.** Os pacotes (NuGet, npm), as imagens base dos Dockerfiles e as actions dos workflows envelhecem. A Fase 6.1 mostrou o custo: uma imagem base parada há dois meses trouxe 33 CVEs, e a imagem .NET carrega uma falha da `glibc` que só some quando a Microsoft republicar a base.
- **Versionar.** As imagens tinham só `sha-<commit>` e `latest`, e não havia CHANGELOG. "O que mudou desde a última versão?" exigia ler o `git log`.

Os commits já seguem Conventional Commits desde a Fase 0 (commitlint), o que permite derivar a versão e o CHANGELOG dos próprios commits.

## Decisão

1. **Dependabot semanal** (segunda, 6h) para NuGet, npm (front, raiz e E2E), imagens Docker e GitHub Actions.
   - Minor e patch agrupados num PR por ecossistema; major em PR próprio, porque costuma quebrar e merece revisão.
   - Os pacotes do Angular andam juntos (grupo `angular`), inclusive no major: só funcionam na mesma versão.
   - Mensagens `build(deps)` e `ci(deps)`, no padrão do repositório. O commitlint ignora commits do Dependabot: o corpo traz linhas longas geradas que reprovariam nas regras de tamanho.
   - Exceções explícitas: MediatR fica na 12.x (da 13 em diante a licença é comercial), e o major do .NET nas imagens é uma migração planejada, não rotina.
   - O major da plataforma é ignorado: .NET (imagens `dotnet/*` e pacotes `Microsoft.*`, `System.*`, `Npgsql*`), Node, o TypeScript do front e o xunit. Cada um é uma migração planejada, num PR próprio. A primeira versão da regra usava o nome `mcr.microsoft.com/dotnet/*` e não casava: o Dependabot nomeia a imagem sem o registro (`dotnet/sdk`).
2. **Imagens base fixadas por tag + digest** (`aspnet:10.0-noble-chiseled@sha256:…`). A tag diz a intenção; o digest, o conteúdo exato. Quando a mesma tag é republicada com correções, o digest muda e o Dependabot abre o PR. O build só muda quando esse PR é aceito e passa no Trivy: reprodutível e, ainda assim, atualizado.
3. **release-please** a cada merge na `main`:
   - Mantém aberto um PR de release com o `CHANGELOG.md` e a versão (`version.txt`, `.release-please-manifest.json`). Mergear esse PR cria a tag `vX.Y.Z` e o GitHub Release.
   - Uma versão para o repositório todo (`release-type: simple`): o NovaBank é entregue como um sistema, e versões por serviço só valeriam a pena com times e ciclos de entrega separados.
   - Começa em `0.5.0` (Fases 0 a 5) e segue as regras do SemVer antes do 1.0: `feat` sobe o minor, `fix`/`perf`/`build` sobem o patch, e uma quebra de compatibilidade sobe o minor (`bump-minor-pre-major`). O 1.0 fica para quando houver um ambiente de produção.
   - O CHANGELOG mostra funcionalidades, correções, desempenho e dependências; `ci`, `docs`, `test`, `refactor` e `chore` ficam ocultos e não geram release sozinhos.
   - `bootstrap-sha`: o histórico anterior a esta fase não entra no primeiro CHANGELOG.
4. **As imagens recebem a versão por promoção, não por rebuild.** Quando um release é criado, o job `tag-images` aponta `X.Y.Z` e `X.Y` para o mesmo manifesto da `latest` (`docker buildx imagetools create`). A imagem versionada é, byte a byte, a que passou pelo CI.
5. **Arquivos gerados fora do Prettier** (`CHANGELOG.md`, `.release-please-manifest.json`): o formato é do release-please, e o `format:check` não pode reprovar o PR seguinte por causa deles.

## Consequências

- **Positivas:**
  - Correções de segurança nas dependências e nas imagens base chegam como PR, já testadas pelo CI.
  - Cada versão tem CHANGELOG, tag e imagens com o mesmo número.
  - O padrão de commits deixa de ser só convenção: ele decide a versão.
- **Negativas:**
  - Um fluxo de PRs toda semana para revisar e mergear.
  - O PR de release é criado com o `GITHUB_TOKEN`, e eventos gerados por esse token não disparam outros workflows: o PR de release não roda CI. Ele só muda o CHANGELOG e a versão, mas, se a proteção de branch exigir checks, vai precisar de um token próprio (GitHub App) ou de um ajuste na regra.
  - Exige ligar **Settings → Actions → General → Allow GitHub Actions to create and approve pull requests**.
- **Riscos aceitos:** o `tag-images` promove a `latest` do momento do release. Se um merge com mudança de serviço e o merge do PR de release acontecerem quase juntos, a `latest` pode ainda ser a anterior. O CHANGELOG e o `sha-<commit>` continuam rastreáveis; no deploy (Fase 7), a referência é o digest.
