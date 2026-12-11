# syntax=docker/dockerfile:1
# Imagem do front: o Node só existe no estágio de build; a imagem final é um nginx servindo arquivos estáticos.
# Contexto de build = pasta frontend:
#   docker build -t novabank/web frontend
#   docker run -p 4200:8080 -e AUTH_AUTHORITY=http://localhost:8080/realms/novabank novabank/web

# ---------- Estágio 1: build ----------
FROM node:24-alpine AS build
WORKDIR /app

# Dependências primeiro: esta camada fica em cache enquanto o package-lock.json não mudar
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npx ng build

# ---------- Estágio 2: runtime ----------
# nginx-unprivileged: roda como usuário não-root e escuta na 8080 (portas abaixo de 1024 exigem root)
FROM nginxinc/nginx-unprivileged:1.30-alpine AS runtime

# A tag da imagem base é republicada de tempos em tempos, mas os pacotes do Alpine recebem correção antes.
# O upgrade aplica as correções de segurança já disponíveis (o Trivy do CI reprova o que tiver correção).
# Precisa de root só para isso; depois volta ao usuário sem privilégio da imagem (uid 101).
USER root
RUN apk upgrade --no-cache
USER 101

COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY nginx/security-headers.conf /etc/nginx/snippets/security-headers.conf
# O public/config.json (de desenvolvimento) vem junto, mas o location /config.json do nginx tem precedência
COPY --from=build /app/dist/novabank-web/browser /usr/share/nginx/html

# Valor padrão para rodar local; em cada ambiente o deploy define o seu
ENV AUTH_AUTHORITY=http://localhost:8080/realms/novabank
EXPOSE 8080
