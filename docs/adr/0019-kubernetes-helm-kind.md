# ADR-0019: Kubernetes com Helm e kind

- **Status:** Aceito
- **Data:** 2026-12-12

## Contexto

Até a Fase 6, o NovaBank rodava completo só no docker compose. As imagens já são publicadas no GHCR (Fase 6.1) e
versionadas (Fase 6.3). Falta o ambiente em que microsserviços costumam rodar: o Kubernetes, com sondas de saúde,
limites de recursos, configuração e segredos separados do código, e um ponto de entrada (Ingress).

A Fase 7 foi dividida em três partes: 7.1 (este ADR) põe o sistema no cluster; 7.2 trata da alta disponibilidade
(réplicas, PDB, HPA, KEDA); 7.3, do deploy contínuo (Argo CD).

## Decisão

1. **Cluster local com o kind** (Kubernetes in Docker), com a versão do nó fixada por digest. Roda igual na máquina e no
   runner do GitHub Actions. Minikube e k3d resolveriam o mesmo; o kind é o que o próprio projeto Kubernetes usa nos
   seus testes.
2. **Helm, com um chart genérico e um umbrella chart.**
   - `novabank-service`: o molde de um serviço (Deployment, Service, ConfigMap). Os 7 serviços são parecidos demais
     para ter 7 charts; o que muda entre eles é só valor.
   - `novabank`: inclui o `novabank-service` 7 vezes (um alias por serviço) e os recursos do sistema (Ingress, Secret,
     infraestrutura). Um `helm upgrade` instala ou atualiza tudo.
   - Os valores aceitam `{{ }}` (`tpl`): registro, tag da imagem e endereços públicos vêm de `global`, uma vez só.
3. **Infraestrutura no cluster só para o ambiente local e o CI** (`infra.enabled`). Postgres, Mongo, Redis, Kafka,
   RabbitMQ, Keycloak e Mailpit, um pod cada, com manifestos simples e as mesmas imagens do docker compose. Sem charts
   de terceiros: a Bitnami, a fonte mais usada deles, restringiu o catálogo gratuito em 2025. Em produção,
   `infra.enabled=false` e serviços gerenciados (Fase 9) ou operadores (CloudNativePG, Strimzi). Os nomes que os
   serviços usam (`postgres`, `kafka`...) continuam os mesmos.
4. **Ingress com o Traefik.** O ingress-nginx, o controlador mais comum até 2025, foi aposentado pelo Kubernetes em
   março de 2026. As rotas usam o recurso `Ingress` padrão, e não os recursos próprios do Traefik: trocar de
   controlador não exige reescrevê-las. O sucessor do Ingress é a Gateway API, que o Traefik também atende; a migração
   fica para quando houver necessidade (divisão de tráfego, por exemplo).
   - Um host para o app (`/` → front, `/api` e `/hubs` → gateway: mesma origem, sem CORS), um para o Keycloak e um
     para o Mailpit. Todos em `*.localhost`, que o navegador resolve sozinho.
5. **Configuração em ConfigMap, senhas em Secret.**
   - As senhas ficam no Secret `novabank-credentials` e chegam aos pods por `secretKeyRef`. A connection string é
     montada no próprio pod com `$(POSTGRES_PASSWORD)`: nenhum manifesto de Deployment carrega senha.
   - O Secret é criado pelo chart só no ambiente local (`credentials.create`), com as senhas de desenvolvimento. Em
     outros ambientes ele vem de fora, do External Secrets lendo um cofre (AWS Secrets Manager, Fase 9). O Sealed
     Secrets foi descartado: ele guarda segredo criptografado no repositório, e um cofre central é o padrão na AWS.
   - Um hash do ConfigMap fica no pod: configuração nova recria os pods.
6. **As três sondas em todo serviço com HTTP.**
   - `startup` em `/health/live`: dá até 60 s para subir, sem que a liveness mate o pod no meio da subida.
   - `liveness` em `/health/live`, sem consultar dependências: se o banco cair, reiniciar a API não resolve.
   - `readiness` em `/health/ready`, com as dependências: falhou, o pod sai do Service, mas não é reiniciado.
   - O gateway não tem dependências próprias; o front responde `/healthz`. O fraud-worker não tem HTTP e fica sem
     sondas até a 7.2.
7. **Ordem de subida por initContainers**: esperar o Postgres, o RabbitMQ e os tópicos do Kafka. Os serviços já
   tentam de novo sozinhos. Mas, sem a espera, o pod reiniciaria em ciclo, e o Kubernetes espera cada vez mais entre
   tentativas. Além disso, um consumidor que assina um tópico inexistente só o enxerga na próxima atualização de
   metadados, até 5 minutos depois. Os tópicos são criados por um Job, com o nome derivado da lista de tópicos.
8. **Seguro por padrão nos serviços.** Usuário sem root e com UID explícito, sem escalada de privilégio, sem
   capabilities, seccomp `RuntimeDefault`, sistema de arquivos somente leitura (as pastas graváveis viram `emptyDir`)
   e sem token da API do Kubernetes no pod. A infraestrutura local usa as imagens oficiais como são, porque elas sobem
   como root para ajustar permissões.
9. **`enableServiceLinks: false`** em todos os pods. O Kubernetes cria variáveis como `KAFKA_PORT=tcp://…` para cada
   Service do namespace. A imagem do Kafka lê qualquer `KAFKA_*` como configuração, e o broker não subiria.
10. **Uma fonte para o realm e o init do Postgres.** Os arquivos ficam em `helm/novabank/files/`, porque o Helm só
    lê arquivos de dentro do chart. O docker compose passou a montá-los de lá.
11. **O CI sobe o cluster de verdade** (workflow `k8s`). Ele faz `helm lint`, valida os manifestos contra o schema
    da API com o kubeconform e constrói as 7 imagens do commit (com o cache do workflow `images`). Depois carrega as
    imagens no nó do kind, roda o mesmo `up.sh` do ambiente local, faz um smoke test pelo Ingress e executa os testes
    E2E contra o cluster. O workflow roda quando muda `infra/k8s`, um Dockerfile ou a configuração do nginx do front.

## Consequências

- **Positivas:**
  - O sistema inteiro sobe com um comando, igual na máquina e no CI. O E2E prova que ele funciona no cluster, não só
    no compose.
  - O que muda por ambiente está num só lugar (`values.yaml`), e um serviço novo custa um bloco de valores.
  - A base está pronta para a 7.2 (réplicas e autoscaling são valores do mesmo chart) e para a 7.3 (o Argo CD aplica
    este chart).
- **Negativas:**
  - Duas formas de subir o sistema: o docker compose continua sendo o dia a dia (debug, hot reload), e o cluster
    valida a forma de produção. Uma variável nova num serviço precisa entrar nos dois.
  - O workflow `k8s` é o mais lento do repositório (imagens + cluster + E2E). Por isso roda só quando muda o que ele
    cobre.
  - As versões das imagens da infraestrutura em `values.yaml` não são atualizadas pelo Dependabot.
- **Riscos aceitos:**
  - Os serviços ainda aplicam as migrações do banco ao subir. Com uma réplica, tudo bem. Com várias (7.2), duas
    poderiam migrar ao mesmo tempo, e a migração passa para um Job antes do deploy.
  - O Kafka local tem um broker e fator de replicação 1: perder o disco é perder os eventos. Aceitável fora de
    produção.
