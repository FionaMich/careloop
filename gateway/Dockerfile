# Build context is the repository root: docker build -f gateway/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY gateway/src/CareLoop.Gateway/CareLoop.Gateway.csproj gateway/src/CareLoop.Gateway/
RUN dotnet restore gateway/src/CareLoop.Gateway/CareLoop.Gateway.csproj
COPY gateway/src/ gateway/src/
RUN dotnet publish gateway/src/CareLoop.Gateway/CareLoop.Gateway.csproj -c Release -o /out --no-restore -p:UseAppHost=false

# The chiselled image has no shell or curl, so the health check is the app's own --healthcheck mode.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
HEALTHCHECK --interval=15s --timeout=3s --retries=3 CMD ["dotnet", "CareLoop.Gateway.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "CareLoop.Gateway.dll"]
