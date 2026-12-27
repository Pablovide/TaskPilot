# Review 1 - cross-review of the integrated product code

Branch @ abae22e against `main` @ be59d00. Read-only: this file is the only change. Verdict: **one high finding (R1-01), four low.** The unassign
rule, the collector, the retry and the shell do what the contract says; the high finding is a side effect of the new trigger on
code this batch did not change.

## Findings

| Id | Severity | Area | file:line | Finding | Suggested fix |
|---|---|---|---|---|---|
| R1-01 | high | S1, agents | `Projects/Repositories/QueueRepositorySyncOnTaskDone.cs:44` with `Agents/Handover/AgentHandoverService.cs:108` and `Agents/Retry/RetryAgentRunService.cs:126` | Hand-over and Retry need `SyncStatus == Succeeded`. Every Done move now sets the link to Queued, so closing any task makes the hand-over or retry of **every other task of the project** answer 409 `Projects.RepositoryNotSynced` until the sync ends. If that sync fails, or its message is lost, they stay refused until a later sync succeeds; nothing retries on its own. S1 says a sync failure "only shows on screen 06". The clone of the last success is still there, and the pipeline itself only asks for `HasSuccessfulSync`. The web makes it confusing: `handoverBlockers` (`web/src/lib/api/pipeline.ts:300`) does not report Queued, Syncing or Failed, so the dialog lets the user submit and the 409 says "has not been synced successfully yet". | Let both services accept `HasSuccessfulSync` (`LastSyncedAt` not null), as the pipeline, the analyst and the hand-over dialog already do, and align `retryDisabledReason`. Amend ADR 0127 / C13 and the tests that pin the old rule (`HandoverRepositoryNotSynced409`, `HandoverPreChecksRunInContractOrder`, the retry order test, the retry case in `logic.spec.ts`). `tasks.yaml` already says "has a successful sync". If the strict rule must stay, record the consequence in ADR 0160. |
| R1-02 | low | C3, tests | `Tasks/Commands/TaskCommands.cs:182` | No test protects the main safety rule of the retry: the second attempt must use the same expected version. With a mutation that reloads without If-Match and adopts the new version (a silent lost update), all 2448 Domain tests and the 31 collector, Done-pipeline and dispatch tests still pass. The code itself is right: a throwaway test (first save fails, the task version moves from 1 to 2 on discard) gets 412 after one save. | Add that test to `TaskCommandsTests`: `FailNextSaves = 1`, `OnDiscard` sets version 2; expect 412 and `SaveAttempts == 1`. |
| R1-03 | low | S1, C4 | `Tasks/Commands/TaskCommands.cs:195` | The Done move commits on the request token. If the client disconnects while the database commits, the save can throw although the row is stored; the decorator then drops the message and the link stays Queued for the stale time (7 minutes by default), during which other Done moves coalesce into a message that does not exist. ADR 0159 accepts this, but `ProjectRepositoryService.CommitAsync` avoids exactly this case (3.5b R1-02), and R1-01 makes it cost more. From reading and `ThrowingSaveDiscardsMessagesAndRethrows`; not reproduced on a database. | Save a move into Done on a token of its own with `AfterRequestTimeout`, or keep it and name the case in ADR 0160. |
| R1-04 | low | S1, docs | `docs/adr/0160-every-move-to-done-queues-a-repository-sync.md:12`, `docs/architecture/git.md` "Sync when a task is done" | The text says that a context read after completion should see the merged work. A Done move that finds the link Syncing is coalesced even when that sync has already fetched, so work merged after the fetch waits for the next trigger. The contract fixes the coalescing, so the code is right and the text promises too much. | One sentence in both: a sync that is already fetching may miss the newest merge; the next Done move or "Sync now" brings it. |
| R1-05 | low | S3, docs | `docs/domain/rule-coverage.md`, `docs/api/modules/tasks.yaml:225` (MoveTask), `docs/api/flows/board-move.md` | S3 asks for rule-coverage. It has T-40 and E-04b for the unassign rule, but no row for the Done sync or the collector (no mention of ADR 0159, 0160 or their tests). The MoveTask description and flow do not say that a move to Done queues a sync. | Add rows for the trigger, coalescing, publish after commit and C3; one sentence in MoveTask, then re-bundle. |

C# paths are below `src/TaskPilot.Domain.Impl/`.

**R1-01 evidence.** Throwaway test over `HandoverFixture`: link Succeeded, a second task raises Review -> Done, the real handler runs; `HasSuccessfulSync`
is still true, `AssignAsync` to the agent on the first task fails with `Projects.RepositoryNotSynced`, and again after `RecordSyncFailed(NetworkError)`.
Retry has the same condition (read, not run).

## Verdict per item

| Item | Verdict | Evidence |
|---|---|---|
| (a) Unassign | Pass | `Status` is written only in the initial creation (`TaskItem.cs:51`) and in `MoveTo` (:680); all nine transitions go through it and only the escalation passes `keepAssignee` (:333). Seeder promotes before it assigns. Hand-over takes the first-assignment path. Retry answers `AgentNotAssigned`, and the web disables it with the matching reason. A Retry that races a move back leaves a run that fails cleanly at the start check (`PipelineRunHandler.cs:85`). The specs that assign before ToDo (`agent-handover-ui`, `api-pipeline`, `pipeline-live`) are WS2's open list |
| (b) Messages | Pass | M04, M05, M06, M13 below. No product code outside the registration names `EfUnitOfWork`, no explicit transaction exists, so Api, Worker, seeder, executor and sweeper all get the scoped decorator. A handler that throws also drops the messages |
| (c) Coalescing | Pass, with R1-03 and R1-04 | See the interleavings |
| (d) Done move | Pass, with R1-02 | Guard answers 412 on a stale If-Match before any save. Each attempt starts from `DiscardChanges` and a fresh load, with the same `now`; activity entries and messages of a lost attempt are dropped. The answer and its ETag are re-read after the commit. Publishing has 2 s in total. The hand-over is what the sync does affect: R1-01 |
| (e) Shell | Pass | See the browser check. No raw colour or arbitrary value in the changed `web/src` lines |
| (f) Docs, ADRs, tests | Pass, with R1-01, R1-02, R1-04, R1-05 | ADRs 0158-0160 match the code. Every test named in the reports and in the changed rule-coverage rows exists, except the old name WS0 lists as renamed. 12 of 13 mutations are caught |
| (g) PostgreSQL | Pass | No change to `EfUnitOfWork.cs`, the DbContext, Conventions, Configurations, migrations, snapshot, `db/init`, project files or lockfiles. No raw SQL. New ADRs 0158-0160. `Unassigned` and `RepositorySyncRequested` are absent from code, web and API |

## Interleavings tried (c)

By reading, except where a test is named. The link has its own `xmin` token, and task and link are saved in one transaction.

| Interleaving | Result |
|---|---|
| Two Done moves both read Succeeded | One commits; the other conflicts, retries, finds Queued, coalesces: one message (`DoneMoveSurvivesAConcurrentLinkWrite`) |
| Done move and manual Sync | Same; if the move wins, `SyncAsync` publishes nothing and answers the stored state |
| Handler reads Queued or Syncing while the Worker records the result | No link write, so no conflict; R1-04 |
| Stale Syncing, the Worker is alive after all | The link is queued again; the late report finds Queued and is Stale. Two messages, intended |
| Publish fails, hangs, or the process dies after the commit | Queued with no message; recovery is the next Done move or "Sync now" once stale. It exists but is not automatic, see R1-01 |
| Three lost saves in a row | 412, nothing published. Needs three link writes by others between load and save; not a practical case |

## Mutations

Run in copies outside the worktree, which was never changed. Each ran all Domain tests and the collector, Done-pipeline and dispatch tests of Api.

| Mutation | Caught by (one of) |
|---|---|
| M01 ToDo does not clear | `EveryTransitionIntoBacklogOrToDoClearsTheAssignee` |
| M02 escalation clears | `MissingContextEscalationHandsTheTaskBackToTheDelegator` |
| M03 `TaskUnassigned` before the status event | `UnassigningRaisesTaskUnassignedOnceAfterTheStatusChange` |
| M04 failed save keeps the messages | `FailedSaveDiscardsMessages` |
| M05 pending list not cleared | `MessageIsPublishedOnceAcrossTwoSaves` |
| M06 `IUnitOfWork` is `EfUnitOfWork` | `BothUnitOfWorkPortsResolveToTheSameDecorator` |
| M07 no coalescing | `PendingSyncIsCoalesced`, `TwoDoneMovesPublishOneSync` |
| M08 stale link never queued again | `StalePendingSyncIsQueuedAgain` |
| M09 archived project queued | `DoneInAnArchivedProjectDoesNothing` |
| M10 no retry | `DoneMoveSurvivesAConcurrentLinkWrite`, `MoveGivesUpAfterThreeConflicts` |
| M11 retry ignores If-Match | **not caught: R1-02** |
| M12 retry without `DiscardChanges` | `DoneMoveSurvivesAConcurrentLinkWrite` |
| M13 `DiscardChanges` keeps the messages | `DiscardChangesDiscardsMessages` |

## Browser check (e)

Chromium against the web of the running stack, with every `/api/v1` call answered inside the browser, so nothing reached the API. A 5000 px block
and an `sr-only` span were added at the end of `main`; then `main` and the document were scrolled to the end.

- `/projects`, board, project settings, `/settings` (it shows Projects) and `/admin`, at 1440x900 and 1280x800: document exactly one viewport,
  scrollTop 0, no horizontal overflow, `main` scrolled, sidebar at y = 0 and full height.
- Board: the portalled Move menu opens 4 px below its button, the New task dialog is centred in the viewport, the document stays at 0.
- `/login`: one viewport, `main` static, unchanged. The loading state is a separate `min-h-screen` main without the shell (read only).
- `StatusMessage` is `fixed` outside `main`; `relative` without a z-index creates no stacking context (read only).
- Not checked by me: the task detail (my mocked task was not complete enough to render) and drag and drop. WS2 reports `shell-scroll.spec.ts` 12 of
  12, which covers the task detail and its anchors, and `board.spec.ts` for drag and drop.

## Commands

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2448 passed; Api 926 passed, 31 skipped (opt-in live tests) |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |

NOT RUN: the live PostgreSQL tests (they write to the database in use; the lead reports them green), the Playwright suite, web lint, typecheck and
build, and the redocly lint.
