# Git repositories orchestration status (task 3.5b)

Lead: Claude Code on `feat/git-repositories`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below. Contract: `contract.md` (G1-G13 verbatim + lead amendments C1-C14).

The first attempt (26/11/2026, commit 28e10d7) stopped at the section 0 gate with `FAILED precondition` (3.5a phases 5-7 had not
run). 3.5a phase 7 has since finished and was merged (PR #14, `main` @ 185bcc9); this run starts over from that state (P3).

## Environment

| Item | State |
|---|---|
| Precondition | met: `docs/orchestration/ai-provider-ollama/status.md` phase 7 `done`; 3.5a merged into `main` (185bcc9) |
| Base | `feat/git-repositories` = merge of `main` @ 185bcc9 into the branch of the first attempt (3e2f890) (P3) |
| Baseline backend | `dotnet build TaskPilot.slnx -c Release` 0 warnings; `dotnet format --verify-no-changes` clean; `dotnet test` 1527 Domain + 409 Api passed (10 live skipped) = 1936 |
| Baseline web | `lint`, `typecheck`, `build` pass |
| Baseline Playwright | without profile `ai`: 185 passed, 19 skipped (AI specs), 0 failed, 1.2 min (stack from `main` code, existing volumes); with profile `ai` + `E2E_AI=1`: 203 passed, 1 skipped, 0 failed (3.5a phase 7, same code, C14) |
| Operations | 46 of 64 implemented (coverage.md); the four repository operations answer 501 |
| Orca CLI | 1.4.261 |
| Docker | CLI/server 20.10.22 (daemon was stopped, started by the lead) |
| Outbound HTTPS from a container | `docker run --rm curlimages/curl -sI https://github.com` -> `HTTP/2 200` |
| Toolchain | .NET SDK 10.0.301, Node v26.0.0 |
| Codex | probe OK: Codex CLI 0.161.0, approval `never`, sandbox `danger-full-access`; .NET 10.0.301, Release build 0 warnings 0 errors; commit 5d4459d on its scratch branch with the configured identity, no attribution (P4) |
| Package (G13) | LibGit2Sharp 0.32.0 (+ LibGit2Sharp.NativeBinaries 2.0.324), Infrastructure.Impl only; restore + Release build 0 warnings (C2) |
| Native library | host (Windows x64): loads, anonymous HTTPS fetch of octocat/Hello-World into a bare repo OK; `mcr.microsoft.com/dotnet/sdk:10.0` (Ubuntu 24.04): same result (C2, C4). Real worker image: WS4 |
| Shallow fetch | `FetchOptions.Depth` exists but `Commands.Fetch` with depth 1 fetched full history (C3): WS2 decides |
| Figma MCP | checked by WS5 (G11) |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS0 Foundation | Claude Code | Claude-only in the prompt; critical path |
| WS1 Repository API | Codex | "Claude Code or Codex" and the probe passed: Codex by the prompt's default rule (P5) |
| WS2 Worker sync + clone store | Claude Code | Claude-only in the prompt |
| WS3 Context provider | Claude Code | Claude-only in the prompt |
| WS4 Compose + docs | Codex | "Claude Code or Codex", probe passed; same kind of work Codex did well in 3.5a (WS3) (P5) |
| WS5 Settings page | Claude Code | Claude-only in the prompt |
| WS6 E2E + screenshots | Claude Code | Claude-only in the prompt |
| review1 | Claude Code | prompt: Claude Code reviewer with Figma MCP |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (precondition, baseline, branch, Codex probe, LibGit2Sharp + native proof, contract, status, 7 briefs) | done |
| 2 | Dispatch WS0; integrate; migration RepositoryLink sync fields + RepositoryBranches; db/init; checks | done: WS0 merged 4b1e341; migration `RepositorySync` (M1) |
| 3 | Dispatch WS1-WS5 in parallel; integrate WS2, WS3, WS1, WS4, WS5 (rebased) | done: WS2 126ea5f, WS3 bfce96e, WS1 fdccc28, WS4 5f08461, WS5 0311808; lead fixes 0e1932b (M2) |
| 4 | Lead changes (ADR index, coverage.md 66, parity, overview.md, LibGit2Sharp/Process.Start grep) | done (M3) |
| 5 | Dispatch WS6 against the compose stack (fresh volumes); integrate | done: WS6 merged a36e606; F1 and O2 fixed (M4) |
| 6 | Cross-review (max 2 cycles) | review 1 merged (13 findings: 2 high, 5 med, 6 low); fixes merged 017df5c (M6); review 2 dispatched from 2ecc9da |
| 7 | Verification + final summary | pending |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| codex-probe | Codex | task_2357fc7bc9db | ctx_8f9351c9a146 | `~/orca/workspaces/TaskPilot/git-repos-codex-probe` (removed after the probe; run_abd04012c1e4) |
| 0 | Claude Code | task_8a245605c517 | ctx_2844d7366185 | `~/orca/workspaces/TaskPilot/feat-git-repositories-ws0` (from 5ce5997) |
| 1 | Codex | task_8b4862e3f6b5 | ctx_0a1068d67cba | `~/orca/workspaces/TaskPilot/feat-git-repositories-ws1` (from b4d621c) |
| 2 | Claude Code | task_218f18cd763b | ctx_b550c0ae14f5 | `~/orca/workspaces/TaskPilot/feat-git-repositories-ws2` (from b4d621c) |
| 3 | Claude Code | task_529c4f3fe52a | ctx_d031dc23f30e | `~/orca/workspaces/TaskPilot/feat-git-repositories-ws3` (from b4d621c) |
| 4 | Codex | task_97882d335cac | ctx_2a8b9e41e8cb | `~/orca/workspaces/TaskPilot/feat-git-repositories-ws4` (from b4d621c) |
| 5 | Claude Code | task_21c27eabbdd1 | ctx_bd8423c107c1 | `~/orca/workspaces/TaskPilot/feat-git-repositories-ws5` (from b4d621c) |
| 6 | Claude Code | task_2b552b88d200 | ctx_7be9d661bca1 | `~/orca/workspaces/TaskPilot/feat-git-repositories-ws6` (from 06888c9; stack `taskpilot` from the lead checkout, fresh volumes) |
| review1 | Claude Code | task_616a8935895c | ctx_895a7c73e6ff | `~/orca/workspaces/TaskPilot/feat-git-repositories-review1` (from 4028faa; stack without `ai`, default allow-list) |
| review1-fix | Claude Code | task_125d18cde53d | ctx_6d5031f370bf | `~/orca/workspaces/TaskPilot/feat-git-repositories-review1-fix` (from d1fd8dd) |
| review2 | Claude Code | task_a2bc83c60d8b | ctx_3cb13934cf9a | `~/orca/workspaces/TaskPilot/feat-git-repositories-review2` (from 2ecc9da; scope `d1fd8dd..76453fb`) |

## DECISION lines (lead)

- DECISION P1, P2 (first attempt, 26/11/2026): see commit 28e10d7 (stopped at the precondition gate; branch created to hold the
  record).
- DECISION P3 (base branch): the prompt says to create `feat/git-repositories` from `main` HEAD when 3.5a is merged. The branch
  already existed with only the first attempt's record (28e10d7 on 6496758), created by this lead. `main` @ 185bcc9 was merged into
  it (3e2f890) instead of deleting and recreating it: same tree as `main`, no history rewritten, the first attempt stays readable.
  Rejected: deleting the branch (allowed, since this lead created it, but it would lose the record for nothing); a new branch name
  (the prompt fixes the name).
- DECISION P4 (Codex probe): passed again (see Environment). The probe's worktree was removed with `orca worktree rm`; its branch
  `Pablovide/git-repos-codex-probe` (one probe commit, not merged) could not be deleted without `-D`, which section 0 forbids
  ("never force anything"); it is left in place and harmless. The probe file was not merged; its content is in the Environment row.
- DECISION P5 (agents): WS1 and WS4 go to Codex, by the prompt's default rule ("go to Codex when the probe passes, unless you record
  a reason"). Considered keeping WS1 on Claude Code because it edits shared DI and limiter files (the 3.5a M3 reason for WS2); not
  kept: WS1's shared-file edits are one registration block and one limiter policy (C10), the lead reconciles DI anyway, and its
  security-critical part (address filter, credentials callback) is in WS2, which stays on Claude Code.
- DECISION P6 (contract amendments): C1-C14 in `contract.md`. The important ones: C7 (the Api cannot read the Worker-only clone
  volume, so the branch list is a snapshot persisted at each successful sync, new table `RepositoryBranches`); C8 (ports and the
  internal locator seam defined by WS0 so WS2 and WS3 run in parallel); C9 (sync handler in Domain.Impl, testable; the Worker stays a
  thin adapter); WS0 also gets the RabbitMQ publisher and the queue declaration so the Api resolves `IRepositorySyncDispatcher` as
  soon as WS1 lands (Development validates the DI graph at build, 3.5a M16).
- DECISION P7 (baseline Playwright with profile `ai`): not rerun in phase 1; taken from 3.5a phase 7 (C14). Rerun in phase 7.
- Finding L1 (environment, not code): the first baseline `docker compose up --build -d --wait` right after Docker Desktop started
  failed in `db-init` ("Cannot open database \"TaskPilot\" ... Login failed for user 'sa'") while SQL Server was still recovering
  the existing database although its health check was green; a plain `docker compose up -d --wait` a minute later succeeded. Not
  related to 3.5b; noted for phase 7 (fresh volumes avoid it).
- DECISION M1 (phase 2): WS0 integrated (4b1e341, no conflicts). Accepted all its DECISIONs (ws0-report.md), notably: user-info /
  query / fragment reuse `Projects.RepositoryUrlInvalid`; sync commands return `SyncTransition` (Applied / Stale) so stale messages
  are acked, and `Record*` also require status `Syncing` (drops reports of a superseded sync); `UpdateRepositoryLink` returns whether
  something changed; a new URL resets all sync data, a new branch drops only the head, a new credential keeps the sync; branches are
  an owned collection keyed (RepositoryLinkId, Name) with a binary collation, the 500 cap always keeps the default branch; one queue
  `repository-sync` with two message types on the AMQP `type` property (ADR 0104); the two new stubs in `ProjectRepositoryController`
  (where the four repository actions are) rather than `ProjectsController`; ADR 0036 superseded by 0103. Lead: migration
  `RepositorySync` (SyncStatus tinyint NOT NULL default 0 + `CK_RepositoryLinks_SyncStatus`, LastSyncError nvarchar(500),
  HeadCommit nvarchar(40), RepositorySizeBytes bigint, table `projects.RepositoryBranches` with cascade FK), `db/init/010-schema.sql`
  regenerated idempotent (BOM/CRLF stripped) and applied twice through `db-init` on the existing database without error, columns and
  table read back; ADR index 0103-0105; rule-coverage P-11/P-13/P-14 rewired to the new tests (names checked). Checks: build 0
  warnings, format clean, 1637 Domain + 425 Api passed (10 live skipped). WS0's handoff notes added to the WS1/WS2/WS3/WS5 briefs
  (ownership of `ProjectRepositoryController.cs` and the DTOs for WS1; a publish failure after commit must not leave a link
  `Queued`; WS2 may add a second channel in `RabbitMqConnection.cs`). Lead's own leftovers for phase 4: coverage.md status flip,
  overview.md / README.md.
- Finding L2: the baseline Playwright run rewrote 18 screenshots of earlier orchestrations (`docs/orchestration/*/screens/`), as in
  3.5a; reverted (`git checkout`), they are not part of this task.
- WS4 (Codex) finished first (5ad217a): compose config OK, `libgit2-*.so` present in the worker image with no missing library; its
  `up --build -d worker` was NOT RUN (host port 15672 held by the lead's running stack, a different compose project in its
  worktree). Held until WS2, WS3 and WS1 are merged (merge order WS2, WS3, WS1, WS4, WS5); the lead runs the worker in the
  integrated stack instead.
- WS1 (Codex) first pass (840a904) reported `failed`: the six operations, URL policy, credential protector port, limiter and ADR 0106
  are in and build/test green, but the G12 service and HTTP tests were missing. Sent back as a follow-up (task_842dd9cc3e82,
  ctx_fc4991b694c5) with the exact list: service error branches, protect-before-domain, publish-after-save order, idempotent sync,
  dispatcher-failure recovery, HTTP codes/Location/field mapping, no token in any body, keep/clear credential, 429.
- WS5 (Claude Code) finished (458fb2e): screen 06, navigation, `/settings` redirect, repository UI with polling, reassign branch
  datalist; web checks pass; mocked-API browser run 32/32; real API NOT RUN (backend not in its base). Requests for the lead:
  `admin/page.tsx` must read `?tab=projects` and `e2e/screens.spec.ts` lines 47-49 must expect Settings enabled. Held: merged last
  (after WS2, WS3, WS1, WS4), rebased if needed.
- WS3 (Claude Code) finished (1c713a1, dfb6b8d): context provider (Worker-only registration), ADR 0109; 1637 Domain + 548 Api
  passed, LiveGit context on octocat/Hello-World passed; fixture tokens 1856 / 7834 / 25123 at budgets 2k / 8k / 32k. Requests:
  Worker DI with WS2's locator, ADR index, ai-layer.md note, delete-vs-read lock question (to WS2's design at integration). Held
  until WS2 is merged (merge order).
- WS1 follow-up done (62a5e50): 7 service tests + 4 HTTP tests (one parameterised) covering every item of the follow-up list
  (error branches, protect before domain, save-before-publish order, idempotent sync, dispatcher-failure recovery, statuses and
  Location, field mapping, no token in bodies, keep/clear, 429); it also fixed the JSON credential length check and the branch
  field mapping. 1644 Domain + 437 Api passed. Accepted; note for the review: the tests are coarse (several scenarios per test),
  which makes a failure harder to read but loses no coverage. No runtime-generated OpenAPI parity test exists (the fixture
  parity test covers the 66 operations). Held until WS2 and WS3 are merged.
- DECISION M2 (phase 3): merged in the prompt's order WS2, WS3, WS1, WS4, WS5. One conflict (`DomainServiceCollectionExtensions.cs`
  usings of WS1 and WS2, both kept); WS4 and WS5 merged cleanly (WS5 needed no rebase). Accepted every worker DECISION as reported
  (ws<N>-report.md); the ones that shape the system: WS2 syncs as a fresh depth-1 bare clone into `<linkId>.new` swapped in (the
  only shallow path; C3 resolved), its own pinned `https` `SmartSubtransport` (connection pinned to the checked address, so the
  DNS-rebinding risk of G2 is closed instead of recorded), same-host redirects followed only on the first request, no proxy, no
  machine git config, per-host token user names, 3 in-process attempts then dead-letter with "Network error" recorded first (the
  link never stays `Syncing`); WS1 refuses trailing-dot hosts (exact allow-list) and recovers a failed publish by recording
  `Failed(NetworkError)`; WS3 registers the context provider in the Worker only. Requests applied by the lead: WS5's
  `/admin?tab=projects` deep link (Suspense + `useSearchParams`, as the login page) and the `screens.spec.ts` Settings assertion
  (now enabled); `IRepositoryUrlPolicy` is in `AddInfrastructure` (WS1), so the Worker resolves the handler (WS2 request 1).
  Checks after the backend merges: build 0 warnings, format clean, 1667 Domain + 685 Api passed (13 live skipped); after WS4/WS5
  and the fixes: web lint, typecheck, build pass.
- DECISION M3 (phase 4): ADR index 0106-0111; `docs/architecture/README.md` row for git.md; coverage.md "after task 3.5b",
  52 of 66 implemented, the six repository operations moved to "Implemented in 3.5b"; overview.md (Git adapter flow, Worker
  consumes `repository-sync`, `repos` volume worker-only); ai-layer.md "Repository context" section. Authorization parity (66,
  the six covered by ProjectAccess) and the contract-fixture parity test pass (WS1); there is no runtime-generated OpenAPI parity
  test in this repository (WS1 report), so "runtime-vs-contract parity" is the fixture + authorization parity tests. Greps: no
  `LibGit2Sharp` in Domain.Contracts / Domain.Impl sources or projects (the convention test also checks it); no `Process.Start`,
  `ProcessStartInfo` or `"git"` invocation anywhere under `src/`.
- Phase 5 stack: `docker compose down -v` then `up --build -d --wait` (Secrets and rate-limit values exported in the shell, the
  user's `.env` untouched): all services healthy; volume `taskpilot_repos` created; worker log `Git library loaded: LibGit2Sharp
  0.32.0+libgit2-5853918... (x64 - Threads, Https, Ssh, NSec)`, so the native library loads in the real worker image (G10).
  Note: WS4's compose attempt in its worktree created volumes of another compose project (`feat-git-repositories-ws4_*`); left in
  place (section 0: no Docker resources outside this compose project are touched), listed for cleanup by Pablo.
- DECISION M4 (phase 5): WS6 merged (a36e606, no conflicts): 12 API + 6 UI specs, opt-in `docker-compose.e2e-git.yml`
  (`localhost` and `sqlserver` allow-listed, both refused as "Host not allowed."), 4 screenshots, ADR 0112. Its suite runs: default
  stack 200 passed / 22 skipped / 0 failed (2.0 min; a first run had 1 failure in the pre-existing flaky `board.spec.ts:183`
  reorder test, O1, 8/8 on repeat); with the override + `E2E_GIT_FILTER=1` 202 / 20 / 0 (2.1 min). Lead fixes:
  - F1 (security, medium): the Sync limiter ran before authorization and was keyed by project only, so anonymous or no-access
    callers could 429 a project's members. Partition is now project + caller (JWT subject, client IP when anonymous); the
    idempotency rule still bounds the work per project. The `test.fixme` is a normal test; the 429 spec now asserts that another
    member is not affected. projects.yaml text and ADR 0106 amended, contract re-bundled (lint valid) and the JSON fixture
    regenerated. Rejected: limiting inside the service after the guard (a second limiter mechanism).
  - O2: `UnlinkAsync` turned a broker failure after the commit into an error for an unlink that had happened; it now succeeds and
    the orphaned clone is removed by the next successful sync's sibling cleanup (C12) or a volume wipe. New unit test
    `UnlinkSucceedsWhenTheDeletePublishFailsAfterTheCommit`.
  - O1 (flaky `board.spec.ts:183`, existing since 3.3): not touched in 3.5b, noted for Pablo.
  - CI (WS6 request 6): not changed; the repository specs run in the existing e2e job when it has outbound network (GitHub
    runners do), the filter cases stay skipped there. Recorded for Pablo.
  Checks: build 0 warnings, format clean, 1668 Domain + 685 Api passed; api + worker rebuilt in the stack, `api-repository.spec.ts`
  10 passed / 2 skipped (filter, opt-in), `project-settings.spec.ts` passed. The lead's E2E rerun rewrote the four 3.5b
  screenshots; WS6's committed ones kept. ADR 0112 indexed; running-locally.md E2E note for the repository specs.
- DECISION M5 (review 1): `review1.md` merged. 13 findings, none accepted as is; no SSRF bypass and no token leak into a response
  or log was found. Lead decisions handed to the fix worker (`review1-fix-brief.md`): R1-01 a branch with an unreadable date gets
  the Unix epoch (or is skipped) instead of failing the sync; R1-02 publish/compensate with `CancellationToken.None` + own timeout
  and a persisted state timestamp so a `Queued`/`Syncing` older than the sync timeout + margin is re-queued by Sync (no sweep);
  R1-03 narrows G3: a host or port change with `credentials` omitted drops the stored token (path-only changes keep it); R1-04 only
  absent/null/string accepted, whitespace = no token in both operations; R1-05 `rowversion` on RepositoryLinks, a lost Sync save
  answers 202 with the current state without publishing, the Worker treats a conflict as stale after one retry; R1-06 limiter key
  from the parsed GUID; R1-08 more credential-file exclusions; R1-09 non-default ports only when listed as `host:port`; R1-11
  declare topology before exposing the channel; R1-12 timeout capped at 1500 s + consumer resubscribes; R1-13 "Sync now"
  secondary. Lead fixed directly: R1-07 (git.md and ADR 0110 now describe the pinned subtransport, the header-based credential,
  the fresh depth-1 clone + swap and the startup self-check instead of a build check; ADR 0110 carries an amendment note) and the
  docs part of R1-10 (conventions.md rows `Projects.RepositoryNotLinked` 404 and `Projects.RepositoryAlreadyLinked` 409;
  messaging.md diagram with the DLX `taskpilot.agents.dlx`, `repository-sync` and its DLQ). The review's probe projects and the
  two `repository-sync.dlq` messages stay on the stack; phase 7 recreates the volumes.
- DECISION M6 (review 1 fixes): merged 017df5c (no conflicts). All findings fixed as decided in M5 (fix report): new migration
  `RepositorySyncConcurrency` (`SyncStateChangedAt`, `Version` rowversion) and the computed response field `syncStale`;
  `Git:SyncTimeoutSeconds` > 1500 fails startup; the consumer resubscribes on channel shutdown. Lead docs after the merge: schema.md,
  domain-model.md, flows/repository-link.md, running-locally.md (`host:port`), git.md (1500 s cap, resubscribe), ADR 0111
  amendment. Checks: build 0 warnings, format clean, 1693 Domain + 739 Api passed (14 opt-in skipped). Stack recreated on fresh
  volumes (`down -v`, `up --build`): all healthy, `Git library loaded`. A second review cycle (the prompt allows 2) is run on the
  fix diff only, because the fixes changed concurrency, the consumer and the credential rule; the reviewer gets no new scope.
- DECISION M7 (review 2, last cycle): merged; 0 high, 0 med, 2 low; R1-01..R1-13 confirmed fixed. R2-01 fixed by the lead: the
  repository consumer holds one per-process delivery gate across resubscriptions and skips a delivery whose channel closed while
  it waited (Worker build 0 warnings; full test run and E2E rerun still pending). R2-02 (stale wording in conventions.md,
  flows/repository-link.md diagrams, messaging.md) NOT YET FIXED. Full Playwright without `ai` on fresh volumes before R2-01:
  201 passed, 21 skipped, 0 failed (2.1 min).
- PENDING (session stopped at the usage limit): R2-02 docs; ADR 0107 note for R2-01; phase 7 (full dotnet test, redocly,
  web checks, `down -v && up --build`, Playwright without and with `--profile ai`, worker restart keeps a linked repository,
  live Git tests, final summary). Resume with `/orchestration 7`.
