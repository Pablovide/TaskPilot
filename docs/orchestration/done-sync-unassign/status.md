# Done sync + unassign on Backlog/ToDo + fixed shell: orchestration status

Lead: Claude Code on `feat/done-sync-unassign`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below. Contract: `contract.md` (section 2 verbatim + C1-C12). Worker rules: `shared-rules.md`.

## Environment

| Item | State |
|---|---|
| Base | `feat/done-sync-unassign` from `main` @ be59d00 (PR #20) |
| Merged branches | `feat/claude-code-provider` (PR #19) and `feat/postgres` (PR #20) are both in `main` |
| ADR numbers | last on every branch: 0157 (`main`); this batch: 0158-0161 |
| Operations | 69 |
| Baseline backend | build 0 warnings 0 errors; format clean; Domain 2402 passed; Api 897 passed, 30 skipped |
| Baseline Playwright | see `lead-notes.md` |
| Host | Windows 11, Docker 20.10.22 (Docker Desktop started by the lead), .NET SDK 10.0.301, Node 26.0.0, Orca 1.4.324 |
| Codex | codex-cli 0.161.0; one-turn probe answered (`codex exec`, read-only sandbox) |
| Local `.env` | predates PostgreSQL (no `POSTGRES_PASSWORD`); not edited, the lead passes a throwaway value through the shell |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS0 Domain + collector | Claude Code | fixed by the prompt |
| WS1 Handler | Codex | probe passed; Claude Code if it hits its quota (D3) |
| WS2 Web + E2E | Claude Code | fixed by the prompt |
| review | Claude Code | read-only reviewer |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground | done |
| 2 | WS0; integrate; build + test | done (D5) |
| 3 | WS1 + WS2; integrate | done (D6, D7, D11) |
| 4 | Lead: ADR index, parity, docs greps | done (D8) |
| 5 | Cross-review (max 2 cycles) | done, both cycles (D10, D12) |
| 6 | Verification + final summary | done |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_f53c1f2e6d34 | ctx_3fbc03f9d9ea | `done-sync-ws0` (from 742ab17) |
| 1 | Codex | task_0e97017aa7eb | ctx_47a8c82be8c5 | `done-sync-ws1` (from 54e8ae5) |
| 1 (send-back) | Codex | task_7caf4bb9b427 | ctx_2f94e5bc6667 | same worktree |
| 2 (A, B) | Claude Code | task_d374400eced9 | ctx_c0302759a4ab | `done-sync-ws2` (from 54e8ae5) |
| 2 (C) | Claude Code | task_623c2640e78e | ctx_f209efd2d5f2 | same worktree |
| Review 1 | Claude Code | task_b8eff9b391c3 | ctx_2d11d7c7348d | `done-sync-review1` (from abae22e) |
| Review 2 | Claude Code | task_8eaba534c032 | ctx_dc5c1a43df5f | same worktree |

## BLOCKED

Nothing is left. The activity types `Unassigned` and `RepositorySyncRequested` were blocked, because they need a migration that section 0
forbade. Pablo allowed it on 2026-12-27, after the batch was closed. See "Follow-up" at the end.

## DECISION lines (lead)

- DECISION D1 (ADR range): 0158-0161, because 0157 is taken by the PostgreSQL batch. Rejected: the prompt's 0157.
- DECISION D2 (schema change): not made, see BLOCKED. The rule was written for an unmerged `feat/postgres`; it is kept although that
  branch is merged, because the prompt says "do not make it" for exactly this case. Rejected: a migration on this branch;
  carrying the information in `StatusChanged` data (an undocumented substitute for a fixed decision).
- DECISION D3 (Codex): the probe passed, so WS1 goes to Codex. An earlier batch (8/12) saw a passing probe followed by "usage limit"
  on every worker, reset 2/1/2027; if that happens WS1 is dispatched again to Claude Code.
- DECISION D4 (contract amendments): C3 (retry of a Done move that loses only the link's version), C4 (2 s publish limit, lost publish
  left to the stale rule), C5 (a link without credential is queued), C7 (the escalation does not clear), C9 (manual call sites
  unchanged). Reasons in `contract.md`.
- DECISION D5 (WS0 integration, 83ba7b2): merged without conflict, every named test present, no forbidden file touched. Domain 2425, Api
  919 (30 skipped), build 0 warnings. Accepted: typed `Add` overloads on `IPostCommitMessages`; messages left when the 2 s limit is
  used up are logged, not tried. Accepted consequence: Retry of an agent run on a task that a human moved back answers 409
  `Tasks.AgentNotAssigned`; the human hands the task over again. ADR rows 0158, 0159; 0017, 0029, 0086, 0106, 0127, 0135 amended.
- Finding W1 (WS1, Codex, 69dbba8): handler, retry and ADR 0160 match the contract; the tests are sent back. `move` was removed from the
  shared guard theory, seven existing tests were renamed instead of adding new ones, and the "Done move" tests did not run the
  handler, the move and the collector together. Codex itself ran without a quota error (D3).
- WS2 parts A and B done (abcd50d, 7b57981, 110178e), waits for WS1 in the integration order. S5 cause as in `lead-notes.md`; project
  settings has the same defect with a long member list. `shell-scroll.spec.ts`: 8 of 12 fail on the base code, 12 of 12 pass after.
- DECISION D6 (WS1 integration, c6ac10c): second pass (1f18e1a) restores the lost coverage and runs move, handler and collector together.
  Accepted: a Move that loses three saves answers 412, not 409, because it is a conditional write; the module rule lets
  `Projects.Repositories` read the Tasks port, because the event has no project id. The lead ran the live PostgreSQL tests, which WS1
  could not: `DoneMoveSurvivesAConcurrentLinkWriteOnPostgres` first failed on its own setup (a reporter that is not stored), fixed by the
  lead; it passes with the retry and fails without it. ADR row 0160.
- DECISION D7 (WS2 A + B integration, 202eccc): merged without conflict; ADR 0161 not used, because no documented layout rule changed.
  Build 0 warnings, format clean, Domain 2448, Api 939 with the live PostgreSQL tests. Stack rebuilt from this code for part C.
- DECISION D8 (phase 4): ADR rows 0158-0160 present; 69 operations; redocly valid; no doc says that a backward move keeps the assignee (the
  remaining hits are the escalation exception, blocking, and history); git.md has the Done trigger; components.md has the shell rule;
  no forbidden file, package or raw SQL in the diff against `main`; web typecheck and build green.
- DECISION D9 (review timing): review 1 starts while WS2 writes the specs of part C, because the product code is complete. Rejected: waiting,
  which adds only idle time; a product fix after the review is verified by the full suite in phase 6 anyway.
- DECISION D10 (review 1 triage; 1 high, 4 low; all handled by the lead):
  - R1-01 (high) fixed. Closing any task put the link in Queued, and the hand-over and the retry asked for a last sync in state Succeeded,
    so agent work on every other task was refused. Both now use `HasSuccessfulSync`, as do the analyst, the pipeline and
    the hand-over dialog; the web retry reason follows. ADR 0127 amended, rule in ADR 0160. Rejected: only documenting it, because S1 says
    that a sync failure shows on screen 06 only.
  - R1-02 fixed: `MoveRetryNeverAdoptsATaskVersionWrittenByAnother`. This and the R1-01 tests fail when the old behaviour is put back.
  - R1-03 accepted and named in ADR 0160: C4 fixes the collector semantics, the stale rule recovers the link, and after R1-01 it no longer stops
    agent work.
  - R1-04, R1-05 fixed: git.md, ADR 0160, MoveTask, board-move.md, rule-coverage P-18 to P-21. The unassign rule is now T-41, because T-40
    already existed.
- Finding L1 (lead, not from this batch): the live test `AStaleExpectedVersionIsPreconditionFailedAndWritesNothing` took any seeded task and
  failed when it was a Done one. It now picks an open task; the live class passed three runs in a row.
- DECISION D11 (WS2 part C integration, b1f2ad9): merged without conflict; no assertion weakened without a contract reason. `smoke` runs alone,
  because its logout ends every session of the administrator (`lead-notes.md`).
- DECISION D12 (review 2 triage; 1 high, 2 low; all handled by the lead):
  - R2-01 (high) fixed. A pipeline run pins its base commit, and the depth-1 clone made after a merge no longer has it, so "merge, then
    Done" failed the running agents of other tasks. The replaced clone is now kept as `<linkId>.old` and `ReadAsync` falls back to it; a sync that
    moved no branch does not push it out. ADR 0107 amended, rule in ADR 0160. Accepted limit: two syncs that both move branches during one run.
    Rejected: only documenting it, because the new trigger makes the case common; holding syncs back while a run is active (S1: coalescing
    is the only throttle).
  - R2-02 accepted and named in ADR 0160 and in the code comment: no model call is made, and the run says why it failed.
  - R2-03 fixed: the spec also checks that the Worker handled no message for the project.
  - These fixes had no third review, because the contract allows two cycles; they are covered by tests of the store and the reader.
- Finding L2 (lead, there before this batch): `board` "reordering inside a column persists after a reload" reloaded while the write was in flight,
  which cancels it. The test now waits for the answer; 6 of 6 passed. It had failed in the baseline too.
- Finding L3 (lead, there before this batch, fixed in 3c9aebb): a run that ended while the task page was loading left the page on the old task
  status with Reassign disabled, because only an observed active -> finished change refreshed it. It was the baseline failure of
  `agent-handover-ui` "a successful run...". New test "a run that ends while the page loads still refreshes the task" fails on the old page.
- Finding L4 (test only, b88e408): `project-settings` "link by keyboard..." moved the focus before the close event of the dialog.

## Final summary

**State when the batch closed:** everything in the contract was built except the two activity types (see Follow-up).

**What changed**
- S1: every move into Done in a project with a repository link queues one sync, in the unit of work of the move; the message leaves after the
  commit (`IPostCommitMessages`, `PostCommitUnitOfWork`). A pending sync coalesces. The move does not fail because of the sync.
- S1 side effects, found in review: hand-over and retry need one earlier successful sync, not a finished last one (D10); the replaced
  clone is kept for the runs that started on it (D12).
- S2: every transition into Backlog or ToDo removes the assignee, in the domain (`TaskItem.MoveTo`), with `TaskUnassigned`. The card shows it at
  once and goes back on an error.
- S5: below. Also fixed: L1 to L4.

**The exception as built:** `EscalateForMissingContext` passes `keepAssignee: true`, raises no `TaskUnassigned`, and
`HandBackTaskOnMissingContext` reassigns the task from the agent to the person who delegated it, with the question as the note.

**S5 root cause and fix:** `main` scrolled but was not positioned, so absolutely positioned `sr-only` elements (diff table, sync status) were
not clipped by it and made the document taller. `main` and the sidebar are now `relative`, and the shell is exactly one viewport high.

**ADRs:** new 0158, 0159, 0160. Amended: 0017, 0029, 0086, 0106, 0107, 0127, 0135. 0161 not used.

**Tests**

| Suite | Before | After |
|---|---|---|
| Domain | 2402 passed | 2456 passed |
| Api | 897 passed, 30 skipped (live PostgreSQL tests off) | 944 passed, 18 skipped (live PostgreSQL tests on) |
| Playwright | 323 passed, 31 skipped, 3 failed (green alone) | 353 passed, 31 skipped, 0 failed |

Build 0 warnings, format, web lint, typecheck and build clean, redocly 0/0, 69 operations.
The stack was built from empty volumes on 3c9aebb. The first suite on it had one failure (L4); after that test-only fix the whole suite was
green in one run on the same stack. NOT RUN: the opt-in specs with real AI providers, `pipeline-live` with its changed setup included.

**PostgreSQL compatibility:** no change to `EfUnitOfWork.cs`, the DbContext, Conventions, Configurations, migrations, snapshot or `db/init`; no
raw SQL, no package. ADRs from 0158. `feat/postgres` is already in `main`, and `main` has not moved since the base, so no merge conflict is
expected.

**Known limits:** a run still fails if two syncs both move branches while it works (Retry helps); a client that disconnects during the commit
can delay that sync until the link is stale. The fixes of D12 and L3 were made after the last review cycle and are covered by tests only.

**Left for Pablo:** review and merge. The local `.env` needs
`POSTGRES_PASSWORD`. The worker branches and worktrees `Pablovide/done-sync-*` can be removed after the merge.

**Docker:** `docker compose down -v` done. The old `taskpilot-sql-data` and `taskpilot-ollama-data` volumes were not touched.

## Follow-up: timeline entries (2026-12-27, allowed by Pablo)

- Migration `ActivityTypeUnassignedAndSyncRequested` widens `CK_ActivityEntries_Type` to 0..22; `db/init/010-schema.sql` regenerated. Checked on
  a database with the old schema and a stored entry: the script applies, applies again without effect, and keeps the entry.
- `Unassigned` and `RepositorySyncRequested` are written, served and shown (ADR 0161). Entries of one move have a fixed order.
- C2 of `contract.md` no longer applies.
- Tests: Domain 2465 passed; Api 946 passed, 18 skipped with the live PostgreSQL tests on; Playwright 358 passed, 31 skipped, 0 failed. Build 0
  warnings, format, lint, typecheck and redocly clean. NOT RUN: the opt-in specs with real providers.
- Screenshot: `screens/timeline-unassigned.png`.
