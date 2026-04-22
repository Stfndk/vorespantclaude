# Vorespant DbUp migration runner (ACA Job image)
#
# Built by CI into `crvorespantshared.azurecr.io/vorespant-migrate:<sha>` and
# started by `deploy.yml` as a Container Apps Job. The full DbUp runner
# project is provisioned by COMP-009 TASK-001 — this Dockerfile is here so
# the deploy pipeline can reference the image from day one.

FROM mcr.microsoft.com/dotnet/sdk:8.0-alpine AS build
WORKDIR /src

# Copy the runner project (created by COMP-009 TASK-001) plus the SQL scripts
COPY db/runner/ db/runner/
COPY db/migrations/ db/migrations/

RUN dotnet publish db/runner/Vorespant.Db.Runner.csproj \
    --configuration Release \
    --runtime linux-musl-x64 \
    --self-contained false \
    --output /app

FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS runtime
WORKDIR /app

# SQL scripts travel next to the DLL so DbUp can pick them up from disk
COPY --from=build /app .
COPY db/migrations/ ./migrations/

# Run as non-root (matches infrastructure.md)
RUN addgroup -S vorespant && adduser -S -G vorespant vorespant \
 && chown -R vorespant:vorespant /app
USER vorespant

# DbUp reads SQL_CONNECTION from env; managed-identity auth in ACA
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1

ENTRYPOINT ["dotnet", "Vorespant.Db.Runner.dll"]
