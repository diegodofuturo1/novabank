# ADR-0015: Análise estática e quality gate no SonarCloud

- **Status:** Aceito
- **Data:** 2026-12-10

## Contexto

O CI já barra muita coisa:

- build com warnings como erro e os analisadores do .NET (`AnalysisLevel=latest-recommended`);
- angular-eslint no front;
- testes de unidade, integração, arquitetura, contrato, E2E e mutação.

Faltava uma visão **acumulada** da qualidade: quanto do código novo está coberto, se há duplicação, se apareceu um problema de segurança que um analisador de compilação não vê (_security hotspots_). Faltava também um critério único de "pode mergear" que junte tudo isso. O plano (Fase 5) pede SonarCloud com quality gate e cobertura.

## Decisão

1. **SonarCloud**, a versão hospedada do SonarQube: gratuito para repositório público, sem servidor para manter, comenta direto no PR.
2. **Dois projetos, um por stack:**
   - `novabank` (o projeto que o import do repositório criou): os serviços .NET, pelo **SonarScanner for .NET**, ferramenta local em `dotnet-tools.json`. Ele se pendura no build (`begin` → build → testes → `end`) e analisa cada projeto compilado. `sonar.scanner.scanAll=false` deixa o front fora desse projeto.
   - `novabank-web`: o front, pelo scanner genérico (`SonarSource/sonarqube-scan-action`), configurado em `frontend/sonar-project.properties`.
   - Juntar os dois num só projeto exigiria trocar o scanner do .NET pelo genérico, que analisa C# pior, sem as informações do build.
3. **Cobertura de verdade:**
   - .NET: o coverlet gera OpenCover a partir de **unitários + integração**. As camadas Application, Infrastructure e Api são protegidas pela integração (ADR 0014); contar só os unitários mostraria um número falso.
   - Front: reporter `lcovonly` no `angular.json`.
4. **Quality gate padrão (_Sonar way_), só no código novo:** cobertura ≥ 80%, duplicação ≤ 3%, rating A em bugs, vulnerabilidades e manutenibilidade, hotspots revisados. O passado não precisa ser zerado, e a dívida não cresce.
5. **O gate quebra o CI:** `sonar.qualitygate.wait=true` faz o job esperar o resultado e falhar se o gate reprovar.
6. **Workflow próprio (`sonar`), separado do `dotnet`:** durante a análise, o scanner desliga o `TreatWarningsAsErrors` para conseguir coletar os problemas. O build estrito continua no workflow `dotnet`.
7. **Sem o token, os jobs são pulados com um aviso**, em vez de falhar. Assim o workflow pode existir antes da conta estar pronta, e PRs de forks (que não recebem secrets) não ficam vermelhos.

## Consequências

- **Positivas:**
  - Um critério visível de qualidade em cada PR, com histórico.
  - Cobertura, duplicação e hotspots de segurança, que o build não mede.
  - O que entra novo tem que vir testado (80% nas linhas novas).
- **Negativas:**
  - O backend é compilado e testado duas vezes por PR (`dotnet` e `sonar`): alguns minutos a mais de CI.
  - Dependência de um serviço externo; se o SonarCloud cair, o check falha.
  - Mais um painel para olhar. As regras do Sonar às vezes repetem as do analisador do .NET.
- **Riscos aceitos:** a primeira análise da `main` vai mostrar a dívida acumulada. Ela não bloqueia nada, porque o gate olha só o código novo, e é tratada aos poucos.
