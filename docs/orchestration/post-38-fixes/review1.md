# Review 1 - post-3.8 fixes (read-only cross-review)

Reviewed at 0bf610b, diff from `main` @ cd4b7a1. `dotnet test src/TaskPilot.slnx -c Release`: Domain 2353 passed, Api 817 passed
and 14 skipped. R1-01 to R1-03 were run against the built `EditSet` from a throwaway console project outside the repository. NOT
RUN: web lint / typecheck / build, Playwright, stub tests, any request or SQL against the stack; no screenshot was opened.

## Findings

| ID | Severity | Area | File:line | Finding | Suggested fix |
|---|---|---|---|---|---|
| R1-01 | high | c | `src/TaskPilot.Domain.Impl/Agents/Pipeline/Edits/EditSet.cs` (`ReplaceWholeFile`) | `replaceFile` strips `N\| ` from every line when the content starts with `1\| ` and all lines are numbered, even if the file itself is written that way. File `1\| Alice\n2\| Bob\n`, content `1\| Alice\n2\| Carol\n` gives `Alice\nCarol\n`: the proposal silently removes real text. No test covers it. | Do not strip when the original file's non-blank lines already match the prefix (`AllNumbered(original)`); add the test. |
| R1-02 | high | c | `src/TaskPilot.Domain.Impl/Agents/Pipeline/Edits/SearchMatcher.cs` (`Replace`, `StripNumbers`) | When only the search is wholly numbered, the prefix is also stripped from any matching line of the replacement. Search `2\| foo`, replace `foo\n7\| seven` on `head\nfoo\n` gives `head\nfoo\nseven\n`: the real line `7\| seven` is corrupted. C14a authorizes stripping search lines only. No test covers it. | Strip the replacement only when `AllNumbered(replace)` is true and the file's own lines are not numbered; add the test. |
| R1-03 | low | c | same method | In a file with real numbered lines, a search that does not exist (`9\| alpha`, file has `2\| alpha`) is stripped to `alpha` and applied as a substring: result `2\| beta`. The match is unique but is not the line the model named. | Skip the stripping step when the file contains lines with that prefix. |
| R1-04 | low | f | `web/src/lib/api/retry.ts` (`retryDisabledReason`) | Only `lastSyncedAt` is checked, but `RetryAgentRunService` also requires `SyncStatus.Succeeded`. After a failed or running re-sync, Retry is enabled and answers 409 (F4: disabled with the reason). | Also require `repository.syncStatus === "Succeeded"`. |
| R1-05 | low | a | `docs/api/flows/agent-run.md:63`, `docs/api/flows/reassignment.md:36` | Both still say a retry is the two-step hand-over and that no retry endpoint exists. | Describe `RetryAgentRun`. |
| R1-06 | low | a | `docs/architecture/state-machines/task-status.md` (choreography table) | No row for `ReturnToDoingOnRetry` (it is documented in `pipeline.md` only). | Add the row. |
| R1-07 | low | a | `docs/architecture/state-machines/refinement-round.md:62` | The sequence diagram still shows `Create(existingRounds, maxRounds, ...)`. | Use the signature of line 28. |
| R1-08 | low | a | `docs/domain/rule-coverage.md:192` | E-04 cites `ReassignWithoutContextNoteFails`, which no longer exists. | Cite a current failing-path test. |
| R1-09 | low | a | `docs/adr/0127-agent-handover-service.md` (First assignment, Agent -> human) | The body still says the note defaults to "First assignment" and lists `Tasks.ContextNoteRequired`; the header names only the 400 step as removed by 0137, and not the placeholder. | Name both parts in the header or amend the two bullets. |

## Verdicts

- **(a) Code vs contract and ADRs: pass with doc defects** (R1-05 to R1-09). The code read matches F1-F7 and C1-C16 or a recorded
  DECISION; ADRs 0135-0140 and 0143 agree with it.
- **(b) F6 invariant: pass.** No bypass found.
- **(c) F8: fail** on the prefix stripping (R1-01, R1-02, R1-03). Terminal reasons and ambiguity handling pass.
- **(d) F3: pass.**
- **(e) F2 file lifecycle: pass.**
- **(f) UI: pass** except R1-04.

## Verified without a finding

- **(b)** `RefinementRound.Create` is called only by `AnalystEffects` (behind the fresh-task Backlog check) and `DemoDataSeeder`.
  `AnalystRunQueuer` is the only place that queues an Analyst run and refuses a non-Backlog or blocked task. `AnswerAsync` queues
  only for an Open round on a Backlog task. `Supersede` is called only by the retry path of the queuer. A queue that races a move
  is still cancelled by the handler's start check.
- **(c)** Timeouts end Escalated (pipeline) or Failed (analyst) with `ProviderTimeout`; the Ollama `HttpClient.Timeout` is
  infinite, so the 600 s implementer timeout is effective. Invalid output stores `FailureDetail`; the API maps it and the panel
  shows reason (Cancelled included), escalation kind and detail. A human cancellation has no reason text, as before this batch.
- **(c) ambiguity:** no counter-example found. Exact, decoded and window steps stop at a second match, overlapping ones
  included. `EditSetModifyAmbiguousAfterNormalizationFailsSearchAmbiguous` covers the window step; I saw no test in
  `TolerantEditTests` for ambiguity after number stripping.
- **(d)** `ForDrag` and `transitions.ts` list the same pairs; blocked cards move backward only. `MoveAsync` refuses an active run
  on every status change, not on a same-column reorder. Reopening clears `ResolvedAt`; `Assign`, `Reassign`, `FlagBlocked` and
  `Move` still refuse Done. `PromoteTask` has no run check, which C4 limits to Move.
- **(e)** The file is deleted only after a successful save. Cleanup loads the aggregate with `Include(Attachments)`, keeps keys
  with a row and keys younger than 10 minutes, and keys are validated by pattern and root prefix. `RemoveAttachment` checks
  `If-Match` before the archived rule, unlike other writes: recorded in ADR 0142.
- **(f)** Section headers are native buttons with `aria-expanded` / `aria-controls`; content is unmounted when collapsed and the
  polling hooks stay outside it. Retry buttons use `aria-disabled` with a described reason. Neither dialog has a context note;
  the picker lists humans only. Grep of added lines under `web/src` for hex, `rgb(`, `hsl(`, arbitrary values and `style={`:
  no hits.
