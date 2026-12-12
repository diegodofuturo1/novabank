# ADR-0017: CI por serviço no monorepo

- **Status:** Aceito
- **Data:** 2026-12-12

## Contexto

O workflow `dotnet` compilava a solução inteira e rodava todos os testes a cada PR que tocasse qualquer serviço. Com seis serviços e testes de integração com Testcontainers (Postgres, Kafka, MongoDB, RabbitMQ, Redis), um ajuste num serviço esperava os testes de todos os outros. Era a principal desvantagem de um monorepo (ADR 0001): tudo junto, sem separar o que mudou.

## Decisão

1. **Um job `changes` descobre o que mudou**, com o `dorny/paths-filter`. A saída é a lista de serviços afetados, e um job por serviço roda em paralelo (`matrix` a partir dessa lista).
2. **O que aciona cada serviço:**
   - a pasta do serviço (`services/<x>/**`);
   - o contrato do front com aquela API (`frontend/pacts/novabank-web-<x>-api.json`);
   - tudo o que é compartilhado: `building-blocks/` (inclusive os schemas dos eventos), `*.props`, `global.json`, a solução, `.editorconfig` e o próprio workflow. Mudou algo disso, rodam todos.
3. **Testes de arquitetura em toda mudança .NET.** As regras comparam os serviços entre si e o projeto referencia todos, então ele também funciona como a compilação completa da solução.
4. **Um check final com nome fixo (`dotnet`)** resume os outros. Os jobs da matriz mudam de nome e de quantidade a cada PR, e um job pulado não conta como "passou" para a proteção de branch. É esse check que a proteção de branch deve exigir, quando for ligada.
5. **`dorny/paths-filter` fixado por commit**, pela mesma regra da `trivy-action` (ADR 0016): é uma action de terceiros.
6. **Disparo manual roda todos os serviços.** É a forma de rodar a suíte completa sob demanda.
7. **O front já era separado**: o workflow `frontend` só roda quando `frontend/` muda. Não muda nada aqui.

## Consequências

- **Positivas:**
  - Um PR num serviço testa só esse serviço (mais a arquitetura), em paralelo: resposta mais rápida e menos minutos de CI.
  - Cada serviço tem seu próprio artefato de cobertura e de resultados.
- **Negativas:**
  - O mapa "o que aciona o quê" é mantido à mão. Uma dependência nova entre pastas exige atualizar o filtro, senão um PR pode passar sem rodar o teste que importava.
  - Na `main`, o SonarCloud (Fase 5.4) continua compilando e testando tudo: é a rede de segurança para uma dependência esquecida no filtro.
- **Riscos aceitos:** serviços não referenciam código uns dos outros (os testes de arquitetura garantem isso). Por isso a fronteira por pasta é confiável. Se isso mudar, o filtro precisa acompanhar.
