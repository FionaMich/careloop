# Build context is the repository root: docker build -f services/care-record/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY services/shared/CareLoop.Platform/CareLoop.Platform.csproj services/shared/CareLoop.Platform/
COPY services/care-record/src/CareLoop.CareRecord/CareLoop.CareRecord.csproj services/care-record/src/CareLoop.CareRecord/
RUN dotnet restore services/care-record/src/CareLoop.CareRecord/CareLoop.CareRecord.csproj
COPY services/shared/CareLoop.Platform/ services/shared/CareLoop.Platform/
COPY services/care-record/src/ services/care-record/src/
RUN dotnet publish services/care-record/src/CareLoop.CareRecord/CareLoop.CareRecord.csproj \
    -c Release -o /app --no-restore -p:UseAppHost=false

# Chiseled: no shell, no package manager, non-root by default. Configuration and secrets arrive as environment variables.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=5 \
    CMD ["dotnet", "CareLoop.CareRecord.dll", "--health-probe"]
ENTRYPOINT ["dotnet", "CareLoop.CareRecord.dll"]
