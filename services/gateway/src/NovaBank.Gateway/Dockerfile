# syntax=docker/dockerfile:1
# Mesmo padrão multi-stage da Accounts API. Contexto de build = raiz do repositório:
#   docker build -f services/gateway/src/NovaBank.Gateway/Dockerfile -t novabank/gateway .

# ---------- Estágio 1: build ----------
# Imagens base com tag (para leitura) e digest (o conteúdo exato). O Dependabot abre um PR quando a imagem da
# tag é republicada com correções, e o build só muda quando esse PR é aceito (Fase 6.3).
FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY building-blocks/NovaBank.ServiceDefaults/NovaBank.ServiceDefaults.csproj building-blocks/NovaBank.ServiceDefaults/
COPY services/gateway/src/NovaBank.Gateway/NovaBank.Gateway.csproj services/gateway/src/NovaBank.Gateway/
RUN dotnet restore services/gateway/src/NovaBank.Gateway/NovaBank.Gateway.csproj

COPY building-blocks/NovaBank.ServiceDefaults/ building-blocks/NovaBank.ServiceDefaults/
COPY services/gateway/src/ services/gateway/src/
RUN dotnet publish services/gateway/src/NovaBank.Gateway/NovaBank.Gateway.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---------- Estágio 2: runtime (chiseled, não-root) ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:2721816bf06e13da5a162a9e3ee759ae475697f75730e25cca647976034896e0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "NovaBank.Gateway.dll"]
