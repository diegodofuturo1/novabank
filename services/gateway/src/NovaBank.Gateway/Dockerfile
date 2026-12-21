# syntax=docker/dockerfile:1
# Mesmo padrão multi-stage da Accounts API. Contexto de build = raiz do repositório:
#   docker build -f services/gateway/src/NovaBank.Gateway/Dockerfile -t novabank/gateway .

# ---------- Estágio 1: build ----------
# Imagens base com tag (para leitura) e digest (o conteúdo exato). O Dependabot abre um PR quando a imagem da
# tag é republicada com correções, e o build só muda quando esse PR é aceito (Fase 6.3).
FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:2a660309f71c98a08ed4f643fa97af262918c1ceb692121c05b08ad9b5e36e01 AS build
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
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:b0d2fb5222beaf8dd6501192a8cafbef42a04fcfcc72602ecd4c4e756aacc2fb AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "NovaBank.Gateway.dll"]
