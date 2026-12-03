# WS4 report - Compose, worker image, configuration, and docs

Agent: Codex (GPT-6, Default mode). Branch: `feat-git-repositories-ws4`.

## Summary

Added the worker-only `repos` named volume and Git settings with safe Compose fallbacks, created the clone mount point owned by
the non-root worker user, and documented repository setup, queueing, security, limits, and operations. The worker image was
built, and its bundled native LibGit2 library passed the runtime dependency check. The stack could not be brought up because
the host port 15672 is already allocated by the existing `taskpilot-rabbitmq-1`; this worktree's partially started resources
were stopped with `docker compose down` and volumes were retained.

## Files

- `.env.example`
- `docker-compose.yml`
- `src/TaskPilot.Worker/Dockerfile`
- `docs/dev/running-locally.md`
- `docs/architecture/messaging.md`
- `docs/architecture/git.md` (new)
- `docs/adr/0110-git-clone-runtime-and-security.md` (new)
- `docs/orchestration/git-repositories/ws4-report.md` (new)

## Decisions implemented (G/C ids)

- G4: documented post-commit dispatch and `repository-sync` behavior.
- G10: worker-only named volume, Git configuration defaults, runtime ownership, and operator instructions.
- C1: added ADR 0110 with Accepted status.
- C2/C4: verified LibGit2Sharp's Linux x64 native library in the actual Ubuntu 24.04-based worker runtime image.
- C8: documented the Git options and provider-neutral context call.
- C9: described Git and context work as Worker-side operations.

## Tests added

None. This workstream owns configuration, container packaging, and documentation; no code tests were added.

## Verification

| Command/check | Result |
|---|---|
| `docker compose config` | Passed; warned that unrelated required development `.env` variables were unset. Git defaults resolved. |
| `docker compose --profile ai config` | Passed; same unset-variable warnings. |
| `docker compose --env-file .env.example up --build -d --wait worker` | Image built; startup FAILED because `127.0.0.1:15672` is already allocated by `taskpilot-rabbitmq-1`. Dependencies did not reach healthy. |
| `docker run --rm --entrypoint bash feat-git-repositories-ws4-worker -lc '...libgit2... ldd...'` | Passed: `/app/runtimes/linux-x64/native/libgit2-5853918.so` exists; `ldd` found no missing libraries. No runtime library installation needed. |
| `docker compose --env-file .env.example ps` | No running services remained after cleanup. |
| `docker compose --env-file .env.example down` | Passed for this compose project; no `-v`, named volumes retained. |

## DECISION items

- `Git__ClonesRoot` is set to the mounted `/var/lib/taskpilot/repos` in Compose while the Infrastructure development default remains under the system temp directory. This preserves the existing development default and makes container persistence explicit; using the volume path for all development runs was rejected.
- The compose stack was not retried with altered host ports because the existing `taskpilot` stack owns the collision. Altering or stopping that stack was outside this task's safe scope.

## Requests for changes outside owned files

- Lead: add the ADR 0110 index row to `docs/adr/README.md`.
- Lead: add the `docs/architecture/git.md` index row to `docs/architecture/README.md` and repository queue/ports summary to `docs/architecture/overview.md`.
