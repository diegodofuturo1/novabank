{{/*
Nome do serviço. No umbrella, cada uso do chart tem um alias (accounts-api, gateway, web...): o alias vira o
.Chart.Name, e é ele que dá nome ao Deployment, ao Service e ao DNS interno (http://accounts-api:8080).
Sem o nome do release na frente: o NovaBank tem um release por namespace, e o nome curto é o mesmo do compose.
*/}}
{{- define "novabank-service.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{/* Rótulos que identificam o pod para o Service (selector). Não podem mudar depois do primeiro deploy. */}}
{{- define "novabank-service.selectorLabels" -}}
app.kubernetes.io/name: {{ include "novabank-service.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end -}}

{{/* Rótulos recomendados do Kubernetes: kubectl, dashboards e ferramentas entendem esses nomes. */}}
{{- define "novabank-service.labels" -}}
{{ include "novabank-service.selectorLabels" . }}
app.kubernetes.io/version: {{ include "novabank-service.tag" . | quote }}
app.kubernetes.io/part-of: novabank
app.kubernetes.io/managed-by: {{ .Release.Service }}
helm.sh/chart: {{ printf "%s-%s" .Chart.Name .Chart.Version | replace "+" "_" | trunc 63 | trimSuffix "-" }}
{{- end -}}

{{/* Caminho de uma pasta gravável → nome válido de volume: /var/cache/nginx → tmp-var-cache-nginx */}}
{{- define "novabank-service.volumeName" -}}
{{- printf "tmp%s" (. | replace "/" "-" | replace "." "-") | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{/* Tag e imagem completa. Aceitam {{ }} (tpl): no umbrella, vêm de global.imageRegistry e global.imageTag. */}}
{{- define "novabank-service.tag" -}}
{{- tpl (.Values.image.tag | toString) . -}}
{{- end -}}

{{- define "novabank-service.image" -}}
{{- printf "%s:%s" (tpl .Values.image.repository .) (include "novabank-service.tag" .) -}}
{{- end -}}
