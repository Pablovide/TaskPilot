# WS3 - Docker images and docs (agent: Codex)

Read `shared-rules.md` (applies to you exactly as to Claude Code workers), `contract.md` (C8, C9 docs, A1, A15, A16), the api
and worker Dockerfiles, docker-compose.yml, .env.example, docs/dev/running-locally.md, docs/architecture/ai-layer.md and
overview.md. Branch from the integrated WS0. Report: `ws3-report.md` (state Codex version and mode).

## Owns

- `src/TaskPilot.Api/Dockerfile`, `src/TaskPilot.Worker/Dockerfile`: a `claude-cli` stage (Debian/aspnet base + curl +
  official native installer) with build arg `CLAUDE_CODE_VERSION` default `2.1.339` (pinned; the installer takes the version
  as its argument); copy only the versioned binary to `/usr/local/bin/claude` in the final stage (no curl there), executable
  by the non-root user; `ENV DISABLE_AUTOUPDATER=1`; create `/tmp/taskpilot-claude` owned by `$APP_UID`.
- `.env.example`: `Ai__ClaudeCode__ExecutablePath`, `Ai__ClaudeCode__WorkRoot`, `Ai__ClaudeCode__MaxTurns`,
  `Ai__ClaudeCode__RequestTimeoutSeconds`, `Ai__ClaudeCode__MaxConcurrency`, `Ai__ClaudeCode__MaxOutputBytes` with the
  defaults of the WS1 brief and comments; NO credential.
- `docs/dev/running-locally.md` (C8 bullet 3), `docs/architecture/ai-layer.md` (adapter, invocation summary, isolation, mapping
  table, cost semantics - link to ai-claude-code-cli.md), `docs/architecture/overview.md` (CLI inside api/worker, outbound
  HTTPS to Anthropic), `docs/domain/activity.md` (cost from the CLI estimate when reported).
- ADR 0151 (CLI in the images: installer choice, pinning, size, auto-update off, non-root).
- Requests (lead-only file): docker-compose.yml environment keys for api and worker, and a tmpfs for WorkRoot if you
  recommend it - list them exactly in your report.

## Checks (in addition to shared-rules)

From the repo root: `docker compose build api worker`; `docker compose run --rm --no-deps --entrypoint claude worker --version`
(and api) prints 2.1.339 as the non-root user; image sizes before (current `taskpilot-api` / `taskpilot-worker` images) and
after, recorded in the report. Do not start or stop the running stack beyond these one-off containers.

## Done when

Images build, the version check passes in both, docs updated, report lists the ADR and the sizes.
