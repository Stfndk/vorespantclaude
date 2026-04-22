# syntax=docker/dockerfile:1.7
# ---- Build ----
FROM mcr.microsoft.com/dotnet/sdk:8.0-alpine AS build
WORKDIR /src

# Copy solution + project files first for layer caching.
COPY services/dis-adapter/Vorespant.Dis.sln ./services/dis-adapter/
COPY services/dis-adapter/src/Vorespant.Dis.Api/Vorespant.Dis.Api.csproj ./services/dis-adapter/src/Vorespant.Dis.Api/
COPY services/dis-adapter/src/Vorespant.Dis.Application/Vorespant.Dis.Application.csproj ./services/dis-adapter/src/Vorespant.Dis.Application/
COPY services/dis-adapter/src/Vorespant.Dis.Infrastructure/Vorespant.Dis.Infrastructure.csproj ./services/dis-adapter/src/Vorespant.Dis.Infrastructure/
COPY services/shared/Vorespant.Common/Vorespant.Common.csproj ./services/shared/Vorespant.Common/
COPY Directory.Build.props ./
COPY global.json ./

RUN dotnet restore services/dis-adapter/src/Vorespant.Dis.Api/Vorespant.Dis.Api.csproj

# Copy remaining source.
COPY services/dis-adapter ./services/dis-adapter
COPY services/shared ./services/shared

RUN dotnet publish services/dis-adapter/src/Vorespant.Dis.Api/Vorespant.Dis.Api.csproj \
    -c Release -o /app/publish /p:UseAppHost=false

# ---- Runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
WORKDIR /app

# Non-root `app` user is already baked into the .NET 8 Alpine runtime image.
USER app

COPY --from=build --chown=app:app /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
ENV DOTNET_EnableDiagnostics=0
EXPOSE 8080

ENTRYPOINT ["dotnet", "Vorespant.Dis.Api.dll"]
