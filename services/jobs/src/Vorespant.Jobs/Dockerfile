# syntax=docker/dockerfile:1.7
FROM mcr.microsoft.com/dotnet/sdk:8.0-alpine AS build
WORKDIR /src

COPY services/jobs/Vorespant.Jobs.sln ./services/jobs/
COPY services/jobs/src/Vorespant.Jobs/Vorespant.Jobs.csproj ./services/jobs/src/Vorespant.Jobs/
COPY services/shared/Vorespant.Common/Vorespant.Common.csproj ./services/shared/Vorespant.Common/
COPY services/shared/Vorespant.Data/Vorespant.Data.csproj ./services/shared/Vorespant.Data/
COPY services/shared/Vorespant.Cache/Vorespant.Cache.csproj ./services/shared/Vorespant.Cache/
COPY Directory.Build.props ./
COPY global.json ./

RUN dotnet restore services/jobs/src/Vorespant.Jobs/Vorespant.Jobs.csproj

COPY services/jobs ./services/jobs
COPY services/shared ./services/shared

RUN dotnet publish services/jobs/src/Vorespant.Jobs/Vorespant.Jobs.csproj \
    -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0-alpine AS runtime
WORKDIR /app

RUN addgroup -S app && adduser -S -G app app
USER app

COPY --from=build --chown=app:app /app/publish .

ENV DOTNET_EnableDiagnostics=0
# JOB_NAME selects which job runs — injected by ACA Jobs.
ENTRYPOINT ["dotnet", "Vorespant.Jobs.dll"]
