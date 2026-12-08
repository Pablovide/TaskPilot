# ADR 0151 - Claude Code CLI in the api and worker images

- Status: Accepted
- Date: 2026-12-08

## Context

The `ClaudeCodeCli` provider runs the CLI as a child process of the Api and the Worker (contract C3, C8, A1, A15), so both
images need the executable. Their runtime base is `mcr.microsoft.com/dotnet/aspnet:10.0` (Ubuntu 24.04), without Node.

## Decision

- **Installer.** The official native installer (`https://claude.ai/install.sh`), run in a separate `claude-cli` stage that
  adds curl. The final stage copies only the single binary to `/usr/local/bin/claude`; it has no curl and no installer.
- **Pinning.** Build argument `CLAUDE_CODE_VERSION`, default `2.1.339`, passed to the installer as the version. The two
  Dockerfiles carry the same default and are changed together.
- **Auto-update off.** `DISABLE_AUTOUPDATER=1` in the image; the binary is root-owned, so the application user cannot
  replace it.
- **Non-root.** Mode 0755, run by `$APP_UID`. `/tmp/taskpilot-claude` is created with mode 0700, owned by `$APP_UID`.
- **Size.** The binary adds about 295 MB to each image: api 349 MB to 644 MB, worker 347 MB to 642 MB.

## Options considered

- The npm package: rejected, the runtime image has no Node and adding it costs more than the binary.
- Installing in the final stage: rejected, it leaves curl and the installer's files in the runtime image.
- A shared base image or a sidecar for the CLI: rejected, the CLI is a child process (ADR 0146) and a new image or service
  is more to build and operate than two identical stages.
- Installing at container start: rejected, startup would depend on the network and the version would drift.

## Consequences

Both images grow, also for installations that only use Ollama. A build needs HTTPS to the installer's host while the
`claude-cli` layer is not cached. Upgrading the CLI is a change of the build argument, followed by the live tests.
