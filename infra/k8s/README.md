# NovaBank no Kubernetes

O sistema inteiro (7 serviços + infraestrutura) num cluster local com o [kind](https://kind.sigs.k8s.io), instalado
por um Helm chart. O CI sobe este mesmo cluster a cada mudança aqui e roda os testes E2E contra ele (workflow `k8s`).
Decisões: [ADR 0019](../../docs/adr/0019-kubernetes-helm-kind.md).

## Subir

Requer Docker, [kind](https://kind.sigs.k8s.io/docs/user/quick-start/#installation) e [helm](https://helm.sh/docs/intro/install/) (v4).

```bash
npm run k8s:up      # cria o cluster, instala o Traefik e o NovaBank (5 a 10 min na primeira vez)
npm run k8s:down    # apaga o cluster inteiro, com os dados
```

| Endereço                       | O que é                                                  |
| ------------------------------ | -------------------------------------------------------- |
| http://novabank.localhost      | o app (login com `ana`, `bruno` ou `carla`, `Senha@123`) |
| http://auth.novabank.localhost | Keycloak (console em `/admin`, `admin`/`admin`)          |
| http://mail.novabank.localhost | Mailpit: os e-mails que o Notifications enviou           |

Todo navegador resolve `*.localhost` para a própria máquina: não precisa mexer no arquivo hosts. A porta 80 precisa
estar livre (o kind liga a porta 80 da máquina ao Ingress do cluster).

**Imagens:** por padrão, as do GHCR (`latest`). Os pacotes do GHCR nascem privados: torne-os públicos (Package
settings → Change visibility) ou crie um Secret `docker-registry` e passe `--set <serviço>.imagePullSecrets={nome}`.
Uma versão específica: `npm run k8s:up -- --set global.imageTag=0.6.0`.

## Como está organizado

```
infra/k8s/
├── kind-config.yaml        o cluster: 1 nó, porta 80 → Traefik
├── traefik-values.yaml     o controlador de Ingress
├── up.sh                   cluster + Traefik + helm upgrade --install
└── helm/
    ├── novabank-service/   chart genérico de UM serviço: Deployment, Service, ConfigMap
    └── novabank/           umbrella: os 7 serviços (o chart acima, 7 vezes) + infra + Ingress + Secret
        ├── values.yaml     tudo que muda por ambiente
        ├── files/          realm do Keycloak e init do Postgres (o docker compose lê daqui também)
        └── templates/      Ingress, Secret e a infra (Postgres, Mongo, Redis, Kafka, RabbitMQ, Keycloak, Mailpit)
```

```
navegador ──► :80 ──► Traefik (Ingress)
                        ├── novabank.localhost/        ──► web (nginx + Angular)
                        ├── novabank.localhost/api     ──► gateway ──► accounts-api, transfers-api,
                        ├── novabank.localhost/hubs    ──► gateway      statement-api, notifications-api
                        ├── auth.novabank.localhost    ──► keycloak
                        └── mail.novabank.localhost    ──► mailpit
```

## Comandos úteis

```bash
kubectl get pods -n novabank -w                       # acompanhar a subida
kubectl logs -n novabank deploy/transfers-api -f      # logs de um serviço
kubectl describe pod -n novabank <pod>                # por que um pod não sobe (eventos no fim)
kubectl rollout restart -n novabank deploy/gateway    # recriar os pods de um serviço
helm template novabank infra/k8s/helm/novabank        # ver os manifestos que o chart gera, sem instalar
```

## O que cada serviço recebe

| Recurso         | Para quê                                                                                  |
| --------------- | ----------------------------------------------------------------------------------------- |
| Deployment      | quantos pods, qual imagem, como atualizar (rolling update sem indisponibilidade)          |
| Service         | nome DNS estável (`http://accounts-api:8080`) que distribui entre os pods prontos         |
| ConfigMap       | configuração não secreta, como variáveis de ambiente (`Kafka__BootstrapServers`...)       |
| Secret          | senhas (`novabank-credentials`), lidas por `secretKeyRef` e montadas na connection string |
| Sondas          | startup (subiu?), liveness (travou? reinicia), readiness (pronto? recebe tráfego)         |
| requests/limits | o que o nó reserva para o pod e o teto de memória                                         |
| initContainers  | esperar o Postgres, o RabbitMQ e os tópicos do Kafka antes de subir a aplicação           |
| securityContext | sem root, sem privilégios, sistema de arquivos somente leitura                            |

Réplicas, PodDisruptionBudget e autoscaling (HPA e KEDA) entram na Fase 7.2; o deploy contínuo (Argo CD), na 7.3.
