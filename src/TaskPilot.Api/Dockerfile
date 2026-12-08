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

# Claude Code CLI (ADR 0151): official native installer, pinned; curl stays in this stage.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS claude-cli
ARG CLAUDE_CODE_VERSION=2.1.339
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl && rm -rf /var/lib/apt/lists/*
RUN curl -fsSL https://claude.ai/install.sh -o /tmp/install.sh     && bash /tmp/install.sh "$CLAUDE_CODE_VERSION"     && install -m 0755 "$HOME/.local/share/claude/versions/$CLAUDE_CODE_VERSION" /usr/local/bin/claude

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=claude-cli /usr/local/bin/claude /usr/local/bin/claude
ENV DISABLE_AUTOUPDATER=1
# Per-call HOME and config directories of the CLI (Ai__ClaudeCode__WorkRoot).
RUN install -d -m 0700 -o $APP_UID -g $APP_UID /tmp/taskpilot-claude
COPY --from=build /app .
# Attachment files (ADR 0087): a named volume mounted here inherits this ownership on first mount, so the non-root user can write.
RUN mkdir -p /var/lib/taskpilot/attachments && chown $APP_UID:$APP_UID /var/lib/taskpilot/attachments
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
HEALTHCHECK --interval=10s --timeout=5s --retries=10 --start-period=20s CMD ["bash", "-c", "</dev/tcp/localhost/8080"]
ENTRYPOINT ["dotnet", "TaskPilot.Api.dll"]
