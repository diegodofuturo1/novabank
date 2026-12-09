# syntax=docker/dockerfile:1
# Build multi-stage (mesmo modelo das outras APIs). Contexto de build = raiz do repositório:
#   docker build -f services/notifications/src/NovaBank.Notifications.Api/Dockerfile -t novabank/notifications-api .

# ---------- Estágio 1: build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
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
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "NovaBank.Notifications.Api.dll"]
