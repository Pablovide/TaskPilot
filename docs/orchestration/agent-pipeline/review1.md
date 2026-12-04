# Review 1 - tasks 3.7 + 3.8 (agent pipeline)

Reviewer: Claude Code, read-only on product code. Branch `feat/agent-pipeline` @ 24168ac (same code as the running stack, lead
checkout @ 2f3fef6, docs-only difference). Stack: compose project `taskpilot` with `docker-compose.e2e.yml` (llm-stub), no `ai`
profile. Probe scripts lived in the session scratchpad, outside the repository; credentials were read from the lead's `.env` and
never printed.

## 1. Summary

**9 findings: 2 high, 0 med, 7 low.** The contract holds in almost every probed path: C13 pre-check order and codes, P3 refusal
while a run is active, first assignment, C2 loop (9 stages, `ReviewCycles` 3), P5 rows 1, 2, 4, 5 and 6, C15 summary outcomes,
patch headers and name, resume after a Worker restart, the D3 cancellation race, a single active run under parallel hand-overs,
UI polling and the Reassign gating. The two high findings are a prompt-escaping defect that breaks or corrupts edits of any file
containing `<`, `>` or `&` (R1-01), and a D4-type ordering defect on `TaskItem.Reassignments` that sent a MissingContext hand-back
to the wrong human, reproduced live in 1 of 4 attempts (R1-02).

## 2. Findings

| Id | Sev | Area | Finding | Evidence | Fix |
|---|---|---|---|---|---|
| R1-01 | high | a, b (P6, P7) | **The implementer cannot copy file text exactly.** Every untrusted section is HTML-escaped (`&` -> `&amp;`, `<` -> `&lt;`, `>` -> `&gt;`), including `files` (the full content of the files to change). `implementer.v1` asks for `search` "copied exactly from the file's current content", and `EditSet` matches it against the raw content. Any file with `<`, `>` or `&` (C# generics, HTML/JSX, XML, `&&`, `->`) shows the model escaped text. A faithful copy then fails with "the search text was not found", 3 times, and ends in Escalated Blocked. Worse, a `replace`/`content` that copies escaped text (`a &lt; b`) passes validation when its `search` has no special character, and is written literally into the patch. The reviewer sees the diff escaped again (`&amp;lt;`) and can hardly spot it. The stub fixture (`README` = `Hello World!`) has none of these characters, so no test catches it. | `Runtime/PromptBuilder.cs:131-137,187,190` (escape untrusted); `Pipeline/PipelineRunHandler.cs:229` (files section `IsUntrusted: true`), `:290` (diff); `Pipeline/Prompts/implementer.v1.md:14` ("copied exactly"); `Pipeline/Edits/EditSet.cs:155-178` (ordinal match on raw content). | Keep the escaping (it is the injection defence) and make the contract explicit in all three templates: "inside sections `&lt;` `&gt;` `&amp;` stand for `<` `>` `&`; write the raw characters in `search`, `replace` and `content`". Defence in depth in `EditSet`: when the raw `search` is absent but its entity-decoded form occurs exactly once, retry with the decoded `search`/`replace`/`content`. Add unit tests with a C# generic and `&&`, and one stub scenario on a file containing `<`. |
| R1-02 | high | c (D4 kind), a (P5 row 4, P4, C17) | **`TaskItem.Reassignments` loads in random order.** `ReassignmentId` is `Guid.NewGuid()`, and `TaskItemRepository` includes `Reassignments` (and `Summaries`, `Comments`) without `OrderBy`, so SQL Server returns them in key order. Three consumers take "the last hand-over" by list position on a fresh load: (1) `HandBackTaskOnMissingContext` picks the delegator with `LastOrDefault(To agent && By human)`, so the task can go back to an earlier delegator; (2) `AddRunSummaryOnPipelineRunFinished` picks the hand-over that feeds `Instruction:`/branch of the summary; (3) `TaskMemoryProvider` picks the "latest hand-over (full, fixed)" block by index. Only `PipelinePromptInput.Instruction` sorts by `At`. The unit fakes keep insertion order, which hides the defect (the "fakes hide EF behaviour" item). `AgentHandoverActivityHandler` (`[^1]`) is safe, because it runs on the tracked instance in the same unit of work right after `Reassign`. | Live, probes P47/P48: Ada hands over (`ALPHA`), MissingContext, Grace hands over again (`BRAVO`), MissingContext. In 1 of 4 tasks the task went back to Ada, not Grace, and run 2's summary quoted `ALPHA`. Code: `Repositories/Tasks/TaskItemRepository.cs:68,70`; `Common/Ids/ReassignmentId.cs:5`; `Choreography/HandBackTaskOnMissingContext.cs:52`; `Choreography/AddRunSummaryOnPipelineRunFinished.cs:35-36`; `Memory/TaskMemoryProvider.cs:48`. | `.Include(t => t.Reassignments.OrderBy(r => r.At))` (likewise `Summaries` and `Comments`), as D4 did for `Stages`. Also make every consumer order by `At` explicitly (`OrderBy(r => r.At).LastOrDefault(...)`), so correctness does not depend on the include. Add an Infrastructure test that saves 3+ reassignments, reloads them through the repository and asserts `At` order. Add a choreography test with two hand-overs by different humans. Grep for other `[^1]`/`Last*` on aggregate collections loaded fresh. |
| R1-03 | low | e, f (C30, P11) | AddTaskSummary answers `400 Validation.Failed` (DataAnnotations on the request) for a body over 4000 characters and for a missing outcome. `agents.yaml` and the `conventions.md` error table document `Tasks.SummaryBodyTooLong` and `Tasks.SummaryOutcomeRequired`. The Api tests assert the status only, so the mismatch passes. | P16, P17: `400 Validation.Failed`. `Api/Contracts/Agents/AddTaskSummaryRequest.cs:8-11`; `docs/api/conventions.md:123-124`; `Api.Tests/Http/AgentApiHttpTests.cs:161-172`. | Either drop `[StringLength]`/`required` and let the domain errors through (the codes exist and have unit tests), or document `Validation.Failed` with `errors.body` / `errors.outcome` in agents.yaml and conventions.md. In both cases assert the `code` in the two Api tests. |
| R1-04 | low | c (D4 kind), d | Activity entries with the same `OccurredAt` come back in random order (`OrderByDescending(OccurredAt)` only; ids are random GUIDs). The hand-over timeline shows `AgentRunQueued` and `AgentHandover` in either order. | P27: `...AgentRunQueued,AgentHandover...`; P31: `...AgentHandover,AgentRunQueued...`. `Repositories/Tasks/ActivityEntryRepository.cs:23`. | Add a deterministic tie-break, such as a sequence/identity column or `ThenByDescending(e => e.Type)` with a documented order. Paging also needs a stable order. |
| R1-05 | low | d (P10 memory: "who -> whom") | Hand-over history shows "Teammate" for a known human (here the Administrator, who is also the reporter). The names map only covers project members, and the page's `actorLabel` never uses names. | `screens/run-panel-running.png` ("Teammate -> AI Agent" while the assignee card reads Administrator); `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx:28-29`; `components/task/TaskMemorySection.tsx:13-17`. | Return `fromDisplayName`/`toDisplayName`/`byDisplayName` in `ReassignmentReadModel`, as activity does with `actorDisplayName`. Alternatively, fall back to the reporter/assignee names already on the task. |
| R1-06 | low | d (Figma 15:293) | Board agent card: the assignee name is cut to "AI A..." because the stage chip shares its row. Figma puts the chip ("Reviewer · 2/3", "Queued") on its own row or keeps "AI Agent" whole. | `screens/board-agent-card.png` vs Figma `15:293` (TP-11 card). | Wrap the chip below the assignee as in Figma, or give the name `shrink-0` and let the chip wrap. |
| R1-07 | low | d (P10, C26) | The run panel header reads "Review 1/3" while the Planner is still running, which suggests a review is under way. Figma `2:257` shows the counter on the Reviewer chip only ("running · 2/3"). | `screens/run-panel-running.png` (Planner running, header "Review 1/3"); `components/task/AgentRunPanel.tsx:168`. | Show the counter on the Reviewer chip, or in the header only once the reviewer has run or is `nextStage`. |
| R1-08 | low | c (budget, P7/C22) | The implementer's `files` section and the reviewer's `diff` section are `Unbounded` (never shrunk). The planner may list 20 files to change at up to 64 KiB each, about 16k tokens per file, against a default run budget of 20k-50k tokens. A plan with a few medium files therefore always ends in a TokenBudget escalation at the implementer, after the planner has spent its share. The behaviour is defined (no overrun, so the budget holds), but the planner is never told the limit. | `Pipeline/PipelineRunHandler.cs:229,290`; `PipelineOutputValidator.cs:18` (20 files); C11 64 KiB default. | Put the files budget in the planner prompt ("keep the files to change within N tokens"). Alternatively, have `ReadFilesAsync` mark files beyond the stage's prompt budget as `TooLarge`, so the implementer gets a retryable rule instead of a budget escalation. |
| R1-09 | low | f | Static-only coverage for the repository-file injection probe: the stub's outputs are fixed and the fixture repository is read-only for us, so a hostile repository file could not be planted live. The live probe covered task description, instruction and memory (P20-P28). Repository-file injection rests on unit tests only. | NOT RUN live (reason above). Unit tests present and green: `PathTraversalAbsoluteGitRejected`, `PathExcludedRejected`, `PathTooLargeOrBinaryRejected`, `TotalSizeOverCapRejected`, `InjectionInDescriptionDoesNotBypassValidation`, `PipelineUntrustedContentDelimitedNeverInstructions`, `UntrustedContentEscaped`, `ExcludedFilesNeverAppearAnywhere`. | Optional: a stub scenario `[stub:pipeline-hostile]` whose implementer proposes `../x`, `.git/config` and an excluded path, asserting Escalated Blocked with 3 attempts and no proposal. |

### Checked and found as specified (no finding)

- **a.**
  - **Pre-checks.** C13 order and codes: 404 -> 428 -> 400 -> `Projects.Archived` -> `Projects.RepositoryNotSynced` -> `Tasks.AgentHandoverNotAllowed` -> `Tasks.Blocked` -> `Agents.RunAlreadyActive`. Blocked + Backlog answers the status code first; archived + blank instruction answers 400 first (P02-P12, P34).
  - **Not probed live:** `Agents.ProviderNotConfigured` (the shared stack has no DELETE for the provider); unit-tested only.
  - **Hand-over paths.** Agent -> human while Running answers 409 `Tasks.AgentRunActive`, with 400 first when the note is missing; it answers 200 after a cancel and after success (P38, P39, P42, P29). First assignment answers 202 with note "First assignment" and the timeline `Assigned`, `AgentHandover` (P30, P31).
  - **Loop.** 9 stages, `ReviewCycles` 3, Escalated ReviewLoopLimit; task blocked and still with the agent; summary Partial; no proposal 404 `Agents.ProposalNotFound` (P44, P46).
  - **Escalations.** bad-edit ends Escalated Blocked with 600 tokens (planner + 3 implementer attempts: retries counted). missing goes to Backlog and the delegator with note `<headline> Question: <question>`. bounce1 ends with `ReviewCycles` 1, Succeeded, task in Review (P44, P45).
  - **Summaries.** C15 outcomes: Completed / Partial / Failed for a Cancelled run with 0 stages / Partial for a Cancelled run with stages (P26, P37, P41). The body is plain text, fixed labels, 639 characters.
  - **Patch.** `text/x-diff; charset=utf-8`, `attachment; filename="<KEY>-<n>-run-<8hex>.diff"`, nosniff, no BOM, body equal to the proposal diff (P24). `git apply --check` passes on a scratch clone at base 7fd1a60b (P53).
- **b.**
  - **Logs and secrets.** No Git write API and no `Process.Start` in `src/` outside tests (`EditSetTests` `git apply --check`, test fixtures).
  - Worker/Api logs over the probe window (557k lines): 0 hits for the injection text, the model question, `BRAVO`/`ALPHA`, `Bearer `, `ghp_`, and the values of the admin, demo, JWT, SA and RabbitMQ secrets.
  - Information lines carry event, run id, attempt, stage, cycle, model, tokens, latency and outcome only (P54).
  - The injection text stays inside the summary as data. It reaches later prompts only through the escaped memory section (PromptBuilder).
- **c.**
  - **Resume.** A Worker restart during `pipeline-slow` resumed at attempt 2 from `NextStage` Implementer; the planner did not run again (P50-P52).
  - **Cancellation.** Cancel right after the 202 (racing Start) answers 202 and ends Cancelled (P36). Cancel during a stage call ends Cancelled with the recorded stage kept (P40). A human block cancels the run (P43).
  - **Concurrency.** 4 parallel hand-overs with one If-Match give 1x 202 and 3x 412, and a single Pipeline run (P32, P33).
  - **Run states and summaries.** No run was left Running at the end of the probes. The summary rides the terminal `SaveChanges` (handler on `AgentRunStatusChanged`, dispatched inside the same unit of work; verified for Cancelled-at-queue and Escalated-in-side-scope).
- **d.**
  - **Figma.** Read through the Figma MCP (`2:445`, `2:257`, `15:293`); the deviations are R1-05 to R1-07 plus the WS4/M4-recorded ones (dialog field order, no "Patch ready" chip).
  - **Keyboard walk** (Playwright, scratchpad):
    - Run-panel stage `<summary>` elements, Download patch, Copy command, per-file diff toggles and the focusable diff regions, Add note and Reassign are all reachable, with visible focus.
    - The dialog is a native modal `<dialog>`, so the focus trap and Escape come from the platform (Escape closes).
  - **Polling.** About 2 s while Running (4 GETs in 7 s); 0 GETs within 6 s after unmount and after reaching terminal.
  - **Reassign gating.** Reassign is disabled while Running; its "Go to Cancel run" link focuses `#agent-run-cancel`.
  - **Colour grep.** No raw colours or arbitrary values in `web/src` TS/TSX (hex only in the `globals.css` tokens).
- **e.**
  - **State machines.** task-status.md rows 1-7 and G2/G4/G7 resolved match the code. Row 4 describes the intended behaviour, which R1-02 breaks.
  - **Activity.** activity.md types 16-18 match. The `AgentHandover` source is `AgentRunQueued`, a DECISION recorded in the handler.
  - **Coverage.** coverage.md: 64 of 67; still 501 are Approve (P13) and the checkpoint operations (P14).
  - **Config.** compose, `.env.example` and running-locally.md match `Agents:Pipeline` (Api and Worker binding) and `Agents:Memory:Share` (Worker).
  - **Other docs.** ai-layer.md, agents/pipeline.md (failure table) and agent-run.md (Minimal) are consistent with the code.
- **f.**
  - **Named tests.** All 133 named .NET tests of the WS0-WS3 briefs exist (names compared without underscores, per M1).
  - **Unit tests.** Domain.Tests filtered on Golden/Schema/Snapshot/Memory/Pipeline/Choreography/Handover: 323 passed, 0 failed, so the golden and snapshot files are current.
  - **E2E markers.** No `test.fail`, `.only` or `fixme`; every `test.skip` carries an environmental reason (network, docker, AI profile, member password).
  - **E2E style.** The pipeline specs assert API/visible behaviour: no class, test-id or `nth` selectors, and no fixed waits in agent-handover-ui.

## 3. Probe log

Base URL `http://localhost:8080/api/v1`, users Ada / Grace / outsider (seeded) and the admin. The stub provider was set for the
run and restored afterwards (it was already the stub). Every throwaway project was archived at the end.

| # | Request | Status | Note |
|---|---|---|---|
| P00 | POST /auth/login x4 | 200 | |
| P01 | PUT /admin/ai-provider (stub) | 200 | previous provider was the stub |
| P02 | PUT /tasks/{t}/assignee -> Agent, project without repository | 409 | Projects.RepositoryNotSynced |
| P03 | same, empty instruction | 400 | Tasks.InstructionRequired |
| P04 | same, no If-Match | 428 | Concurrency.PreconditionRequired |
| P05 | same, as outsider | 404 | Tasks.NotFound |
| P06 | same, branch `bad branch..name` | 400 | Common.BranchNameInvalid |
| P07 | hand-over, Backlog task (synced) | 409 | Tasks.AgentHandoverNotAllowed |
| P08 | hand-over, Review task | 409 | Tasks.AgentHandoverNotAllowed |
| P09 | hand-over, blocked ToDo task | 409 | Tasks.Blocked |
| P10 | hand-over, blocked Backlog task | 409 | Tasks.AgentHandoverNotAllowed (status before blocked) |
| P11 | hand-over, archived project + Backlog | 409 | Projects.Archived |
| P12 | hand-over, archived project + blank instruction | 400 | Tasks.InstructionRequired (400 before 409) |
| P13 | POST /agent-runs/{id}/proposal/approval | 501 | Common.NotImplemented |
| P14 | GET /tasks/{t}/checkpoints | 501 | Common.NotImplemented |
| P15 | POST /tasks/{t}/checkpoints `{note}` | 400 | Validation.Failed (body shape checked before the 501) |
| P16 | POST /tasks/{t}/summaries body 4001 chars | 400 | Validation.Failed (R1-03) |
| P17 | POST /tasks/{t}/summaries without outcome | 400 | Validation.Failed (R1-03) |
| P18 | POST /tasks/{t}/summaries valid | 201 | author Human, Location set |
| P19 | POST /tasks/{t}/summaries as outsider | 404 | Tasks.NotFound |
| P20 | hand-over `[stub:pipeline-pass]`, injection in description + instruction | 202 | Location /agent-runs/{id}, Queued, profile Minimal |
| P21 | GET /agent-runs/{id} until terminal | 200 | Succeeded; Planner/Implementer/Reviewer Pass; cycles 0; nextStage null; 450/20000 tokens |
| P22 | GET /tasks/{t} | 200 | Review, assignee Agent |
| P23 | GET /agent-runs/{id}/proposal | 200 | README Modify +1-1, docs/taskpilot-e2e.md Create +1-0, branch r1/probe, 2 steps |
| P24 | GET /agent-runs/{id}/proposal/patch | 200 | `text/x-diff; charset=utf-8`; `attachment; filename="QUWGAYTA-1-run-5604e502.diff"`; nosniff; no BOM; equals diff |
| P25 | GET proposal, patch, summaries, run as outsider | 404 x4 | Tasks.NotFound |
| P26 | GET /tasks/{t}/summaries | 200 | 1 summary, Completed, Agent, 639 chars |
| P27 | GET /tasks/{t}/activity | 200 | TaskCreated, Assigned, StatusChanged, AgentRunQueued, AgentHandover, StatusChanged(Doing), AgentRunStarted, AgentStageCompleted x3, SummaryAdded, AgentRunFinished, StatusChanged(Review) |
| P28 | stub GET /__stub/last-memory-hash | 200 | hash present (memory reached the stub) |
| P29 | PUT assignee agent -> Ada after success | 200 | |
| P30 | first assignment to the agent, empty note | 202 | Queued |
| P31 | run + task + activity | 200 | Succeeded, Review; note "First assignment"; Assigned, AgentHandover, AgentRunQueued ... |
| P32 | 4 parallel PUT assignee -> Agent, same If-Match | 202/412/412/412 | |
| P33 | GET /tasks/{t}/agent-runs | 200 | 1 Pipeline run |
| P34 | hand-over again while active (fresh If-Match) | 409 | Agents.RunAlreadyActive |
| P35 | POST /agent-runs/{id}/cancellation | 202 | Cancelled |
| P36 | cancellation right after the 202 (races Start) | 202 | Cancelled, 0 stages |
| P37 | GET summaries | 200 | Failed (Cancelled, 0 stages) |
| P38 | PUT assignee agent -> Ada while Running | 409 | Tasks.AgentRunActive |
| P39 | same, no context note | 400 | Tasks.ContextNoteRequired |
| P40 | cancellation during a stage call | 202 | Cancelled, stages Planner:Pass |
| P41 | GET summaries | 200 | Partial |
| P42 | PUT assignee agent -> Ada after cancel | 200 | Human, task Doing |
| P43 | POST /tasks/{t}/block by Ada while Running | 200 | run Cancelled (row 6) |
| P44 | hand-over loop / bad-edit / missing / bounce1 | 202 x4 | loop: Escalated ReviewLoopLimit, 9 stages, cycles 3, task Doing+blocked, agent, summary Partial; bad-edit: Escalated Blocked "The model output was invalid after 3 attempts.", 1 stage, 600 tokens, blocked, agent, Partial; missing: Escalated MissingContext, task Backlog, Ada, not blocked, Partial; bounce1: Succeeded, 5 stages, cycles 1, Review, Completed |
| P45 | GET task (missing) | 200 | last note "Pipeline run escalated (MissingContext) after 1 stage. Question: Which file holds the greeting text?" |
| P46 | GET proposal of the escalated loop run | 404 | Agents.ProposalNotFound |
| P47 | 4 x (Ada hands over ALPHA -> missing; Grace moves to ToDo; Grace hands over BRAVO -> missing) | 202 x8 | task 2: back to Ada instead of Grace, summary quotes ALPHA (R1-02); tasks 0, 1, 3 correct |
| P48 | totals | - | wrong delegator 1/4, wrong instruction 1/4 |
| P50 | hand-over `[stub:pipeline-slow]`, wait Running + 1 stage | 200 | attempt 1, Planner:Pass, next Implementer |
| P51 | `docker compose restart worker` (the one allowed restart) | ok | |
| P52 | GET run until terminal | 200 | Succeeded, attempt 2, Planner/Implementer/Reviewer (planner not re-run) |
| P53 | `git apply --check` of the P24 patch on a scratch clone of octocat/Hello-World @ 7fd1a60b | ok | |
| P54 | `docker compose logs --since 60m worker api` scan | - | 0 hits for injection text, model question, ALPHA/BRAVO, Bearer, ghp_, secret values |
| P55 | keyboard walk (Playwright 1440x900, Ada) on a Succeeded task and a Running task | - | all run-panel/proposal/memory controls reachable; Escape closes the dialog; 4 polls/7 s while Running; 0 after unmount; 0 after Cancelled; Reassign disabled; the link focuses `agent-run-cancel` |
| P56 | Figma MCP get_screenshot 2:445, 2:257, 15:293 | ok | compared with `screens/*.png` (R1-05 to R1-07) |
| P57 | `dotnet test src/TaskPilot.Domain.Tests -c Release` (filtered: Golden/Schema/Snapshot/Memory/Pipeline/Choreography/Handover) | pass | 323 passed, 0 failed |

NOT RUN:
- Live smoke `--profile ai`: out of scope for this stack.
- `Agents.ProviderNotConfigured` live: no provider DELETE on a shared stack.
- Repository-file injection live: see R1-09.
- The full Domain/Api/Playwright suites: the lead ran them in phase 5; this review ran the filtered unit tests above.
- Figma `8:292` (components): not compared; the colour grep covers token use.
