# syntax=docker/dockerfile:1
# Backend API (ASP.NET Core, .NET 10). Build from the repository root:
#   docker build -f deploy/backend.Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Build settings shared by all projects: SDK pin, analyzers, central package versions.
COPY global.json .editorconfig ./
COPY src/Directory.Build.props src/Directory.Packages.props src/
COPY src/aspire/GuessWho.ServiceDefaults/ src/aspire/GuessWho.ServiceDefaults/
COPY src/backend/ src/backend/

RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    dotnet publish src/backend/Host/GuessWho.Api/GuessWho.Api.csproj \
        --configuration Release \
        --output /app \
        -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Data protection keys live on a volume mounted here (see DataProtection:KeysPath). Docker copies this
# directory's ownership into a new named volume, so the non-root app user can write to it.
RUN mkdir /keys && chown app:app /keys

COPY --from=build /app .

USER app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DataProtection__KeysPath=/keys
EXPOSE 8080
ENTRYPOINT ["dotnet", "GuessWho.Api.dll"]
