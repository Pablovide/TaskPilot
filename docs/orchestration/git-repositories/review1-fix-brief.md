# Review 1 fixes - task 3.5b (agent: Claude Code)

You fix the findings of `docs/orchestration/git-repositories/review1.md` (read it whole first: evidence, impact and suggested fix per
finding) on a branch from `feat/git-repositories`. Read also `contract.md`, `status.md` (M1-M4), ADRs 0103-0112 and the code each
finding names. The lead fixes R1-07 and the docs part of R1-10 in parallel (git.md, ADR 0110, messaging.md, conventions.md): do NOT
edit those four files.

## Decisions already taken by the lead (implement them; record any further DECISION in code + report)

- **R1-01.** Read each branch's committer date defensively: an out-of-range date or offset gives `DateTimeOffset.UnixEpoch` for that
  branch (and a branch whose tip cannot be read at all is skipped), so one bad branch never fails the sync. Test with a local fixture
  whose commit object carries such a date (write the raw commit through the object database).
- **R1-02.** Two parts. (1) After the commit, publish and compensate with `CancellationToken.None` bounded by an own short timeout
  (e.g. 10 s), never the request token. (2) Recovery without a sweep: persist when the current sync state began (e.g.
  `SyncStateChangedAt` on RepositoryLink, set by `MarkSyncQueued` / `MarkSyncStarted`); `SyncAsync` treats a `Queued` / `Syncing`
  state older than `SyncTimeoutSeconds` + a margin (e.g. 120 s; the Api reads the same `Git` options) as stale and queues again;
  `GetProjectRepository` exposes nothing new unless you need it for the UI (if the UI must enable "Sync now" for a stale state, add a
  boolean `syncStale` or compute it client side from a timestamp you expose; decide, record, contract). Same rule for the Worker's
  stale guard: a `Syncing` older than the limit may be taken over by a new message. Tests: cancellation during the publish, a stale
  `Queued` and a stale `Syncing` link recover through Sync, a fresh one does not.
- **R1-03 (narrows G3, DECISION).** On Update, when the URL's authority (IDN-normalised host, effective port) changes and
  `credentials` is omitted, the stored token is dropped (Keep becomes Clear); path-only changes keep it. Update projects.yaml (the
  keep/clear rule), ADR 0103 (amendment section), the settings form hint (`web/src/components/settings/**`: tell the user the token
  is removed when the host changes) and tests (domain + HTTP).
- **R1-04.** `credentials` accepts only absent, `null` or a string; any other JSON kind is 400 `Validation.Failed` on `credentials`.
  A whitespace-only string means "no token" on Link and "clear" on Update (same meaning in both). HTTP tests.
- **R1-05.** Add a concurrency token to `RepositoryLinks` (`rowversion`, mapped as concurrency token). `SyncAsync` on a lost save:
  discard, reload and answer 202 with the current state without publishing. Link/Update/Unlink lost saves keep their existing
  `Concurrency.Conflict` 409 (document it in projects.yaml for Update and Unlink and add it to Link's 409). The Worker handler
  treats a conflict on its save as stale (no-op, ack) after one reload-and-retry. Test the Sync race with two DbContexts if the test
  infrastructure allows (Api.Tests has SQL? if not, a unit test with a fake unit of work that reports a conflict) and record what
  you could prove.
- **R1-06.** The limiter key uses `Guid.TryParse(projectId)` -> `ToString("D")`; unparsable values share one bucket. Test with the
  id in upper case after the limit.
- **R1-08.** Add to the exclusions: `secrets.*`, `credentials`, `credentials.json`, `client_secret*.json`, `service-account*.json`,
  `kubeconfig`, `.pgpass`, `.netrc`, `.git-credentials`; folders `.aws`, `.docker`, `.kube`, `.ssh`, `.gnupg`. Tests.
- **R1-09.** A non-default port is refused with `Projects.RepositoryHostNotAllowed` unless the allow-list names `host:port`
  exactly. Tests; mention it in the projects.yaml description of the host rule.
- **R1-10 (your part).** projects.yaml 409s as in R1-05.
- **R1-11.** `RabbitMqConnection`: declare on a local channel and publish the field only after every declaration succeeded; dispose
  on failure. Keep the agent-run behaviour identical.
- **R1-12.** Cap `Git:SyncTimeoutSeconds` at 1500 (options validation; RabbitMQ's default consumer timeout is 30 min) and make the
  consumer resubscribe (or exit so the host restarts it: decide) when its channel shuts down. Update `.env.example` comment and
  `running-locally.md` (you may edit those two for this).
- **R1-13.** "Sync now" uses `variant="secondary"` (Figma `2:485`).

## Ownership

Everything the fixes need in `src/**`, `web/src/components/settings/**`, `web/src/lib/api/**`, `web/e2e/api-repository.spec.ts` and
`web/e2e/project-settings.spec.ts` (only to follow behaviour you change), `docs/api/modules/projects.yaml` + re-bundle + the JSON
fixture (as `docs/api/README.md` says; lint 0/0), ADR 0103 / 0106 / 0107 / 0108 / 0109 amendment sections, `.env.example`,
`docs/dev/running-locally.md` (R1-12 only), and the migration: the lead grants you the migration for R1-02/R1-05 columns
(`dotnet tool restore`; from `src/`: `dotnet ef migrations add RepositorySyncConcurrency -p TaskPilot.Infrastructure.Impl -s
TaskPilot.Infrastructure.Impl -o Persistence/Migrations`; then `dotnet ef migrations script --idempotent -p
TaskPilot.Infrastructure.Impl -s TaskPilot.Infrastructure.Impl -o ../db/init/010-schema.sql`, strip the UTF-8 BOM and CRLF from
that file, and `dotnet format` the migration). NOT yours: git.md, ADR 0110, messaging.md, conventions.md, the status file.

## Must pass

From `src/`: `dotnet build TaskPilot.slnx -c Release` (0 warnings), `dotnet format TaskPilot.slnx --verify-no-changes`,
`dotnet test TaskPilot.slnx -c Release`; from `web/`: `npm run lint`, `npm run typecheck`, `npm run build`, raw-colour /
arbitrary-value grep 0 in touched files; redocly lint 0/0 and bundle. Do not touch the running compose stack (the lead rebuilds it
and reruns the E2E suite afterwards).

## Rules

Pablo is NOT available: never ask, never use Orca `ask`, never prompt; decide and record. Never push, never force, never rewrite
history, never commit secrets or real tokens, never add packages. Commit with the `caveman-commit` skill, no agent attribution, no
`Co-Authored-By`, the configured identity. Report: `docs/orchestration/git-repositories/review1-fix-report.md` (per finding: fixed /
how / tests / DECISION; verification table; requests), committed, plus `worker_done`.
