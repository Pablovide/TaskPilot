# Review 2 - verification of the review 1 fixes (tasks 3.7 + 3.8)

Reviewer: Claude Code, read-only on product code. Branch `feat/agent-pipeline` @ 7f8ae9e (fix commit 61c9d1a plus docs). The
stack is the lead's checkout (same commit) with `docker-compose.e2e.yml`, rebuilt with the fixes (api/web/worker containers
newer than 61c9d1a). No service was restarted. Probe scripts lived in the session scratchpad. Credentials were read from the
lead's `.env` and never printed.

## Summary

**All 5 FIXED findings confirmed and all 4 ACCEPTED reasons hold. No regression in behaviour. 3 new low findings: one doc
inaccuracy in the R1-03 fix, and two residual gaps of R1-01/R1-02.**

- R1-02 live: 0 of 6 tasks went back to the wrong delegator (review 1: 1 of 4).
- `EditSet` fallback: it never changes a file that a raw match would have changed, so it is not a regression (see "Regression
  check").

## Verdicts

| Id | Status in status.md | Verdict | Evidence |
|---|---|---|---|
| R1-01 | FIXED | **confirmed** | **Code.** `EditSet.cs:166-176` tries the decoded search only when the raw search (after the CRLF retry) has 0 hits and contains `&lt;`/`&gt;`/`&amp;`. It requires the decoded form to occur in the file, decodes the replacement too, and goes through the same uniqueness check (a decoded search found twice is still refused). `Unescape` (`:196`) decodes `&amp;` last. All three templates explain the entities: `implementer.v1.md:35-37`, `planner.v1.md:35-36`, `reviewer.v1.md:33-34`.<br>**Tests.** `ModifyRawSearchWithGenericsAndAndAndReplaced`, `ModifyEscapedSearchCopiedFromThePromptIsDecoded`, `ModifyLiteralEntityInFileIsNotDecoded` (with the rest of `EditSetTests`): green (T1).<br>**Inverse check.** A port of `Escape`/`Unescape` gives `Unescape(Escape(s)) == s` for 471,453 strings over `&<>;ltgamp x`: every string up to length 5, plus 200k random strings each of lengths 6 and 7 (T3).<br>**Live.** Not probed: the stub's outputs are fixed and the fixture repository has no `<`, `>` or `&` (same limit as R1-09). Residual gap: R2-02. |
| R1-02 | FIXED | **confirmed** | **Code.** `TaskItemRepository.cs:65,68,70` includes `Comments.OrderBy(CreatedAt)`, `Reassignments.OrderBy(At)` and `Summaries.OrderBy(At)`. Every consumer also orders by `At` itself: `HandBackTaskOnMissingContext.cs:52`, `AddRunSummaryOnPipelineRunFinished.cs:36-38`, `TaskMemoryProvider.cs:49-50,63`. `TaskReadStore.cs:73` orders by `At`. A grep for `[^1]`/`Last*`/`First*` on aggregate collections outside tests finds only `AgentHandoverActivityHandler.cs:32`, which reads the tracked instance inside the same unit of work (safe, as review 1 said), plus `Stages` reads that load ordered (D4).<br>**Tests.** `HandBackGoesToTheLatestDelegatorWhateverTheLoadOrder`, `MemoryLatestHandoverByTimeNotListPosition`, plus all `ChoreographyTests` and `TaskMemoryProviderTests`: green (T1).<br>**Live (P47/P48 repeated, 6 tasks).** Ada hands over with ALPHA (`[stub:pipeline-missing]`), the task goes back to Ada in Backlog, Grace moves it to ToDo and hands over with BRAVO. Result on all 6 tasks: run 2 Escalated MissingContext, task Backlog assigned to **Grace**, hand-back by the Agent to Grace, run-2 summary Partial quoting **BRAVO** and not ALPHA, 4 reassignments in `at` order. Wrong delegator 0/6, wrong instruction 0/6 (P47, P48). Test gap: R2-03. |
| R1-03 | FIXED | **confirmed, with a doc inaccuracy (R2-01)** | **Docs.** `conventions.md:123-124` and `agents.yaml:742-744` now name `Validation.Failed`.<br>**Tests.** `AddTaskSummaryEmptyOrTooLong400`, `AddTaskSummaryOutcomeRequired400` (plus `AddTaskSummaryHuman201`, `AddTaskSummaryNoAccess404`) assert the code: green (T2).<br>**Live.** 4001 characters: `400 Validation.Failed`, `errors.body` (P60). A missing `outcome` answers `400 Validation.Failed` with `errors.body` (the deserializer's "missing required properties including: 'outcome'") and `errors.request`. It has **no `errors.outcome`**, which the new docs promise (P62). |
| R1-04 | ACCEPTED | **reason holds** | `ActivityEntryRepository.cs:23-24` and `TaskReadStore.cs:183` sort by `OccurredAt` then `Id` descending. The order is deterministic and paging is stable. Which of two same-instant entries comes first is arbitrary but fixed, and no contract specifies it. |
| R1-05 | ACCEPTED | **reason holds** | Live: Ada, a member, shows as "Ada Lovelace -> AI Agent" in the reassignment history (`screens/r2-run-panel-planner.png`). "Teammate" stays limited to non-member actors such as the admin. The label is cosmetic and does not change behaviour, so a follow-up is the right call. |
| R1-06 | FIXED | **confirmed** | `TaskCard.tsx:91-92`: the row is `flex-wrap`, and the assignee group is `shrink-0 max-w-full` (truncation only beyond the card width). Live: the card reads "AI Agent" in full with the "Planning" chip beside it, so the name is no longer cut (`screens/r2-board-agent-card.png`, `screens/r2-board.png`). A long name now pushes the chip to the next row instead of cutting the name. |
| R1-07 | FIXED | **confirmed** | `AgentRunPanel.tsx:168-170` shows the counter only when `nextStage === "Reviewer"` or a Reviewer stage exists. Live (`[stub:pipeline-slow]`):<br>- Planner running: header "Agent run Running" with no counter (`screens/r2-run-panel-planner.png`).<br>- Reviewer next or running: "Running Review 1/3", and the Reviewer chip "running · Review 1/3" (`screens/r2-run-panel-reviewer.png`).<br>- Succeeded: "Review 1/3". |
| R1-08 | ACCEPTED | **reason holds** | No change since review 1. The `files`/`diff` sections stay unbounded, and `PipelineRunHandler` escalates `TokenBudget` before a call that would overrun. The budget is never exceeded. Telling the planner its files budget improves UX and is not needed for correctness, so 9b is a fair place for it. |
| R1-09 | ACCEPTED | **reason holds** | The fixture repository (octocat/Hello-World) is read-only, and the stub's outputs are fixed, so a hostile repository file cannot be planted live. The path/exclusion/size/injection unit tests named in review 1 still exist and pass. A `[stub:pipeline-hostile]` scenario stays optional. |

## Regression check

**Can the decoded-search fallback in `EditSet` change a file differently from what a raw match would? No.**

1. **The raw path is unchanged.** The fallback is reached only when the raw count, after the existing CRLF retry, is 0.
   - Raw count 1: the edit is applied exactly as before 61c9d1a.
   - Raw count 2 or more: still "appears more than once".
   - A file that really contains `&lt;` is matched literally first (`ModifyLiteralEntityInFileIsNotDecoded`).
2. **The fallback only turns a former "not found" into an edit.**
   - It requires the decoded search to occur in the file, and it goes through the same uniqueness rule.
   - `Unescape` is the exact inverse of `PromptBuilder.Escape` (T3). So a search copied faithfully from the escaped `files`
     section decodes to the exact file text.
   - It composes with the CRLF retry: an LF, escaped search on a CRLF file is converted first and then decoded.
3. **The size cap is unaffected.** It is counted on the model's (escaped, so longer) text before decoding, so it is
   conservative.
4. **The one way it can differ from the model's intent** is an edit that mixes conventions: an escaped `search`, plus a `replace`
   written raw that contains a literal entity on purpose (for example adding `&amp;` to an HTML file). The replacement is
   decoded wholesale, so the entity becomes `&`. The prompt asks for raw text everywhere, and an edit that becomes a no-op is
   refused ("the edits change nothing"). This is an edge case of non-compliant output and is recorded as part of R2-02.

**Other fixes.**
- The ordered includes only add `ORDER BY` to the split queries.
- `AsSplitQuery` with filtered includes is supported. The Domain and Api test runs below are green, and live hand-over,
  hand-back, summary and memory paths behaved correctly in P47.
- The R1-06 and R1-07 web changes showed no visual regression in the screenshots.

## New findings

| Id | Sev | Finding | Evidence | Fix |
|---|---|---|---|---|
| R2-01 | low | **The R1-03 doc fix names a field that is never returned.** `conventions.md:124` and `agents.yaml:742-744` say a missing `outcome` answers `Validation.Failed` with `errors.outcome`. The API answers with `errors.body` (the root key that `ValidationProblemFactory` uses for the deserializer's "missing required properties including: 'outcome'") plus `errors.request`. A client cannot tell this apart from a body-length error by key. `AddTaskSummaryOutcomeRequired400` asserts only the code, so it does not catch the gap. | P62: `{"body":"note"}` -> 400 `{"body":["JSON deserialization ... missing required properties including: 'outcome'."],"request":["The request field is required."]}`. `{"outcome":null}` -> `errors.outcome` + `errors.request`. `AddTaskSummaryRequest.cs:11` (`required SummaryOutcome Outcome`). | Make `Outcome` a `SummaryOutcome?` with `[Required]`, so DataAnnotations reports `errors.outcome`. Alternatively, document `errors.body` for a missing outcome. In both cases assert the error key in `AddTaskSummaryOutcomeRequired400`. |
| R2-02 | low | **R1-01 residual: an escaped `replace`/`content` is still written literally when the search needs no decoding.** The fallback runs only when the raw search misses. A Modify whose `search` has no `<>&` but whose `replace` copies escaped text (`a &lt; b`), and every Create `content`, reach the patch with literal entities. The second half of R1-01 is therefore mitigated only by the new prompt lines; the reviewer prompt now flags `&amp;lt;` in a diff. The mixed-convention case in point 4 above belongs to the same family. | `EditSet.cs:136` (raw `replace` used when the search matches), `:144` (Create `content` never checked); `implementer.v1.md:35-37`. | Refuse, with a retryable rule, a `replace`/`content` that contains `&lt;`/`&gt;`/`&amp;` when the original file (or, for a Create, any planned file) contains none of them: "write raw characters, not `&lt;`". The model then corrects itself within the 3 attempts. Add a test with an escaped replacement and an escaped Create content. |
| R2-03 | low | **R1-02 has no persistence-level test.** The new tests reverse the in-memory list (`TaskTestData.ShuffleReassignments`), which proves that the consumers order by `At`. Nothing proves that the repository loads in `At` order, which review 1 recommended. If an include loses its `OrderBy`, the in-memory tests stay green, and only the explicit consumer ordering still protects the system. | `git show 61c9d1a --stat`: no Infrastructure/Api test. `TaskTestData.cs:19-21`. | Add an Api.Tests (SQL-backed) test that saves 3 or more reassignments and summaries with ascending `At` but descending GUIDs, reloads them through `ITaskItemRepository.GetByIdAsync`, and asserts the `At` order. |

## Probe and test log

| # | Action | Result |
|---|---|---|
| T1 | `dotnet test src/TaskPilot.Domain.Tests -c Release --filter` on the 5 new tests by name, plus `EditSetTests`, `ChoreographyTests`, `TaskMemoryProviderTests`, `Golden`, `Snapshot` | 75 passed, 0 failed |
| T2 | `dotnet test src/TaskPilot.Api.Tests -c Release --filter FullyQualifiedName~AddTaskSummary` | 4 passed, 0 failed |
| T3 | Python port of `Escape`/`Unescape` (scratchpad), round-trip on 471,453 strings | 0 failures |
| P00 | POST /auth/login (admin, Ada, Grace) | 200 x3 |
| P01 | GET /admin/ai-provider | 200, Ollama kind (pointing at the llm-stub; unchanged) |
| P02 | Throwaway team + project `QVCVECAE`, link octocat/Hello-World, sync | 201s; sync Succeeded |
| P47 | 6 x (Ada ToDo, hand-over ALPHA -> MissingContext; Grace -> ToDo, hand-over BRAVO -> MissingContext) | 202 x12; every task back to Grace, summary 2 quotes BRAVO |
| P48 | Totals | wrong delegator 0/6, wrong instruction 0/6 |
| P55 | Playwright 1440x900 as Ada, `[stub:pipeline-slow]` task QVCVECAE-7: run panel at Planner, at Reviewer next, Succeeded; board card | screenshots `screens/r2-*.png` |
| P60 | POST /tasks/{t}/summaries: 4001 chars / no outcome / valid | 400 Validation.Failed `body` / 400 Validation.Failed `body,request` / 201 |
| P61 | POST /projects/QVCVECAE/archival (admin) | 200 |
| P62 | POST summaries `{"body":"note"}`, `{"outcome":null}`, empty body (error payloads) | 400 x3, payloads quoted in R2-01 |

**Side effect.** P62 created one task, **TP-70 "R2 summaries probe (review 2)"**, in the seeded project "TaskPilot Platform",
with one 400-only summary attempt (no summary written). The API has no task delete. It remains on the dev stack's Backlog and
should be removed by a reseed if wanted. The throwaway project `QVCVECAE` is archived. Its team "R2 Team ..." is kept, as in
review 1.

**NOT RUN**
- **R1-01 live edit on a file with `<`/`&`:** the stub and the fixture repository cannot produce one (R1-09).
- **Web lint/typecheck/build and the full Playwright suite:** this worktree has no `node_modules`, and the lead ran the suite
  after 61c9d1a (264/23/0).
- **Full Domain/Api suites:** only the filtered runs above.
- **Figma MCP compare:** review 1 already compared `15:293`/`2:257`. These fixes move towards those frames, and the screenshots
  are the evidence asked for.
