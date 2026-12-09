# Build context is the repository root: docker build -f services/epic-integration/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY services/shared/CareLoop.Platform/CareLoop.Platform.csproj services/shared/CareLoop.Platform/
COPY services/epic-integration/src/CareLoop.EpicIntegration/CareLoop.EpicIntegration.csproj services/epic-integration/src/CareLoop.EpicIntegration/
RUN dotnet restore services/epic-integration/src/CareLoop.EpicIntegration/CareLoop.EpicIntegration.csproj
COPY services/shared/CareLoop.Platform/ services/shared/CareLoop.Platform/
COPY services/epic-integration/src/ services/epic-integration/src/
RUN dotnet publish services/epic-integration/src/CareLoop.EpicIntegration/CareLoop.EpicIntegration.csproj \
    -c Release -o /app --no-restore -p:UseAppHost=false

# Chiseled: no shell, no package manager, non-root by default. Configuration and secrets arrive as environment variables.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=5 \
    CMD ["dotnet", "CareLoop.EpicIntegration.dll", "--health-probe"]
ENTRYPOINT ["dotnet", "CareLoop.EpicIntegration.dll"]
