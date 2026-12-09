# syntax=docker/dockerfile:1
# Contexto de build = raiz do repositório:
#   docker build -f services/fraud/src/NovaBank.Fraud.Worker/Dockerfile -t novabank/fraud-worker .

# ---------- Estágio 1: build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY building-blocks/NovaBank.Contracts/NovaBank.Contracts.csproj building-blocks/NovaBank.Contracts/
COPY building-blocks/NovaBank.Messaging/NovaBank.Messaging.csproj building-blocks/NovaBank.Messaging/
COPY services/fraud/src/NovaBank.Fraud.Worker/NovaBank.Fraud.Worker.csproj services/fraud/src/NovaBank.Fraud.Worker/
RUN dotnet restore services/fraud/src/NovaBank.Fraud.Worker/NovaBank.Fraud.Worker.csproj

COPY building-blocks/ building-blocks/
COPY services/fraud/src/ services/fraud/src/
RUN dotnet publish services/fraud/src/NovaBank.Fraud.Worker/NovaBank.Fraud.Worker.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

# ---------- Estágio 2: runtime ----------
# Imagem do ASP.NET (e não só do runtime): o building block Messaging usa o framework compartilhado
# do ASP.NET Core. Mesmo assim, chiseled: sem shell, usuário não-root.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "NovaBank.Fraud.Worker.dll"]
