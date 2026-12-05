# syntax=docker/dockerfile:1
# Multi-stage build: React bundle -> .NET publish -> chiseled ASP.NET runtime (no shell, no package
# manager, non-root). Every base image is pinned by tag and digest. No secret enters any layer:
# credentials are mounted at runtime as files under /run/secrets (see compose.yaml).

FROM node:24.23.0-alpine3.24@sha256:da569d43a16b0fb87cfd57abdbf55e8bf7175a19683ebca4328bbddb68061a4c AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --ignore-scripts --no-audit --no-fund
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS build
WORKDIR /src
COPY global.json nuget.config Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/App.Domain/App.Domain.csproj src/App.Domain/packages.lock.json src/App.Domain/
COPY src/App.Application/App.Application.csproj src/App.Application/packages.lock.json src/App.Application/
COPY src/App.Infrastructure/App.Infrastructure.csproj src/App.Infrastructure/packages.lock.json src/App.Infrastructure/
COPY src/App.Api/App.Api.csproj src/App.Api/packages.lock.json src/App.Api/
RUN dotnet restore src/App.Api/App.Api.csproj --locked-mode
COPY src/ src/
RUN dotnet publish src/App.Api/App.Api.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble-chiseled@sha256:9ff147edbb811d8943cef69d05ede5b54f1420e90e3485e2a09150b7ebc0a832 AS final
WORKDIR /app
COPY --from=build /app ./
COPY --from=web /web/dist ./wwwroot
# The chiseled image ships the non-root user "app" (UID 1654); state it so linters can see it.
USER 1654
EXPOSE 8080 8443
ENTRYPOINT ["dotnet", "App.Api.dll"]
