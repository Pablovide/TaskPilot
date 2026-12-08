# WS3 - Docker images and docs report

Worker: Claude Code (reassigned from Codex).

## Summary

The api and worker images now carry the Claude Code CLI 2.1.339 for the non-root user, and the configuration and docs for
the provider are written. Compose does not pass the `Ai__ClaudeCode__*` variables yet (request below). No call to Anthropic
was made.

## Files

- `src/TaskPilot.Api/Dockerfile`, `src/TaskPilot.Worker/Dockerfile`
- `.env.example`
- `docs/dev/running-locally.md`, `docs/architecture/ai-layer.md`, `docs/architecture/overview.md`, `docs/domain/activity.md`
- `docs/adr/0151-claude-code-cli-in-the-images.md`

## Decisions implemented

C8 (images, `.env.example`, running-locally; the startup log line is WS1), C9 (ai-layer, overview, activity), A3 (docs),
A9 (ADR 0151), A15.

## Tests added

None: no code changed.

## ADRs written

0151.

## Verification

| Command | Result |
|---|---|
| `docker compose -p taskpilot build api worker` | pass |
| `docker compose -p taskpilot run --rm --no-deps --entrypoint claude api --version` | `2.1.339 (Claude Code)`, uid 1654 |
| same for `worker` | `2.1.339 (Claude Code)`, uid 1654 |
| In both images | no curl, `DISABLE_AUTOUPDATER=1`, `/tmp/taskpilot-claude` 0700 `app:app` |
| `docker run --rm --tmpfs /tmp/taskpilot-claude:uid=1654,gid=1654,mode=0700 ... taskpilot-worker` | writable, CLI runs with HOME inside it |
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2380 passed; Api 818 passed, 14 skipped |
| web `npm run lint`, `typecheck`, `build` | pass (no web file touched, so no raw-colour grep) |
| Live call through the CLI | NOT RUN: outside this workstream |
| tmpfs through Compose | NOT RUN: `docker-compose.yml` is lead-only |

Image sizes (`docker images`):

| Image | Before | After |
|---|---|---|
| `taskpilot-api` | 349 MB | 644 MB |
| `taskpilot-worker` | 347 MB | 642 MB |

"Before" is the image that existed on the host (built about 22 hours earlier from older code). The CLI binary is
294,691,688 bytes, which accounts for the growth. `taskpilot-api` and `taskpilot-worker` `:latest` now hold this branch's build.

## DECISION items

- Compose commands ran with `-p taskpilot`: from a worktree the default project name is the folder name, which would create
  Docker resources outside the project (rejected: the bare command of the brief).
- `/tmp/taskpilot-claude` is mode 0700 (rejected: the default 0755; only the application user needs it).
- The runtime base `aspnet:10.0` is Ubuntu 24.04, not Debian as the brief says; the native installer works on it unchanged.
- `.env.example` sets the six keys to their defaults, uncommented, like the Ollama keys (rejected: commented lines).
- The docs describe WS1's adapter from the contract, before it is integrated. Check them against ADRs 0148/0149 at merge,
  in particular the live-test filter `Category=LiveClaudeCode` (the existing `Live*` convention).

## Requests for changes outside owned files

- `docker-compose.yml`, add to `environment` of **both** `api` and `worker`:

  ```yaml
  Ai__ClaudeCode__ExecutablePath: ${Ai__ClaudeCode__ExecutablePath:-claude}
  Ai__ClaudeCode__WorkRoot: ${Ai__ClaudeCode__WorkRoot:-/tmp/taskpilot-claude}
  Ai__ClaudeCode__MaxTurns: ${Ai__ClaudeCode__MaxTurns:-3}
  Ai__ClaudeCode__RequestTimeoutSeconds: ${Ai__ClaudeCode__RequestTimeoutSeconds:-600}
  Ai__ClaudeCode__MaxConcurrency: ${Ai__ClaudeCode__MaxConcurrency:-2}
  Ai__ClaudeCode__MaxOutputBytes: ${Ai__ClaudeCode__MaxOutputBytes:-4194304}
  ```

- `docker-compose.yml`, recommended on **both** `api` and `worker` (per-call CLI files stay in memory):

  ```yaml
  tmpfs:
    - /tmp/taskpilot-claude:uid=1654,gid=1654,mode=0700
  ```

  1654 is the images' `APP_UID`. Changing `Ai__ClaudeCode__WorkRoot` moves the work files off this mount.
- Lead: add ADR 0151 to `docs/adr/README.md`; list `ai-claude-code-cli.md` in `docs/architecture/README.md` if missing.
- Lead: `RequestTimeoutSeconds` (600) is below `Agents__RunTimeoutSeconds` (900), so one slow call can use most of a run;
  no change asked.
- Whoever writes the G6 smoke: add its command to `docs/dev/running-locally.md`.
