# Build context: src/   (docker build -f TaskPilot.Worker/Dockerfile .)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY TaskPilot.Domain.Contracts/*.csproj TaskPilot.Domain.Contracts/packages.lock.json TaskPilot.Domain.Contracts/
COPY TaskPilot.Domain.Impl/*.csproj TaskPilot.Domain.Impl/packages.lock.json TaskPilot.Domain.Impl/
COPY TaskPilot.Infrastructure.Contracts/*.csproj TaskPilot.Infrastructure.Contracts/packages.lock.json TaskPilot.Infrastructure.Contracts/
COPY TaskPilot.Infrastructure.Impl/*.csproj TaskPilot.Infrastructure.Impl/packages.lock.json TaskPilot.Infrastructure.Impl/
COPY TaskPilot.Worker/*.csproj TaskPilot.Worker/packages.lock.json TaskPilot.Worker/
RUN dotnet restore TaskPilot.Worker/TaskPilot.Worker.csproj --locked-mode

COPY TaskPilot.Domain.Contracts/ TaskPilot.Domain.Contracts/
COPY TaskPilot.Domain.Impl/ TaskPilot.Domain.Impl/
COPY TaskPilot.Infrastructure.Contracts/ TaskPilot.Infrastructure.Contracts/
COPY TaskPilot.Infrastructure.Impl/ TaskPilot.Infrastructure.Impl/
COPY TaskPilot.Worker/ TaskPilot.Worker/
RUN dotnet publish TaskPilot.Worker/TaskPilot.Worker.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
RUN mkdir -p /var/lib/taskpilot/repos && chown "$APP_UID" /var/lib/taskpilot/repos
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8081
EXPOSE 8081
ENTRYPOINT ["dotnet", "TaskPilot.Worker.dll"]
