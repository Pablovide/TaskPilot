# Review 2 - what is new since abae22e

Reviewed at the merge of `feat/done-sync-unassign` @ 78ab4d5. Reading only: no build, test or browser was run, so every finding is confirmed in
the code and none is reproduced. Verdict: **one high, two low.** The five findings of review 1 are handled as `status.md` D10 says. R2-01 comes
from the same trigger as R1-01; review 1 missed it.

## Findings

| Id | Severity | Area | file:line | Finding | Suggested fix |
|---|---|---|---|---|---|
| R2-01 | high | S1, pipeline | `src/TaskPilot.Infrastructure.Impl/Git/RepositoryCloneStore.cs:116` (`ReplaceCloneAsync`), `src/TaskPilot.Infrastructure.Impl/Git/Files/RepositoryFileReader.cs:48`, `src/TaskPilot.Domain.Impl/Agents/Pipeline/PipelineRunHandler.cs:390` | **A Done move can make a running pipeline of another task fail.** A run records its base commit before the planner call and reads its files at that commit later (call sites :213 and :367, with model calls in between). Every sync replaces the clone with a fresh depth-1 one. When the branch head moved, the pinned commit is not in the new clone, `Lookup<Commit>` is null and the run ends Failed "The repository is not synced." A merge followed by Done is exactly the case S1 is for. Before this batch only a manual sync or a link change could do it. b58a233 widens the window: a run may now start while the sync is still pending, resolve its base on the old clone and lose it when the sync lands. Tokens spent are lost; Retry works, on the new base. ADR 0160 names only "a clone that is one sync behind". | Keep the replaced clone as the previous one of the link and let `ReadAsync` fall back to it when the commit is not in the current clone (delete it with the link and on "Repository too large"). Test: resolve the base, sync a moved head, read at the old commit. This covers one sync during a run; a second one would still lose the base. If it is not fixed in this batch, record it as a known limitation in ADR 0160 and in the failure table of `pipeline.md`. |
| R2-02 | low | R1-01 fix, docs | `src/TaskPilot.Domain.Impl/Agents/Handover/AgentHandoverService.cs:107`, `docs/adr/0160-every-move-to-done-queues-a-repository-sync.md:34` | "The clone of the last success stays readable" is not always true. After "Repository too large" the clone is deleted and `LastSyncedAt` stays (ADR 0107 says so); after a change to a default branch the clone does not have, no base can be resolved. `HasSuccessfulSync` is true in both, so hand-over and Retry answer 202, the task moves to Doing and the run fails "The repository is not synced." The old check refused with 409 at once. No model call is made. | Accept it and name the two cases in ADR 0160 and in the comment. |
| R2-03 | low | WS2 part C | `web/e2e/api-done-sync-unassign.spec.ts`, "Done without a repository works and syncs nothing" | The second half of the title is not proved: the 404 `RepositoryNotLinked` was true before the move and says nothing about a message. The rule itself is covered by `DoneWithoutALinkDoesNothing`. | Also expect `handledRepositoryMessages(project.id)` to be empty after a short wait when the Worker log is readable, or shorten the title. |

## 1. Fix commits

**`HasSuccessfulSync` per state** (`LastSyncedAt` is not null):

| State | Value | Right? |
|---|---|---|
| Never synced, first sync queued or failed | false | Yes, 409 |
| Later sync Queued, Syncing or Failed | true | Yes, except "too large" (R2-02) |
| URL changed | false, `Update` clears `LastSyncedAt` | Yes; the old clone is never used for the new URL |
| Default branch changed | true | Yes when the clone has the branch, because it holds the tips of all branches; otherwise R2-02 |
| Credential changed | true | Yes, the same repository |
| Unlink and relink | false, new link with a new id and folder | Yes |
| Sync running while a run reads | true | The check is right; the pinned base is R2-01. During the swap itself there is a moment without a clone (ADR 0107), which can fail a read the same way |

**Old rule in texts.** None left. ADR 0127 and its header, the ADR index, ADR 0160, `git.md`, `tasks.yaml`, rule-coverage P-21, `retry.ts` and
`handoverBlockers` agree. `agents.yaml`, `pipeline.md` and ADR 0141 name only the error code or do not mention the check.

**New tests.** They assert what they claim.

- The hand-over and Retry theories assert the later state before they act, so they cannot pass on a Succeeded link.
- The "not synced" tests now use a link that no sync has reached. The retry order test unlinks the repository, so it needed no change.
- `MoveRetryNeverAdoptsATaskVersionWrittenByAnother` has the conditions R1-02 asked for: first save lost, version 2 after the discard, 412, one save.
- 1b1bda8 only excludes Done tasks from the pick, because a Done task refuses the edit the test makes. It weakens nothing.

## 2. Triage D10

Sound, and the reason for accepting R1-03 holds: ADR 0159 accepts the lost message, the link recovers by the stale rule, and since b58a233 a
Queued link no longer refuses a hand-over or a retry. What remains is that other Done moves coalesce into the missing message until the link is stale
(7 minutes by default), and that recovery needs a later Done move or "Sync now". ADR 0160 records this. One precision: C4 fixes how messages are
published, not on which token the move commits, so it is ADR 0159 that carries the decision.

## 3. Specs of part C

**Existing assertions.** None weakened without a contract reason.

| Spec | Change | Judgement |
|---|---|---|
| `api-kanban` "every new move pair" | `assignee: null` instead of Ada | S2 |
| `api-kanban` full lifecycle | Null after ToDo, Ada after every later step | Stronger than before |
| `api-kanban` invalid transitions, blocked task, `taskIn` | Setup order; the Done part uses its own task | Same assertions |
| `api-pipeline`, `agent-handover-ui`, `api-ai-claude-code`, `pipeline-live` | Assign after the promotion | Setup only |
| `support.ts` `dragCard` | Waits for the previous drop overlay | A wait that can only fail, not hide a failure |

**New tests.** Apart from R2-03, none can pass without proving its title.

- Two quick Done moves: one message before, exactly two after the sync ended plus 5 s, counted in the Worker log. If the first sync ends before the
  second move is handled, the test fails instead of passing. It is skipped without network or Docker, as the report says.
- Review to Done: checks that nothing was queued before the move, then a newer `lastSyncedAt`.
- Reopening: state and `lastSyncedAt` are checked for 4 s after both moves.
- Unassign pairs: Ada and the branch are asserted before each move; the answer and a fresh read after it.
- Missing context: asserts the escalation kind, Backlog, the delegator and the question in the note.
- Retry after a move back: 409 in the API spec; in the UI the button is enabled before the move and disabled with its reason after it.
