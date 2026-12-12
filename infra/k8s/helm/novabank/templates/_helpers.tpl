{{/* Rótulos de um componente da infraestrutura. Uso: include "novabank.labels" (list . "postgres") */}}
{{- define "novabank.selectorLabels" -}}
app.kubernetes.io/name: {{ index . 1 }}
app.kubernetes.io/instance: {{ (index . 0).Release.Name }}
{{- end -}}

{{- define "novabank.labels" -}}
{{ include "novabank.selectorLabels" . }}
app.kubernetes.io/part-of: novabank
app.kubernetes.io/component: infra
app.kubernetes.io/managed-by: {{ (index . 0).Release.Service }}
helm.sh/chart: {{ printf "%s-%s" (index . 0).Chart.Name (index . 0).Chart.Version }}
{{- end -}}

{{/* Variável de ambiente lida do Secret de credenciais. Uso: include "novabank.secretEnv" (list "POSTGRES_PASSWORD" "postgres-password") */}}
{{- define "novabank.secretEnv" -}}
- name: {{ index . 0 }}
  valueFrom:
    secretKeyRef:
      name: novabank-credentials
      key: {{ index . 1 }}
{{- end -}}

{{/* Disco persistente de um StatefulSet. Uso: include "novabank.volumeClaim" (list . "2Gi") */}}
{{- define "novabank.volumeClaim" -}}
- metadata:
    name: data
  spec:
    accessModes: [ReadWriteOnce]
    {{- with (index . 0).Values.infra.storageClass }}
    storageClassName: {{ . }}
    {{- end }}
    resources:
      requests:
        storage: {{ index . 1 }}
{{- end -}}
