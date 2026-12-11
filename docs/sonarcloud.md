# SonarCloud

O workflow [`sonar`](../.github/workflows/sonar.yml) analisa o código, envia a cobertura e espera o **quality gate** de dois projetos no SonarCloud. Decisões em [ADR 0015](adr/0015-sonarcloud-quality-gate.md).

| Projeto (key)                 | O que analisa          | Scanner                                     | Cobertura                                      |
| ----------------------------- | ---------------------- | ------------------------------------------- | ---------------------------------------------- |
| `diegodofuturo1_novabank`     | serviços .NET          | SonarScanner for .NET (`dotnet-tools.json`) | OpenCover do coverlet (unitários + integração) |
| `diegodofuturo1_novabank-web` | front Angular (`src/`) | `SonarSource/sonarqube-scan-action`         | LCOV do `npm run test:ci`                      |

Enquanto o secret `SONAR_TOKEN` não existir, os jobs são pulados, com um aviso no resumo do workflow.

## Como ativar (uma vez)

1. Entre em [sonarcloud.io](https://sonarcloud.io) com a conta do GitHub e importe a organização `diegodofuturo1` (plano gratuito: o repositório é público).
   - Se a _organization key_ for outra, troque `SONAR_ORGANIZATION` em `.github/workflows/sonar.yml` e `sonar.organization` em `frontend/sonar-project.properties`.
2. O import do repositório já cria o projeto `diegodofuturo1_novabank`, que fica com o backend. Crie o do front com **Analyze new project → create manually**, key `diegodofuturo1_novabank-web`.
   - Projeto criado manualmente nasce com o branch principal chamado `master`. Em **Project → Branches**, renomeie para `main`; senão a análise da `main` vira "branch secundário" e o plano gratuito recusa (`Organization is not allowed to access data from non main branches`).
3. Em cada projeto, **Administration → Analysis Method**: desligue a **Automatic Analysis**. A análise vem do CI; com as duas ligadas, a do CI falha.
4. Em cada projeto, **Administration → New Code**: escolha **Previous version** ou **Number of days** (30). É sobre o código novo que o quality gate cobra.
5. Crie um token em **My Account → Security** (avatar no canto superior direito, ou <https://sonarcloud.io/account/security>) e salve no GitHub como secret do repositório: **Settings → Secrets and variables → Actions → New repository secret**, nome `SONAR_TOKEN`.
6. Rode o workflow `sonar` pela aba **Actions → sonar → Run workflow** na `main`. É a primeira análise, que vira a referência.
   - Na primeira análise de um projeto (ou de um branch recém-renomeado) ainda não há "código novo" para comparar: o gate fica _Not computed_ e o job falha. Rode o workflow de novo; a partir da segunda análise o gate é calculado.

A partir daí, cada merge na `main` gera uma análise, e o workflow falha se o quality gate reprovar.

## Limite do plano gratuito

O plano gratuito analisa **só o branch principal**. PRs e outros branches aparecem como _Not analyzed_, sem decoração no PR. Por isso o workflow roda apenas em `push` na `main` (e manualmente): o gate não barra o merge, ele avisa logo depois dele, e o próximo PR corrige. Barrar no PR exigiria um plano pago.

## Quality gate

O padrão do SonarCloud (_Sonar way_) olha só o **código novo**:

- nenhum bug, vulnerabilidade ou _code smell_ acima do nível tolerado (rating A);
- todo _security hotspot_ revisado;
- **cobertura ≥ 80%** e **duplicação ≤ 3%** nas linhas novas.

Avaliar só o código novo é o que torna o gate aplicável a um projeto que já existe: ninguém precisa zerar o passado para começar, e a dívida não cresce.
