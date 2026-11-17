# Kanban backend orchestration status (task 3.1)

Lead: Claude Code on `feat/kanban-backend`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked, every
open point is a DECISION line below. Contract: `contract.md` (K1-K13 verbatim + lead amendments A1-A12).

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build -c Release` 0 warnings; format clean; `dotnet test -c Release` 897 Domain + 37 Api = 934 passed; web `lint` / `typecheck` / `build` pass |
| Orca CLI | 1.4.261, runtime reachable |
| Docker | CLI 20.10.22, Compose v2.15.1; daemon was stopped, started by the lead (L4), server 20.10.22 reachable |
| Toolchain | .NET SDK 10.0.301, Node v26.0.0 |
| Base | `feat/kanban-backend` from `main` @ 3192f52 (`feat/walking-skeleton` @ 7526dc6 is merged into main, L1) |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, status, contract, 4 briefs) | done |
| 2 | Dispatch WS0; integrate; build + test | done: merged dccc9eb, 0 warnings, format clean, 946 Domain + 84 Api tests; no migration (L10) |
| 3 | Dispatch WS1 + WS2 in parallel; integrate WS1 then WS2 | done: WS1 merged, WS2 merged a12af71 (AddDomain conflict: kept both lines); 0 warnings, format clean, 1061 Domain + 84 Api |
| 4 | Lead changes (ADR index, overview write path, known gaps, seed fixture A11, coverage.md, parity check) | done; parity check 64/64 no differences after L15 |
| 5 | Dispatch WS3 against the compose stack; integrate | done: WS3 merged b50b1bd (first run 4/7: two real API bugs, L16/L17); after the lead fixes the whole suite passes 12/12 |
| 6 | Cross-review (max 2 cycles) | cycle 1 done (5 findings: 1 high, 1 med, 3 low; 4 fixed in 504c296, 1 accepted); no cycle 2 (L19) |
| 7 | Verification + final summary | done, see Final summary |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_beb4f9b9ea26 | ctx_45d6fb49bacc | `~/orca/workspaces/TaskPilot/feat-kanban-backend-ws0` (run_abd04012c1e4) |
| 1 | Claude Code | task_a2511e32f779 | ctx_461e605cb0a4 | `~/orca/workspaces/TaskPilot/feat-kanban-backend-ws1` |
| 2 | Claude Code | task_ec67f14deff2 | ctx_971f1e66457b | `~/orca/workspaces/TaskPilot/feat-kanban-backend-ws2` |
| 3 | Claude Code | task_1aa05b2ddc43 | ctx_1269b45b3f57 | `~/orca/workspaces/TaskPilot/feat-kanban-backend-ws3` |
| review1 | Claude Code (read-only) | task_dc878e7ac5a1 | ctx_265abddb4ac2 | `~/orca/workspaces/TaskPilot/feat-kanban-backend-review1` |

## DECISION lines (lead)

- DECISION L1: base is `main` @ 3192f52, not `feat/walking-skeleton`. Why: the prompt's own rule (walking-skeleton is merged into main;
  main adds only a zod bump). Rejected: branching from the older feat/walking-skeleton head (would miss the dependabot merge).
- DECISION L2 (A1): error codes follow the published contract `docs/api/conventions.md` (`Concurrency.PreconditionRequired` 428,
  `Concurrency.PreconditionFailed` 412) instead of the `Common.*` names in K4, and the retry exhaustion is `Concurrency.Conflict` 409.
  Why: contract-first; clients already read those codes in the contract; one family for concurrency. Rejected: renaming the published
  codes (contract churn for no gain).
- DECISION L3 (A3-A5): WS0 also owns the shared write guard, the current-user record, the extra ports (max position, access for another
  user, single comment read) and the test fakes. Why: WS1 and WS2 run in parallel and own neither Domain.Contracts nor Infrastructure;
  one guard keeps the access rule in one place for task 3.2. Rejected: each of WS1/WS2 writing its own guard/fakes (duplication and
  merge conflicts).
- DECISION L4: the lead started Docker Desktop (installed, daemon stopped). Why: the prompt allows NOT RUN only when Docker is absent;
  starting the local daemon touches no foreign resource. Rejected: marking every container step NOT RUN as in task 2.7.
- DECISION L5 (A6): `Tasks.AssigneeNotAccessible` is a 400 validation error, identical for unknown/inactive/no-access users. Why: K7 asks
  for a "404-style validation error"; read as "indistinguishable", which is the point of ADR 0033; a 404 on an existing task would be
  misleading. Rejected: 404.
- DECISION L6 (A11): add a seeded member without a team for the K12 404 case (lead-only seed). Rejected: an ungranted demo project
  (visible on every admin screen and screenshot).
- DECISION L7: Orca `worker-start` has no permission flag (same as task 2.7 L8); workers run with the user's agent-launch setting and
  briefs forbid prompting and `ask`.
- DECISION L8: ADR ranges unchanged (0068 last taken): 0069-0071 WS0, 0072-0073 WS1, 0074 WS2, 0075 WS3.
- DECISION L9: seed fixture A11 added by the lead before WS1/WS2 (cff0812); ADR 0049 text updated.
- DECISION L10: WS0 integrated (dccc9eb). No migration: `Version` rowversion already exists. Accepted WS0's four edits outside its owned
  list (EfUnitOfWork registered as `IUnitOfWork` + `IOptimisticUnitOfWork` in Infrastructure DI, two test fakes gaining the new port
  members, and the `Tasks.Commands` namespace exempted from the module-dependency convention test, ADR 0070): each is the minimum needed
  to compile or to let the write guard span Tasks/Projects/Identity. Accepted WS0 fixing 29 pre-existing redocly example warnings.
- DECISION L11: accepted WS1/WS2 DECISION "now is a method parameter, the controller reads `TimeProvider`". Why: the existing
  convention test `DomainNeverReadsTheSystemClock` forbids clock reads in Domain assemblies and outranks the K2/A9 wording; the
  behaviour (testable `now`) is the same. Rejected: relaxing the convention test.
- DECISION L12: moved `Tasks.CommentBodyTooLong` from `CommentCommands` into `TaskErrors` (+ `TaskErrorsTests` row + conventions error
  table row), so every new domain code lives in the error catalogue (K11). WS1's `TaskCommandErrors` reuse existing codes
  (`Common.NotImplemented`, `Validation.Failed`) and stay in Domain.Impl.
- DECISION L13: accepted WS2 "no ETag on comment responses" (the contract declares none on AddComment/EditComment; clients re-read the
  task, the board card version is enough). Accepted WS1 "unknown refinement round answers `Tasks.RoundMismatch`" (does not reveal rounds).
- DECISION L14: `docs/api/coverage.md` gained an "Implementation status" section derived from the controllers (18/64 implemented).
- DECISION L15: parity check (runtime `/openapi/v1.json` of the compose Api vs `docs/api/dist/openapi.bundled.yaml`: operationIds, method +
  path, status codes ignoring 501, header/query/path parameters with `required`, request-body presence) found one difference:
  EditComment declares 409 at runtime (`Projects.Archived`, A3) but not in the contract. Fixed the contract (runtime is right), lint
  valid, re-bundled: 64 contract ops, 64 runtime ops, no differences. 51 operations still declare 501, including the pre-3.1
  `Login`/`RefreshSession`/`Logout`/`GetMe` that answer for real (left as is: outside K11, which covers the 3.1 operations).
- Phase 5 lead smoke (stack): admin and outsider log in (200); CreateTask through the web proxy -> 201, `ETag`, `Location`.
- DECISION L16 (WS3 finding 2, pre-existing since 2.7): `ProjectVisibility.VisibleTo` compared `m.Id.Value == userId`, which EF cannot
  translate, so EVERY member (non-admin) read answered 500: board, project list, task detail, comments and the re-read after writes.
  Earlier e2e only signed in as admin, which short-circuits on `isAdmin`. Fixed by comparing typed ids (`m.Id == new UserId(userId)`),
  9eb72e1. No unit test can reach EF translation without a provider (integration tests are task 3.8); the api-kanban spec is the guard.
- DECISION L17 (WS3 finding 1): `AddTaskPilotAuth` (2.7) registered a second `InvalidModelStateResponseFactory` after Program's and won,
  answering `application/json`. Removed it so `ValidationProblemFactory` is the one factory (K11); moved its `X-Requested-With` ->
  `xRequestedWith` field mapping into `ValidationProblemFactory.FieldName`; `RequestedWithHeader` now returns `ProblemObjectResult`.
  Tests: field-name case and problem result type (Api.Tests 85).
- DECISION L18: an empty UpdateTask patch answered `Validation.Failed` without `errors`; it now reports `errors["body"]` (same key as the
  factory uses for body-level errors), in `TaskErrorFields` and the controller short-circuit.
- RISK R1: the login limiter (10 per 60 s per IP, all e2e traffic comes from one address) is close to the budget of a full Playwright run
  (about 8 logins when green; a failing test restarts the worker and logs in again, then 429 fails unrelated specs). Not changed: it is a
  security default (ADR 0050). Follow-up: an e2e-only `RateLimiting__Login__PermitLimit` in the compose CI job, or a shared login in a
  Playwright global setup.

## Cross-review cycle 1 (`review1.md`, 5 findings)

| # | Resolution |
|---|---|
| 1 high | fixed: `EfUnitOfWork.SaveCheckedAsync` also maps a unique-index `DbUpdateException` (SQL 2601/2627) to `PreconditionFailed`, so a parallel CreateTask that loses on the `(ProjectId, Number)` index retries and ends 201 or 409, never 500. New e2e "parallel creates never answer 500 and never share a number" (6 concurrent POSTs) passes against SQL Server |
| 2 med | fixed: MoveTask to Done ignores `position` and keeps the card's position (as tasks.yaml says); unit test updated |
| 3 low | fixed: empty patch and `title: null` are answered by the service after the guard (A3 order: 404/409/412 first); the malformed-position check stays in the controller as a binding concern, like a malformed If-Match |
| 4 low | fixed: request DTOs keep only `MinLength(1)`; over-long title/description/comment body now answer the catalogued `Tasks.TitleTooLong` / `Tasks.DescriptionTooLong` / `Tasks.CommentBodyTooLong` on every operation (contract schema `maxLength` unchanged for clients) |
| 5 low | accepted: the namespace-wide exemption in `DependencyConventionTests` is documented in ADR 0070, the assembly reference tests still hold and the Contracts model is still checked; an allow-list per module is a follow-up |

- DECISION L19: no review cycle 2. Why: the four fixes are small and local, each is covered by a unit test or the e2e run against the real
  stack (13/13), and cycle 1 found the If-Match atomic path, the access order and archived handling correct. Rejected: a second
  reviewer pass for four localized changes (same reasoning as task 2.7).

## Final summary

**Verification on `feat/kanban-backend` (final tree)**

| Check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | 1061 Domain.Tests + 85 Api.Tests = 1146 pass (baseline 897 + 37 = 934; +212) |
| redocly lint `docs/api/openapi.yaml` / bundle | valid, 0 errors 0 warnings; re-bundle leaves no diff |
| web `npm run lint` / `npm run typecheck` | pass |
| `docker compose down -v` + `up --build -d --wait` | all 5 services healthy from a clean volume |
| Playwright whole suite against the stack | 13 passed (smoke 4, screens 1, api-kanban 8) |
| Runtime-vs-contract parity | 64 contract ops, 64 runtime ops, no differences (status codes ignoring 501, parameters with `required`, body presence) |
| `docker compose down -v` | done; screenshots regenerated by the run were restored (no UI change in 3.1) |

**Operations**

- Implemented in 3.1 (stub -> real): `CreateTask`, `UpdateTask` (title, description, position merge patch), `MoveTask` (ForDrag, manual
  Backlog -> ToDo with `score`), `PromoteTask` (refinement-based; reachable once rounds reach Ready in 3.6), `BlockTask`, `UnblockTask`,
  `AssignTask` (human assignee), `AddComment`, `EditComment`. Optimistic concurrency is real: `ETag` on every task response, `If-Match`
  required (428 missing, 400 malformed, 412 stale or lost race via a conditional UPDATE), append-only writes retry 3 times then 409.
- Still 501: `AssignTask` with an agent (3.7); links and attachments (3.4); refinement operations (3.6); agent runs, proposals,
  checkpoints, summaries (3.7); admin, projects and teams writes (later tasks). Full list: `docs/api/coverage.md`, "Implementation status".
- Not built (Won't for the MVP): task deletion, comment deletion (neither the domain nor the contract has them).

**New ADRs (Accepted):** 0069 manual Backlog -> ToDo promotion (supersedes 0015's Backlog -> ToDo rule), 0070 atomic optimistic
concurrency port (implements 0039, now Accepted), 0071 task details merge patch + one validation problem factory. 0072-0075 were not
needed (workers recorded implementation-level DECISIONs in their reports instead).

**DECISION lines:** L1-L19 above; worker DECISIONs in `ws0-report.md` (14), `ws1-report.md` (10), `ws2-report.md`, `ws3-report.md`;
review resolutions in the cycle 1 table.

**Bugs found beyond the 3.1 scope and fixed:** member (non-admin) reads all answered 500 since 2.7 (L16); a second model-state factory from
2.7 answered `application/json` (L17).

**Deviations from the TFG report (to update in the document):**
- Table 1, module 3 (Kanban): a human can now move Backlog -> ToDo by drag, giving a score (`MoveTask` + `score`); the refinement
  promotion (`PromoteTask`) remains as the agent-assisted path. ADR 0015 is superseded on this point by ADR 0069.
- Table 1, module 4 (AI agents): the analyst agent becomes an aid, not a mandatory gate before ToDo. A manually promoted task may keep an
  open refinement round; resolving that is task 3.6 (DECISION recorded in ws1/contract K6).
- Concurrency error codes are `Concurrency.*` (published contract), not `Common.*` (L2).

**For Pablo to review afterwards**
- L2 (error code family), L4 (lead started Docker Desktop), L5 (`AssigneeNotAccessible` is 400, indistinguishable for unknown/inactive/
  no-access users), L11 (`now` passed in by the controller because of the clock convention test).
- WS0 decision 12 / review #5: the `Tasks.Commands` namespace is exempt from the module-dependency convention test (an allow-list is a
  follow-up).
- RISK R1: the login rate limit (10/min/IP) is close to the e2e budget; a failing test cascades into 429s. Proposed: an e2e-only limit
  in the CI compose job or a Playwright global login.
- The conditional UPDATE and the unique-index retry were verified only through the e2e suite against SQL Server; integration tests are
  task 3.8. 51 operations still declare 501 in `ProducesResponseType`, including the pre-3.1 auth operations that already answer for real.
- e2e tasks accumulate in the "TaskPilot Platform" demo project between runs on the same volume (no delete exists); `down -v` resets them.
- Nothing was pushed. Branch `feat/kanban-backend` (30 commits ahead of `main`) is ready for a PR; worker branches
  `Pablovide/feat-kanban-backend-ws0..ws3` and `-review1` and their Orca worktrees can be removed.
