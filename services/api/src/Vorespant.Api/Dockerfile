# syntax=docker/dockerfile:1.7
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS build
WORKDIR /src

# Copy solution + shared libraries first to maximise layer caching
COPY Directory.Build.props global.json ./
COPY services/shared/ ./services/shared/
COPY services/api/ ./services/api/

RUN dotnet restore "services/api/src/Vorespant.Api/Vorespant.Api.csproj"
RUN dotnet publish "services/api/src/Vorespant.Api/Vorespant.Api.csproj" \
    -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS final
WORKDIR /app
RUN addgroup -S appgroup && adduser -S appuser -G appgroup
USER appuser
COPY --from=build /app/publish .
EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENTRYPOINT ["dotnet", "Vorespant.Api.dll"]
