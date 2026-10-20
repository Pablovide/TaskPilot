# Architecture orchestration status (task 2.4)

Lead: Claude Code on `feat/architecture`. Resume with `/orchestration <phase>`.

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build -c Release` 0 warnings; `dotnet test -c Release` 790 passed |
| Orca CLI | 1.4.229, runtime reachable |
| Codex | codex-cli 0.161.0 |
| Docker | CLI 20.10.22 installed but daemon NOT running: container checks NOT RUN; `docker compose config -q` passed (only "variable not set" warnings because `.env` is absent) |
| Base | `feat/architecture` created from `main` @ 4ea5137 (deviation: the brief said `feat/persistence` HEAD; PR #3 already merged it into main and `feat/persistence` is an ancestor of main) |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, status, 5 briefs) | done |
| 2 | Dispatch WS1-WS5 (run_c962034c9ddb) | done |
| 3 | Integrate WS1, WS2, WS3, WS4, WS5 | done, build clean after each (808 / 823 / 841 / 844 / 854 tests by merge step) |
| 4 | Lead changes | done: migration `AgentRunStateMachine` + idempotent `010-schema.sql` (applied twice on LocalDB, columns verified), `EfUnitOfWork` dispatches domain events (`NoOpDomainEventDispatcher` default), ADR and architecture indexes, rule-coverage T-33/T-34, A-19/A-27 fixed, A-30..A-32 added |
| 5 | Cross-review | cycle 1 done (23 findings, 0 high); see below. No cycle 2: all fixes were documentation and the three commands were re-run green |
| 6 | Verification | build 0 warnings, format clean, 854 tests passed, EF model drift none (reviewer), compose config OK; container checks NOT RUN |

## Dispatch (run_c962034c9ddb)

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 1 | Codex | task_d10e7017d316 | ctx_f9eb96f7fb77 | `~/orca/workspaces/TaskPilot/feat-architecture-ws1` |
| 2 | Claude Code | task_4e7a507b4539 | ctx_98c649106750 | `~/orca/workspaces/TaskPilot/feat-architecture-ws2` |
| 3 | Claude Code | task_796259927872 | ctx_604d515e7b10 | `~/orca/workspaces/TaskPilot/feat-architecture-ws3` |
| 4 | Codex | task_d92e9ba33a00 | ctx_6b09c76372dc | `~/orca/workspaces/TaskPilot/feat-architecture-ws4` |
| 5 | Codex | task_6d2bddb73a71 | ctx_a2108d14e90f | `~/orca/workspaces/TaskPilot/feat-architecture-ws5` |
| review | Claude Code | task_4e6e16ae5151 | ctx_c7435033a33d | current worktree, read-only |

Branches are prefixed by Orca (`Pablovide/feat-architecture-wsN`). All dispatches settled and released. WS1 (Codex) could not run a
shell (`helper_unknown_error`) and left its docs uncommitted; the lead committed them unchanged (e59452f) and re-ran build/format/test
after every merge.

## Cross-review cycle 1 (docs/orchestration/architecture/review1.md)

| # | Finding | Resolution |
|---|---|---|
| 1 | messaging.md dispatch diagram contradicts `EfUnitOfWork` | fixed |
| 2 | Runs queued by handlers are never published after commit | accepted: DECISION in messaging.md and ADR 0029; sweep covers it; hook chosen in task 2.7 |
| 3 | Sweep heartbeat / stale-run query / index do not exist | accepted: designed (OPEN) in messaging.md and ADR 0026; building them is task 2.7 |
| 4 | `EfUnitOfWork` re-dispatches on retry; no test | accepted: documented (failed unit of work discards its context, handlers idempotent); no Infrastructure test project, test deferred to 2.7 |
| 5 | rule-coverage A-19 / A-27 stale, no rows for new rules | fixed (A-30..A-32, T-33, T-34) |
| 6 | overview / ADR 0003 say RabbitMQ absent from compose | fixed |
| 7 | overview cites ADR 0009 for the vendor | fixed (ADR 0021) |
| 8 | ADRs 0001-0009 share boilerplate options | fixed: real options and consequences per ADR |
| 9 | WS1 report says verification not run | accepted: lead re-ran all commands after merge |
| 10-11 | status.md stale, "request to lead" wording | fixed |
| 12 | ADR header format inconsistent | fixed: all 29 follow the README template |
| 13 | delivery decision `attempt` source ambiguous; DeadLetter leaves run active | fixed: DECISION in messaging.md (row attempt; DeadLetter marks the run Failed) |
| 14 | DLX mechanism not written | accepted: adapter detail for 2.7 |
| 15 | ADR 0014 sweep wording | fixed |
| 16 | LLM retry owner unclear | fixed: DECISION in ai-layer.md (Domain stage helper, built in 2.7) |
| 17-18 | overview details | fixed |
| 19 | rework gap (`StartDoing` only from ToDo) | recorded as G7 in task-status.md |
| 20 | refinement-round.md `Create` signature cosmetic | accepted |
| 21 | no CK >= 1 on limit columns | accepted: consistent with the other limit columns, later migration |
| 22-23 | report staleness / coverage summary | accepted, no action |

## Final summary

**Done:** layers, state machines (AgentRun, TaskStatus, RefinementRound), AI layer, messaging and 29 ADRs are written under
`docs/architecture` and `docs/adr` with Mermaid diagrams. Code: AgentRun D3 a-e (`EscalationKind`, token-budget escalation, `Attempt`,
`MaxAttempts`, `Interrupt`), `TaskTransitions.ForDrag`, LLM ports and agent output contracts, messaging ports and
`AgentRunDeliveryDecision`, RabbitMQ in compose, `EfUnitOfWork` event dispatch, migration `AgentRunStateMachine`. Tests 790 -> 854.

**Proposed ADRs awaiting Pablo's confirmation:**
- ADR 0015: a human drag Backlog -> ToDo is not allowed; only `PromoteToToDo` moves a task out of Backlog.
- ADR 0021: which commercial LLM vendor sits behind the `Microsoft.Extensions.AI` adapter.

**Deviations from the TFG report:** the layer table lists Domain, Application, Infrastructure, API; the code has no Application project
(application logic in Domain, Worker as a second host, ADR 0002). The report should also mention RabbitMQ and the Worker host, which the
original layer list omits.

**Open for task 2.7 / 3.5:** RabbitMQ publisher/consumer and sweep (heartbeat column, stale-run query, index), the handler-queued run
publish hook, in-process handlers G1-G7, `EfUnitOfWork` dispatch tests, LLM/Git/secret adapters, DLX declaration.
