# syntax=docker/dockerfile:1
# Imagem do front: o Node só existe no estágio de build; a imagem final é um nginx servindo arquivos estáticos.
# Contexto de build = pasta frontend:
#   docker build -t novabank/web frontend
#   docker run -p 4200:8080 -e AUTH_AUTHORITY=http://localhost:8080/realms/novabank novabank/web

# ---------- Estágio 1: build ----------
# Imagens base com tag (para leitura) e digest (o conteúdo exato). O Dependabot abre um PR quando a imagem da
# tag é republicada com correções, e o build só muda quando esse PR é aceito (Fase 6.3).
FROM node:26-alpine@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS build
WORKDIR /app

# Dependências primeiro: esta camada fica em cache enquanto o package-lock.json não mudar
COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npx ng build

# ---------- Estágio 2: runtime ----------
# nginx oficial (Alpine), ajustado para rodar sem root. A variante nginx-unprivileged demorava a receber as
# correções do nginx; a oficial é republicada logo. O que muda para rodar sem root:
# - escuta na 8080 (portas abaixo de 1024 exigem root): está no default.conf.template;
# - o arquivo de PID vai para /tmp e sai a diretiva "user" (só faz sentido quando o processo nasce como root);
# - o usuário nginx (uid 101) passa a poder gravar o cache e o conf.d (onde o template é gerado ao subir).
# O apk upgrade aplica as correções de segurança dos pacotes do Alpine já disponíveis (o Trivy do CI
# reprova o que tiver correção).
FROM nginx:1.31-alpine@sha256:25a0ee122bb000ec1286aa01f6dd34c8e01fb1a2c730e723398c513093cdc2c8 AS runtime
RUN apk upgrade --no-cache \
    && sed -i -e 's|^pid .*|pid /tmp/nginx.pid;|' -e '/^user /d' /etc/nginx/nginx.conf \
    && chown -R nginx:nginx /var/cache/nginx /etc/nginx/conf.d
USER 101

COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY nginx/security-headers.conf /etc/nginx/snippets/security-headers.conf
# O public/config.json (de desenvolvimento) vem junto, mas o location /config.json do nginx tem precedência
COPY --from=build /app/dist/novabank-web/browser /usr/share/nginx/html

# Valor padrão para rodar local; em cada ambiente o deploy define o seu
ENV AUTH_AUTHORITY=http://localhost:8080/realms/novabank
EXPOSE 8080
