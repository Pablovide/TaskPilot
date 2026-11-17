# Users and RBAC orchestration status (task 3.2)

Lead: Claude Code on `feat/users-rbac`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked, every open
point is a DECISION line below. Contract: `contract.md` (U1-U12 verbatim + lead amendments B1-B12).

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build -c Release` 0 warnings; format clean; `dotnet test -c Release` 1061 Domain + 85 Api = 1146 passed; web `lint` / `typecheck` pass, `build` intermittently FAILED (Next SecurityFatalError, fixed by M2); implemented operations 18/64 |
| Orca CLI | 1.4.261, runtime reachable |
| Docker | CLI 20.10.22, Compose v2.15.1; daemon was stopped, started by the lead (as 3.1 L4), server 20.10.22 reachable |
| Toolchain | .NET SDK 10.0.301, Node v26.0.0 |
| Base | `feat/users-rbac` from `main` @ 045017d (task 3.1 merged as PR #9) |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, Next bump, JSON fixture, status, contract, 5 briefs) | done |
| 2 | Dispatch WS0; integrate; build + test | done: merged e7c8f43, 0 warnings, format clean, 1092 Domain + 101 Api; no migration |
| 3 | Dispatch WS1 + WS2 + WS3 in parallel; integrate WS1, WS2, WS3 (rebased) | done: WS1 dc19a71, WS2 9f59e99, M12 d3b17d2, WS3 6c29e84 (M14) |
| 4 | Lead changes (ADR index, coverage.md, runtime parity, authz parity 64/64) | done (M15) |
| 5 | Dispatch WS4 against the compose stack; integrate | done: WS4 merged 0a43a2e; 31 Playwright tests, twice in a row at the e2e limit and at the default limit (M16) |
| 6 | Cross-review (max 2 cycles) | cycle 1 done (9 findings: 0 high, 3 med, 6 low; 6 fixed, 3 accepted); no cycle 2 (M17) |
| 7 | Verification + final summary | done, see Final summary |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_002987e09258 | ctx_b0fa74557c95 | `~/orca/workspaces/TaskPilot/feat-users-rbac-ws0` (run_abd04012c1e4, reused from 3.1) |
| 1 | Claude Code | task_60dbe8e45b99 | ctx_2b54d287d370 | `~/orca/workspaces/TaskPilot/feat-users-rbac-ws1` |
| 2 | Claude Code | task_80d4f39510a5 | ctx_8a388f47d6bc | `~/orca/workspaces/TaskPilot/feat-users-rbac-ws2` |
| 3 | Claude Code | task_f45d5a9b6a2f | ctx_b94b75e21cd7 | `~/orca/workspaces/TaskPilot/feat-users-rbac-ws3` |
| 4 | Claude Code | task_5bdd8f124507 | ctx_f94720404cc3 | `~/orca/workspaces/TaskPilot/feat-users-rbac-ws4` |
| review1 | Claude Code (read-only) | task_9a1d9315ce8e | ctx_fe8ee7030150 | `~/orca/workspaces/TaskPilot/feat-users-rbac-review1` |

## DECISION lines (lead)

- DECISION M1 (B2): base is `main` @ 045017d, not `feat/kanban-backend`. Why: the prompt's own rule (3.1 is merged into main as PR #9).
- DECISION M2: `next` and `eslint-config-next` bumped 16.4.3 -> 16.4.6 (exact pins, 9ad6ffc). Why: `next build` stopped intermittently
  with `SecurityFatalError` (GHSA-mfr8-8qww-v76h covers 16.3.0-16.4.4), which would fail every worker's acceptance and the CI web image;
  same remedy as 2.7 L10; a patch upgrade of an existing dependency, not a new package. Three consecutive builds pass, `npm audit` clean.
  The build output also carried instructions addressed to an assistant (ask the user, run an upgrade tool): not followed.
- DECISION M3 (B1): a member on an Administrator operation gets 403 `Auth.AdminRequired`, the code already published in
  `conventions.md` and emitted by `ProblemAuthorizationResultHandler`, not the prompt's `Auth.Forbidden`; wrong current password is
  `Identity.CurrentPasswordIncorrect`, policy `Identity.PasswordPolicy`, unknown user `Identity.UserNotFound` (all already in the
  contract). Why: contract-first, as 3.1 L2. Rejected: renaming published codes.
- DECISION M4 (B3, B5, B6): WS0 pre-adds the shared errors; afterwards Users/** + IdentityErrors are WS1's and Teams/** + Projects/** +
  ProjectErrors are WS2's, so the three parallel workstreams never edit the same domain file; `docs/api/**` becomes lead-only after WS0.
- DECISION M5: the lead generated `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json` (U3) and made the Api.Tests csproj copy it to
  the test output (csproj is lead-only).
- DECISION M6 (B7): the rate-limit passthrough in `docker-compose.yml` and the CI env belong to WS4; the default stays 10 everywhere
  except the CI e2e job.
- DECISION M7: no permission flag exists on `worker-start` (3.1 L7); briefs forbid prompting and `ask`.
- DECISION M8 (B9): ADR ranges unchanged (0071 last taken): 0072-0074 WS0, 0075 WS1, 0076-0077 WS2, 0078 WS3, 0079 WS4.
- DECISION M9: WS0 integrated (e7c8f43). Accepted its D1 (list reads keep the SQL `ProjectVisibility` filter, recorded as
  `VisibilityFilter` in `ProjectAccessCoverage`), D4 (team not found = `Common.NotFound`, as projects.yaml publishes, held in
  `AuthErrors`), D7 (`Projects.Access` exempt from the module-dependency convention test, like 3.1's `Tasks.Commands`, ADR 0074).
- Lead check after WS0 (compose rebuilt from e7c8f43): whole Playwright suite 13/13 (3.1 behaviour unchanged by the guard rewiring);
  live probe: ada on `ListUsers` -> 403 `Auth.AdminRequired` problem+json, admin -> 501.
- DECISION M10: `ApiControllerBase.NotImplementedYet` returned a plain `ObjectResult`, so the 501 stub was negotiated to
  `application/json`; it now returns `ProblemObjectResult` (always `application/problem+json`, as 2.7 L15 / 3.1 L17) with a unit test.
  Base class owned by no worker, so the lead changed it while WS1-WS3 run (no overlap with their files).
- DECISION M11: WS1 integrated (dc19a71; 1140 Domain + 118 Api). Accepted: ListUsers ordered by `createdAt`, id as the published
  contract states (U5's "display name" loses to the contract, contract-first as M3); password `StringLength` attributes removed from the
  request DTOs so the catalogued `Identity.PasswordPolicy` is reachable (same reasoning as 3.1 review #4). NOT accepted as final:
  "GetUser returns no teams" - U5 fixes that GetUser returns the user's teams and U8 says a missing field means a contract change, so
  the lead adds `teams` to the user schema after WS2 (team read side) is integrated (M12).
- WS3 finished first; merge held until WS1 and WS2 are in (merge order WS1, WS2, WS3).
- DECISION M12 (U5, U8): GetUser now returns the user's teams through a new contract schema `UserDetail` (`User` fields + `teams` of
  `UserTeam {id, name}`, ordered by name); every other user response keeps `User` (ADR 0075, written by the lead in WS1's unused slot).
  Read side: `IUserReadStore.ListTeamsAsync` (typed-id comparison, 3.1 L16), `UserQueries.GetAsync` -> `UserDetailReadModel`,
  `UserDetailDto`. Contract re-bundled (lint valid) and the JSON fixture regenerated. Rejected: `teams` on `User` everywhere (command
  responses map from the aggregate, which has no teams).
- DECISION M13: WS2 integrated (9f59e99; DI conflicts in `AddDomain` and the query registration resolved as the union of both sides).
  Accepted WS2 D1-D10: notably D1 (a team/project save race answers 409 `Concurrency.Conflict`, no ETags there), D2 (archive/unarchive
  also refuse non-admins in the service, defence in depth behind the policy), D3 (team existence for grants read through the project
  read store to respect the module-dependency convention). Added the conventions row for `Projects.CursorInvalid` (WS2 request).
- After WS1 + WS2 + M12: 0 warnings, format clean, 1219 Domain + 146 Api tests.
- DECISION M14: WS3 integrated by merge (6c29e84), not by rebasing the worker branch (same tree, no history rewrite); no conflicts
  (web only). Web `npm ci`/lint/typecheck/build pass; no raw colours or arbitrary Tailwind values in the admin/shell files. Accepted
  WS3 D1-D8 (teams column from ListTeams, local sign-out after a password change, members see an in-page not-found on /admin).
- DECISION M15 (phase 4): implemented operations are 38/64, not the 39 the prompt expected: U1 announces 21 operations but lists 20
  (1 identity + 6 admin + 8 projects + 5 teams); all 20 are implemented. `coverage.md` updated (3.2 row, 3.5 row, Won't list, closed
  requests); ADR index rows 0075, 0076, 0078; WS4's 0079 pending. Runtime parity on the rebuilt stack: 64 contract ops, 64 runtime ops,
  no differences. `AuthorizationParityTests` covers 64/64. Existing Playwright suite 13/13 on the integrated tree.
- DECISION M16: WS4 integrated (0a43a2e): shared login fixture (`global-setup.ts`, `support.ts` sessions with 429 retry), compose
  passthrough `RateLimiting__Login__PermitLimit` (default unchanged 10), CI e2e job sets 200, api-admin.spec (14) + admin.spec (4),
  4 screenshots, ADR 0079, `web/.gitignore` `e2e/.auth/` (accepted, one line). Suite 31/31 twice at 200 and twice at the default 10 (the
  default runs take 2-3 min because the helpers wait out 429s; CI uses 200). No API/UI-vs-contract failure. Lead doc fixes requested by
  WS4: stale `ChangeMyPassword` text in identity.yaml (revocation and inactive-caller behaviour), per-resource 404 codes in the
  conventions `Common.NotFound` row, ADR 0079 index row; contract re-bundled and fixture regenerated.

## Cross-review cycle 1 (`review1.md`, 9 findings; reviewer ran ~100 live probes: every Administrator operation as a member -> 403, inaccessible = missing -> 404, revocation, LastAdmin, cookie clearing all correct, no secret in responses or logs)

| # | Resolution |
|---|---|
| 1 med | fixed: the admin Projects tab lists `GET /projects?includeArchived=true` under its own key (still refreshed by every `["projects"]` invalidation), so an archived project stays visible and Unarchive is reachable; `admin.spec.ts` now archives and unarchives through the UI |
| 2 med | fixed: `CreateUser` saves with `IOptimisticUnitOfWork.SaveCheckedAsync`; the unique-email race answers 409 `Identity.EmailTaken` instead of 500 (unit test with a failing fake; live: 8 parallel identical creates -> 1x201 + 7x409) |
| 3 med | fixed: `ChangeMyPassword` is rate limited per user (`auth-password`, 5 per 60 s, `RateLimiting__Password__*`, documented in auth.md); authentication now runs before the limiter (no behaviour change for the IP-partitioned login/refresh policies); Api.Tests pins the attribute; live: 6th wrong guess -> 429 |
| 4 low | accepted: the LastAdmin check-then-act race needs two admins demoting each other in the same instant; a real fix needs a serializable transaction or an application lock in the unit of work (lead-only Infrastructure). Recorded as a known limitation; recovery is a database update |
| 5 low | fixed: the self-deactivation warning now states the ADR 0073 residual ("current session keeps working for up to 15 minutes") instead of promising a sign-out |
| 6 low | fixed: disabled tabs are focusable (Tab and arrows reach "AI provider", so its description is announced) and never selected |
| 7 low | fixed: `DependencyConventionTests` no longer skips the orchestrator namespaces wholesale; `Tasks.Commands` may reach Tasks/Projects/Identity/Agents and `Projects.Access` Projects/Identity/Tasks, anything else still fails |
| 8 low | accepted: the guard coverage list is declarative; behaviour is covered by the per-service unit tests and by api-admin/api-kanban e2e (member without access -> 404 on every guarded read and write). Follow-up: an HTTP-level theory per `Guard` operation |
| 9 low | accepted: one `ListProjectAccess` per project in the admin tab is fine at MVP scale (the e2e-polluted dev database is the worst case); follow-up: lazy per-row loading or granted teams on `Project` (contract change) |

- DECISION M17: no review cycle 2. Why: the six fixes are local, each is covered by a unit test or the e2e suite (31/31 after the
  fixes, against the rebuilt stack) and both medium backend fixes were re-verified live; cycle 1 found no authorization hole.
  Rejected: a second reviewer pass for localized changes (same reasoning as 3.1 L19).

## Final summary

**Verification on `feat/users-rbac` (final tree)**

| Check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | 1220 Domain.Tests + 147 Api.Tests = 1367 pass (baseline 1061 + 85 = 1146; +221) |
| redocly lint / bundle (YAML) / bundle (JSON fixture) | valid, 0 errors 0 warnings; re-bundling leaves no diff; fixture up to date |
| web `npm run lint` / `typecheck` / `build` | pass (Next 16.4.6, M2) |
| `docker compose down -v` + `up --build -d --wait` (CI login limit 200) | all 5 services healthy from a clean volume |
| Playwright whole suite | 31 passed (smoke 4, screens 1, api-kanban 8, api-admin 14, admin 4); WS4 also ran it twice in a row at the default limit 10 |
| Runtime-vs-contract parity | 64 contract ops, 64 runtime ops, no differences |
| `AuthorizationParityTests` | 64/64 operations matched to `x-authz` |
| CI YAML | parses (`yaml.safe_load`); actionlint NOT RUN (not installed) |
| `docker compose down -v` | done; 2.7 screenshots restored, the four admin screenshots kept from the clean run |

**Operations:** 38/64 implemented (18 before + 20 in 3.2; U1 announced 21 but lists 20, M15). Implemented in 3.2: `ChangeMyPassword`,
`CreateUser`, `ListUsers`, `GetUser` (+ teams, ADR 0075), `ChangeUserRole`, `DeactivateUser`, `ReactivateUser`, `CreateProject`, `GetProject`,
`ArchiveProject`, `UnarchiveProject`, `ListProjectAccess`, `GrantProjectAccess`, `RevokeProjectAccess`, `ListProjectMembers`, `ListTeams`,
`CreateTeam`, `GetTeam`, `AddTeamMember`, `RemoveTeamMember`. Still 501: AI provider and project repository (7 ops, task 3.5); links and
attachments (3.4); refinement and agent operations (3.6/3.7); `AssignTask` with an agent (3.7). Won't (no domain method): project
rename/edit, team rename/delete, user hard delete, self-registration.

**Authorization matrix as enforced** (pinned to `x-authz` by `AuthorizationParityTests`; live-probed by review 1)

| Level | Enforcement | Operations |
|---|---|---|
| Anonymous (3) | `[AllowAnonymous]` | Login, Logout, RefreshSession |
| Authenticated (5) | fallback policy; team visibility rule in the service for ListTeams/GetTeam | ChangeMyPassword, GetMe, GetTeam, ListProjects (SQL visibility), ListTeams |
| Administrator (17) | `AdminOnly` policy, 403 `Auth.AdminRequired` | AddTeamMember, ArchiveProject, ChangeUserRole, ConfigureAiProvider, CreateProject, CreateTeam, CreateUser, DeactivateUser, GetAiProvider, GetUser, GrantProjectAccess, ListUsers, ReactivateUser, RemoveTeamMember, RevokeProjectAccess, TestAiProvider, UnarchiveProject |
| ProjectAccess (39) | `ProjectAccessGuard` (12): AddComment, AssignTask, BlockTask, CreateTask, EditComment, GetProject, ListProjectAccess, ListProjectMembers, MoveTask, PromoteTask, UnblockTask, UpdateTask; SQL `ProjectVisibility` (4): GetBoard, GetTask, ListComments, ListTaskActivity; pending 501 (23, owning tasks 3.4-3.7) | all 39 answer 404 (same as missing) to a caller without access |

**New ADRs (Accepted):** 0072 authorization levels and the parity test; 0073 refresh-token revocation on role/password change and the
accepted 15-minute residual; 0074 project access guard generalisation; 0075 GetUser returns the user's teams; 0076 team and project
administration services; 0078 code-only admin UI built from the design system; 0079 e2e login fixture and login rate-limit setting
(0077 unused). 0046 and 0056 now Accepted.

**DECISION lines:** M1-M17 above; worker DECISIONs in `ws0-report.md` (D1-D9), `ws1-report.md`, `ws2-report.md` (D1-D10),
`ws3-report.md` (D1-D8), `ws4-report.md`; review resolutions in the cycle 1 table.

**Beyond the task, fixed:** Next.js advisory build failure (M2); 501 stubs answered `application/json` (M10); `ChangeMyPassword` was an
unthrottled password-guessing oracle and the CreateUser email race answered 500 (review 1 #2, #3).

**Deviations from the TFG report (to update in the document):**
- Table 1, module 1 (identity/users): GetUser returns the user's teams (`UserDetail`, ADR 0075); ListUsers is ordered by creation date,
  then id (published contract), not by display name; `ChangeMyPassword` is rate limited per user (5/min) and revokes every session.
- Table 1, module 2 (projects/teams): G1 is enforced as three levels plus a per-project guard; a member calling an administrator
  operation gets 403 `Auth.AdminRequired` (not `Auth.Forbidden`); inaccessible and missing resources are indistinguishable (404).
- G1 / security: a deactivated or demoted user keeps their access token rights for up to 15 minutes (accepted residual, ADR 0073); role,
  password and deactivation changes revoke refresh tokens.

**For Pablo to review afterwards**
- M3 (published codes kept), M11 (ListUsers order), M12 (`UserDetail` contract addition), M15 (U1 count 20 vs 21).
- Accepted review findings #4 (LastAdmin race between two admins demoting each other at the same instant; recovery is a DB update),
  #8 (guard coverage list is declarative), #9 (one ListProjectAccess per project in the admin tab).
- The default login limit (10/min/IP) still makes a full local Playwright run slow (2-3 min of 429 waits); set
  `RateLimiting__Login__PermitLimit=200` locally as `docs/dev/running-locally.md` explains, CI already does.
- Nothing was pushed. Branch `feat/users-rbac` (40 commits ahead of `main`) is ready for a PR; worker branches
  `Pablovide/feat-users-rbac-ws0..ws4` and `-review1` and their Orca worktrees can be removed.
