# Build context: src/   (docker build -f TaskPilot.Worker/Dockerfile .)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY TaskPilot.Domain/*.csproj TaskPilot.Domain/packages.lock.json TaskPilot.Domain/
COPY TaskPilot.Infrastructure/*.csproj TaskPilot.Infrastructure/packages.lock.json TaskPilot.Infrastructure/
COPY TaskPilot.Worker/*.csproj TaskPilot.Worker/packages.lock.json TaskPilot.Worker/
RUN dotnet restore TaskPilot.Worker/TaskPilot.Worker.csproj --locked-mode

COPY TaskPilot.Domain/ TaskPilot.Domain/
COPY TaskPilot.Infrastructure/ TaskPilot.Infrastructure/
COPY TaskPilot.Worker/ TaskPilot.Worker/
RUN dotnet publish TaskPilot.Worker/TaskPilot.Worker.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
HEALTHCHECK --interval=10s --timeout=5s --retries=10 --start-period=20s CMD test -f /tmp/taskpilot-worker-ready
ENTRYPOINT ["dotnet", "TaskPilot.Worker.dll"]
