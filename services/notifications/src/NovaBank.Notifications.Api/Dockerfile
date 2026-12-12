# syntax=docker/dockerfile:1
# Build multi-stage (mesmo modelo das outras APIs). Contexto de build = raiz do repositório:
#   docker build -f services/notifications/src/NovaBank.Notifications.Api/Dockerfile -t novabank/notifications-api .

# ---------- Estágio 1: build ----------
# Imagens base com tag (para leitura) e digest (o conteúdo exato). O Dependabot abre um PR quando a imagem da
# tag é republicada com correções, e o build só muda quando esse PR é aceito (Fase 6.3).
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY building-blocks/NovaBank.ServiceDefaults/NovaBank.ServiceDefaults.csproj building-blocks/NovaBank.ServiceDefaults/
COPY building-blocks/NovaBank.Contracts/NovaBank.Contracts.csproj building-blocks/NovaBank.Contracts/
COPY building-blocks/NovaBank.Messaging/NovaBank.Messaging.csproj building-blocks/NovaBank.Messaging/
COPY services/notifications/src/NovaBank.Notifications.Api/NovaBank.Notifications.Api.csproj services/notifications/src/NovaBank.Notifications.Api/
RUN dotnet restore services/notifications/src/NovaBank.Notifications.Api/NovaBank.Notifications.Api.csproj

COPY building-blocks/ building-blocks/
COPY services/notifications/src/ services/notifications/src/
RUN dotnet publish services/notifications/src/NovaBank.Notifications.Api/NovaBank.Notifications.Api.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---------- Estágio 2: runtime (chiseled: sem shell, usuário não-root) ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:2721816bf06e13da5a162a9e3ee759ae475697f75730e25cca647976034896e0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "NovaBank.Notifications.Api.dll"]
