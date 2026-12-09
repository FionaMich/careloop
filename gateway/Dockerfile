FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/CareLoop.Gateway/CareLoop.Gateway.csproj src/CareLoop.Gateway/
RUN dotnet restore src/CareLoop.Gateway/CareLoop.Gateway.csproj
COPY src/CareLoop.Gateway/ src/CareLoop.Gateway/
RUN dotnet publish src/CareLoop.Gateway/CareLoop.Gateway.csproj -c Release -o /out /p:UseAppHost=false

# The chiselled image has no shell or curl, so the health check is the app's own --healthcheck mode.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER app
HEALTHCHECK --interval=15s --timeout=3s --retries=3 CMD ["dotnet", "CareLoop.Gateway.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "CareLoop.Gateway.dll"]
