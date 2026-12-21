# syntax=docker/dockerfile:1
#
# Builds the SiNan Web/API host and the background worker from one context.
# Both targets share a single restore so the layer cache stays warm.

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props NuGet.config ./
COPY src/ src/

RUN dotnet restore src/SiNan.WebApi/SiNan.WebApi.csproj \
 && dotnet restore src/SiNan.Worker/SiNan.Worker.csproj

RUN dotnet publish src/SiNan.WebApi/SiNan.WebApi.csproj -c Release -o /app/webapi --no-restore \
 && dotnet publish src/SiNan.Worker/SiNan.Worker.csproj -c Release -o /app/worker --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS webapi
WORKDIR /app
COPY --from=build /app/webapi ./

# The compose health check needs an HTTP client; the base image ships neither
# curl nor wget. Kubelet probes the endpoint directly and does not need it.
RUN apt-get update \
 && apt-get install -y --no-install-recommends curl \
 && rm -rf /var/lib/apt/lists/*

# Run as a non root user; the image ships with the `app` account.
USER app
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080
ENTRYPOINT ["dotnet", "SiNan.WebApi.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS worker
WORKDIR /app
COPY --from=build /app/worker ./

USER app
ENV DOTNET_EnableDiagnostics=0
ENTRYPOINT ["dotnet", "SiNan.Worker.dll"]
