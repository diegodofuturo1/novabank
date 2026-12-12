#!/usr/bin/env bash
# Sobe o NovaBank num cluster Kubernetes local (kind). Idempotente: rodar de novo só atualiza o que mudou.
#   npm run k8s:up                                  imagens publicadas no GHCR (latest)
#   npm run k8s:up -- --set global.imageTag=0.6.0   uma versão (release-please, Fase 6.3)
# Os argumentos extras vão para o helm upgrade. O CI usa o mesmo script com as imagens que acabou de construir.
# Requer: Docker, kind e helm. Depois: http://novabank.localhost (usuários em infra/k8s/README.md).
set -euo pipefail
cd "$(dirname "$0")"

CLUSTER=novabank
TRAEFIK_CHART_VERSION=43.2.0

# 1) Cluster: um container Docker que é um nó Kubernetes completo
if ! kind get clusters | grep -qx "$CLUSTER"; then
  kind create cluster --config kind-config.yaml
fi
kubectl config use-context "kind-$CLUSTER" > /dev/null

# 2) Ingress controller: a porta de entrada (porta 80 da máquina → Traefik → serviços)
helm repo add traefik https://traefik.github.io/charts --force-update > /dev/null
helm upgrade --install traefik traefik/traefik --version "$TRAEFIK_CHART_VERSION" \
  --namespace traefik --create-namespace -f traefik-values.yaml --wait

# 3) NovaBank: empacota o chart de serviço para o umbrella e instala tudo num namespace próprio.
# --wait: só termina quando todos os pods estiverem prontos (readiness), ou falha no timeout.
helm dependency build helm/novabank > /dev/null
helm upgrade --install novabank helm/novabank \
  --namespace novabank --create-namespace \
  --wait --timeout 15m "$@"

kubectl get pods --namespace novabank
