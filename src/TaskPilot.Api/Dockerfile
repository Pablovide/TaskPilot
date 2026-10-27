# Build context: src/   (docker build -f TaskPilot.Api/Dockerfile .)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY TaskPilot.Domain/*.csproj TaskPilot.Domain/packages.lock.json TaskPilot.Domain/
COPY TaskPilot.Infrastructure/*.csproj TaskPilot.Infrastructure/packages.lock.json TaskPilot.Infrastructure/
COPY TaskPilot.Api/*.csproj TaskPilot.Api/packages.lock.json TaskPilot.Api/
RUN dotnet restore TaskPilot.Api/TaskPilot.Api.csproj --locked-mode

COPY TaskPilot.Domain/ TaskPilot.Domain/
COPY TaskPilot.Infrastructure/ TaskPilot.Infrastructure/
COPY TaskPilot.Api/ TaskPilot.Api/
RUN dotnet publish TaskPilot.Api/TaskPilot.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --retries=10 --start-period=20s CMD ["bash", "-c", "</dev/tcp/localhost/8080"]
ENTRYPOINT ["dotnet", "TaskPilot.Api.dll"]
