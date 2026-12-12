# syntax=docker/dockerfile:1
# Build multi-stage: o SDK (pesado) só existe no estágio de build; a imagem final leva apenas o runtime.
# Contexto de build = raiz do repositório:
#   docker build -f services/accounts/src/NovaBank.Accounts.Api/Dockerfile -t novabank/accounts-api .

# ---------- Estágio 1: build ----------
# Imagens base com tag (para leitura) e digest (o conteúdo exato). O Dependabot abre um PR quando a imagem da
# tag é republicada com correções, e o build só muda quando esse PR é aceito (Fase 6.3).
FROM mcr.microsoft.com/dotnet/sdk:11.0@sha256:6a14ece77c00a311b43289dd63ba7ae5aec70242374648fb9c32e629a1434f7d AS build
WORKDIR /src

# 1) Copia só os arquivos de projeto e restaura. Essa camada fica em cache enquanto
#    as dependências não mudarem — rebuilds ficam muito mais rápidos.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY building-blocks/NovaBank.SharedKernel/NovaBank.SharedKernel.csproj building-blocks/NovaBank.SharedKernel/
COPY building-blocks/NovaBank.ServiceDefaults/NovaBank.ServiceDefaults.csproj building-blocks/NovaBank.ServiceDefaults/
COPY building-blocks/NovaBank.Contracts/NovaBank.Contracts.csproj building-blocks/NovaBank.Contracts/
COPY building-blocks/NovaBank.Messaging/NovaBank.Messaging.csproj building-blocks/NovaBank.Messaging/
COPY services/accounts/src/NovaBank.Accounts.Domain/NovaBank.Accounts.Domain.csproj services/accounts/src/NovaBank.Accounts.Domain/
COPY services/accounts/src/NovaBank.Accounts.Application/NovaBank.Accounts.Application.csproj services/accounts/src/NovaBank.Accounts.Application/
COPY services/accounts/src/NovaBank.Accounts.Infrastructure/NovaBank.Accounts.Infrastructure.csproj services/accounts/src/NovaBank.Accounts.Infrastructure/
COPY services/accounts/src/NovaBank.Accounts.Api/NovaBank.Accounts.Api.csproj services/accounts/src/NovaBank.Accounts.Api/
RUN dotnet restore services/accounts/src/NovaBank.Accounts.Api/NovaBank.Accounts.Api.csproj

# 2) Copia o código e publica
COPY building-blocks/ building-blocks/
COPY services/accounts/src/ services/accounts/src/
RUN dotnet publish services/accounts/src/NovaBank.Accounts.Api/NovaBank.Accounts.Api.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---------- Estágio 2: runtime ----------
# Imagem "chiseled": Ubuntu mínimo, sem shell nem gerenciador de pacotes, roda como usuário não-root.
# Menos coisas instaladas = menos vulnerabilidades (superfície de ataque menor).
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:2721816bf06e13da5a162a9e3ee759ae475697f75730e25cca647976034896e0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "NovaBank.Accounts.Api.dll"]
