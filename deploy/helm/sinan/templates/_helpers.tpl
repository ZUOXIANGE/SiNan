{{- define "sinan.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{- define "sinan.fullname" -}}
{{- if .Values.fullnameOverride -}}
{{- .Values.fullnameOverride | trunc 63 | trimSuffix "-" -}}
{{- else -}}
{{- printf "%s-%s" .Release.Name (include "sinan.name" .) | trunc 63 | trimSuffix "-" -}}
{{- end -}}
{{- end -}}

{{- define "sinan.labels" -}}
helm.sh/chart: {{ printf "%s-%s" .Chart.Name .Chart.Version | replace "+" "_" | trunc 63 | trimSuffix "-" }}
app.kubernetes.io/name: {{ include "sinan.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/version: {{ .Chart.AppVersion | quote }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end -}}

{{- define "sinan.selectorLabels" -}}
app.kubernetes.io/name: {{ include "sinan.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end -}}

{{- define "sinan.serviceAccountName" -}}
{{- if .Values.serviceAccount.create -}}
{{- default (include "sinan.fullname" .) .Values.serviceAccount.name -}}
{{- else -}}
{{- default "default" .Values.serviceAccount.name -}}
{{- end -}}
{{- end -}}

{{- define "sinan.webapi.image" -}}
{{- printf "%s:%s" .Values.image.webapi.repository (.Values.image.webapi.tag | default .Chart.AppVersion) -}}
{{- end -}}

{{- define "sinan.worker.image" -}}
{{- printf "%s:%s" .Values.image.worker.repository (.Values.image.worker.tag | default .Chart.AppVersion) -}}
{{- end -}}

{{- define "sinan.portal.image" -}}
{{- printf "%s:%s" .Values.image.portal.repository (.Values.image.portal.tag | default .Chart.AppVersion) -}}
{{- end -}}

{{- define "sinan.secretName" -}}
{{- if .Values.jwt.existingSecret -}}
{{- .Values.jwt.existingSecret -}}
{{- else -}}
{{- printf "%s-secrets" (include "sinan.fullname" .) -}}
{{- end -}}
{{- end -}}
