# API contracts orchestration status (task 2.5)

Lead: Claude Code on `feat/api-contracts`. Resume with `/orchestration <phase>`.

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build TaskPilot.slnx -c Release` 0 warnings; `dotnet test` 854 passed (from `src/`) |
| Orca CLI | 1.4.229, runtime reachable |
| Redocly | `npx @redocly/cli@latest lint` works (not added to any package.json) |
| Base | `feat/api-contracts` created from `main` @ ac315e8 (architecture PR #4 already merged into main) |

## Deviations from the prompt

- Module files are standalone OpenAPI documents linted directly (`lint docs/api/modules/<file>.yaml`), because a root `paths` map cannot
  `$ref` a whole module file; the lead wires path items into the root at integration.
- `docs/api/openapi.yaml` carries a `/auth/refresh` PLACEHOLDER so `refreshCookie` is used (`no-unused-components`); removed with WS1.

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, status, redocly.yaml, root, common.yaml, stubs, 4 briefs + decisions.md) | done |
| 2 | Dispatch WS1-WS4 (run_50f9bf6c69d9) | done |
| 3 | Integrate WS1, WS2, WS3, WS4 | done: four clean merges, root wired (49 paths), lint green; QueuedAgentRun replaced by agents `RunAccepted`, `TokenUsage` promoted to common.yaml |
| 4 | Lead changes (bundle, coverage.md, README, ADR index) | done |
| 5 | Cross-review | cycle 1 done (35 findings: 5 high, 15 medium, 15 low), all resolved or accepted in `review1-resolutions.md`; fix pass applied. No cycle 2 (documentation-only fixes, all lint/bundle/build/test checks re-run green) |
| 6 | Verification | done: lint 0/0 on root, 5 modules and bundle; re-bundle produces no diff; `src/` and `web/` untouched; build 0 warnings, 854 tests passed (= baseline) |

## Dispatch (run_50f9bf6c69d9)

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 1 | Codex | task_49a723bf7953 | ctx_320ab9afbe35 | `feat-api-contracts-ws1` |
| 2 | Codex | task_75314b67553d | ctx_43f8fa30ef19 | `feat-api-contracts-ws2` |
| 3 | Claude Code | task_6ed3583d46e0 | ctx_b9bd2421c684 | `feat-api-contracts-ws3` |
| 4 | Claude Code | task_e9fcd37010a7 | ctx_d556452237b6 | `feat-api-contracts-ws4` |

First dispatch attempt failed `repo_not_found` (POSIX repo path); no resources were created. Retried with the Windows path.

### Re-dispatch of WS1 and WS2

Both Codex workers could not start any process (`helper_unknown_error: setup refresh had errors`), read nothing, edited nothing, and
ended their turn without `worker_done` (positive proof they stopped). WS1 stopped (`worker-stop`); WS2's terminal was `user_owned`
so it was abandoned (`worker-abandon`, terminal left running). Both retried with `--retry-of` on the same worktrees using Claude Code.

| WS | Agent | Task | Dispatch |
|---|---|---|---|
| 1 | Claude Code | task_49a723bf7953 | ctx_a36d0729f139 |
| 2 | Claude Code | task_75314b67553d | ctx_3800bcf787c3 |

## Cross-review cycle 1 (docs/orchestration/api-contracts/review1.md)

Resolutions are in `review1-resolutions.md`; coverage facts in `review1-coverage-notes.md`. Accepted without change: 34 (conditional
requireds stay documented in descriptions, no `if/then`), 35 (no MoSCoW requirements document exists; `ListComments` raised to Must),
30 (DECISION kept, domain request recorded). Fix-pass dispatch `ctx_93ffa2deb880` (Claude Code, current worktree), reviewer
`ctx_dfca940696b9`. All dispatches settled and released.

## Final summary

**Operations: 64** (identity 5, admin 9, projects 18, tasks 18, agents 14). MoSCoW: 41 must, 19 should, 4 could.

**Proposed ADRs awaiting Pablo's confirmation:** 0032 (refresh token in an httpOnly cookie, R3), 0035 (project/team administration is
Administrator-only at the API), 0039 (optimistic concurrency with ETag/If-Match, R8), 0045 (typed read-only agent outputs and explicit
proposal approval).

**Requested domain changes** (not made, see coverage.md): gaps against R12 (model/cost on activity) and R11 (analyst rationale not
persisted); `Unauthenticated` error kind and identity/agent error codes; keep-credential option and project edit; `TaskItem.Edit`;
`AgentRun.ApproveProposal` and proposal errors; "already promoted" rule; agent retry after a terminal run; revoke refresh tokens on
password change; task 2.7 after-commit publish hook for the `AssignTask` 202.

**Deviations:** modules are linted standalone (a root `paths` map cannot `$ref` a whole file); WS1 and WS2 were re-run with Claude Code
after Codex could not start a shell (`helper_unknown_error: setup refresh had errors`); `x-authz` gained `Anonymous` for login/refresh/
logout; `x-domain-command` may list `A | B` alternatives; no MoSCoW requirements document exists, so the TFG scope-table comparison
could not be made.
