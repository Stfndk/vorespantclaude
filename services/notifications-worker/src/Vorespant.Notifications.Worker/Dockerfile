# syntax=docker/dockerfile:1.7
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src

COPY services/notifications-worker/Vorespant.Notifications.sln ./services/notifications-worker/
COPY services/notifications-worker/src/Vorespant.Notifications.Worker/Vorespant.Notifications.Worker.csproj ./services/notifications-worker/src/Vorespant.Notifications.Worker/
COPY services/shared/Vorespant.Common/Vorespant.Common.csproj ./services/shared/Vorespant.Common/
COPY services/shared/Vorespant.Messaging/Vorespant.Messaging.csproj ./services/shared/Vorespant.Messaging/
COPY Directory.Build.props ./
COPY global.json ./

RUN dotnet restore services/notifications-worker/src/Vorespant.Notifications.Worker/Vorespant.Notifications.Worker.csproj

COPY services/notifications-worker ./services/notifications-worker
COPY services/shared ./services/shared

RUN dotnet publish services/notifications-worker/src/Vorespant.Notifications.Worker/Vorespant.Notifications.Worker.csproj \
    -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:8.0-alpine AS runtime
WORKDIR /app

# Non-root `app` user is already baked into the .NET 8 Alpine runtime image.
USER app

COPY --from=build --chown=app:app /app/publish .

ENV DOTNET_EnableDiagnostics=0
ENTRYPOINT ["dotnet", "Vorespant.Notifications.Worker.dll"]
