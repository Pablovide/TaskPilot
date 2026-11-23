# Build context: src/   (docker build -f TaskPilot.Api/Dockerfile .)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY TaskPilot.Domain.Contracts/*.csproj TaskPilot.Domain.Contracts/packages.lock.json TaskPilot.Domain.Contracts/
COPY TaskPilot.Domain.Impl/*.csproj TaskPilot.Domain.Impl/packages.lock.json TaskPilot.Domain.Impl/
COPY TaskPilot.Infrastructure.Contracts/*.csproj TaskPilot.Infrastructure.Contracts/packages.lock.json TaskPilot.Infrastructure.Contracts/
COPY TaskPilot.Infrastructure.Impl/*.csproj TaskPilot.Infrastructure.Impl/packages.lock.json TaskPilot.Infrastructure.Impl/
COPY TaskPilot.Api/*.csproj TaskPilot.Api/packages.lock.json TaskPilot.Api/
RUN dotnet restore TaskPilot.Api/TaskPilot.Api.csproj --locked-mode

COPY TaskPilot.Domain.Contracts/ TaskPilot.Domain.Contracts/
COPY TaskPilot.Domain.Impl/ TaskPilot.Domain.Impl/
COPY TaskPilot.Infrastructure.Contracts/ TaskPilot.Infrastructure.Contracts/
COPY TaskPilot.Infrastructure.Impl/ TaskPilot.Infrastructure.Impl/
COPY TaskPilot.Api/ TaskPilot.Api/
RUN dotnet publish TaskPilot.Api/TaskPilot.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app .
# Attachment files (ADR 0087): a named volume mounted here inherits this ownership on first mount, so the non-root user can write.
RUN mkdir -p /var/lib/taskpilot/attachments && chown $APP_UID:$APP_UID /var/lib/taskpilot/attachments
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --retries=10 --start-period=20s CMD ["bash", "-c", "</dev/tcp/localhost/8080"]
ENTRYPOINT ["dotnet", "TaskPilot.Api.dll"]
