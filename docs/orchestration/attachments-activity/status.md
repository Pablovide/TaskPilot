# Attachments and activity orchestration status (task 3.4)

Lead: Claude Code on `feat/attachments-activity`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below. Contract: `contract.md` (A1-A11 verbatim + lead amendments C1-C16).

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build TaskPilot.slnx -c Release` 0 warnings; `dotnet format --verify-no-changes` clean; `dotnet test` 1220 Domain + 147 Api = 1367 passed; web `lint` / `typecheck` / `build` pass; implemented operations 38/64; Playwright 99/99 (58.7 s) on a clean compose stack from the phase-1 tree (login 200 / refresh 600, `E2E_MEMBER_PASSWORD` from `.env`); earlier screenshots restored with `git restore` |
| Orca CLI | 1.4.261, runtime reachable |
| Docker | CLI 20.10.22; daemon was stopped, started by the lead (as 3.1 L4 / 3.3); server 20.10.22 |
| Toolchain | .NET SDK 10.0.301, Node v26.0.0 |
| Figma MCP | NOT RUN: only `authenticate` / `complete_authentication` exposed (no session); signing in needs Pablo's browser (C1) |
| Base | `feat/attachments-activity` from `main` @ 3a4b23e |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, contract, status, 5 briefs) | done |
| 2 | Dispatch WS0; integrate; migration for ActivityType 10-14 (C6); checks | WS0 dispatched |
| 3 | Dispatch WS1 + WS2 + WS3 in parallel; integrate WS1, WS2, WS3 (rebased) | pending |
| 4 | Lead changes (ADR index, coverage.md, parity 64/64, overview.md) | pending |
| 5 | Dispatch WS4 against the clean compose stack; integrate | pending |
| 6 | Cross-review (max 2 cycles) | pending |
| 7 | Verification + final summary | pending |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_215ed575b615 | ctx_a6565848aba2 | `~/orca/workspaces/TaskPilot/feat-attachments-activity-ws0` (run_abd04012c1e4) |

## DECISION lines (lead)

- DECISION M1 (C1): Figma MCP not signed in -> every Figma step NOT RUN; 2:257 has no PNG export, so the task detail sections follow
  the 2.7/3.3 screens, the design-system docs and A7's copy. Rejected: starting the OAuth flow (needs Pablo).
- DECISION M2 (C6): the ActivityType check constraint lists 0-9, so A11's "schema should not change" is false: the lead writes one
  migration (CK only) in phase 2 and regenerates `db/init/010-schema.sql`. `ActivityEntries.Data` is `nvarchar(max)`: fits A4.
- DECISION M3 (C2, C3): the actor parameters and the pre-generated attachment id are domain signature changes owned by WS0, which
  also updates the callers (TaskCommands, the seeder's `Assign` line) so later workstreams build on a green tree.
- DECISION M4 (C4): `IDomainEventHandler.HandleAsync` returns `Task<Result>` so "business failure logged and ignored" is observable
  by the dispatcher; there is no implementation yet. Rejected: handlers logging their own failures (no single place, not testable).
- DECISION M5: WS2 may add its service registrations to `DomainServiceCollectionExtensions.cs` and its upload limits to the Api
  `Program.cs` / options in phase 3 (lead-only files otherwise): it is the only phase-3 workstream that needs DI lines (WS1's handlers
  are found by WS0's assembly scan), so there is no conflict, and it keeps WS2's runtime testable. Rejected: lead applying DI lines
  after the fact (WS2's own Api tests would run against an unwired service).
- DECISION M6 (N7 of 3.3): Orca `worker-start` has no permission flag; briefs forbid prompting and `ask`; every worker gets a new
  top-level worktree based on `feat/attachments-activity`, as in 3.2/3.3.
- DECISION M7: ADR ranges unchanged (0085 last taken): WS0 0086-0088, WS1 0089, WS2 0090-0091, WS3 0092, WS4 0093.
