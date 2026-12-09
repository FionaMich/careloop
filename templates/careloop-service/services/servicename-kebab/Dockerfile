# Build context is the repository root: docker build -f services/servicename-kebab/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY services/shared/CareLoop.Platform/CareLoop.Platform.csproj services/shared/CareLoop.Platform/
COPY services/servicename-kebab/src/CareLoop.ServiceNamePascal/CareLoop.ServiceNamePascal.csproj services/servicename-kebab/src/CareLoop.ServiceNamePascal/
RUN dotnet restore services/servicename-kebab/src/CareLoop.ServiceNamePascal/CareLoop.ServiceNamePascal.csproj
COPY services/shared/CareLoop.Platform/ services/shared/CareLoop.Platform/
COPY services/servicename-kebab/src/ services/servicename-kebab/src/
RUN dotnet publish services/servicename-kebab/src/CareLoop.ServiceNamePascal/CareLoop.ServiceNamePascal.csproj \
    -c Release -o /app --no-restore -p:UseAppHost=false

# Chiseled: no shell, no package manager, non-root by default. Configuration and secrets arrive as environment variables.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=5 \
    CMD ["dotnet", "CareLoop.ServiceNamePascal.dll", "--health-probe"]
ENTRYPOINT ["dotnet", "CareLoop.ServiceNamePascal.dll"]
