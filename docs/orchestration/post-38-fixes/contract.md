# Post-3.8 fixes contract (F1-F10 fixed + lead amendments C1-C24)

Section 2 of the prompt is reproduced verbatim first; it is fixed and is not revisited. The lead amendments (C items) settle
what section 2 leaves open after reading the code at `main` @ cd4b7a1. Where a C item narrows an F item, the C item wins.

## Section 2 (verbatim)

F1  Collapsible task sections. Every section of the task detail main column and side panel is
    collapsible: Description, Attachments, Refinement, Agent run, Proposal, Task memory (notes),
    Comments, Activity, Links. One shared `CollapsibleSection` component (code-only, tokens only):
    a header button with `aria-expanded` / `aria-controls`, chevron, the title and a count or
    status hint (e.g. "Comments (12)", "Activity (34)", "Agent run · Reviewing 2/3"), keyboard
    operable, content not rendered when collapsed (no hidden polling: the agent-run polling keeps
    running from the hook, not from the rendered panel). State remembered per user and section in
    localStorage (try/catch; falls back to defaults). Defaults: Description, Attachments,
    Refinement (Backlog tasks), Agent run (while a run is active), Proposal (task in Review)
    expanded; Task memory, Comments, Activity, Links collapsed when they have more than 3 entries,
    expanded otherwise. Deep links that target a comment (activity -> comment) expand Comments.
F2  Attachments in the main column, removable.
    - Move the Attachments section from the side panel to the main column directly under
      Description (Links stay in the side panel).
    - New domain command `TaskItem.RemoveAttachment(attachmentId, Actor by, now)`: any member with
      project access may remove any attachment (DECISION: same trust level as uploading; no
      uploader-only rule), allowed in every status including Done (metadata). Raises
      `AttachmentRemoved` -> new activity type `AttachmentRemoved` (appended) with file name.
    - New operation `RemoveAttachment` (DELETE tasks/{taskId}/attachments/{attachmentId}, 204,
      ProjectAccess, `If-Match` required like RemoveLink, ADR 0039); 404 Tasks.AttachmentNotFound.
      The stored file is deleted AFTER the commit succeeds (a failed delete leaves an orphan file,
      logged as a warning and listed by a new idempotent cleanup on Api start that removes files
      whose row no longer exists, DECISION); never before the commit.
    - UI: a remove button per attachment with a confirmation dialog, live-region message, list
      and activity refetched.
F3  Move to ToDo and Backlog from any status (supersedes the relevant parts of ADR 0016 and the
    3.1 transition table; write the superseding ADR).
    - Backlog target from ToDo, Doing, Review and Done: `ReturnToBacklog` (already) extended to
      Done (reopen: clears `ResolvedAt`).
    - ToDo target: from Backlog as today (`PromoteManually`, score required only if the task has no
      score yet; if it already has one the score is optional and kept unless a new one is sent);
      from Doing, Review and Done: new `TaskItem.ReturnToToDo(Actor by, now)` (Done clears
      `ResolvedAt`; score kept).
    - Done stays reachable only from Review (unchanged). Forward rules unchanged (ToDo -> Doing
      needs an assignee; blocked tasks cannot move forward, ADR 0017: moving to ToDo or Backlog is
      backwards, so it is allowed while blocked).
    - Active agent run (Queued or Running, any kind) on the task: the move is refused with 409
      `Tasks.AgentRunActive` (consistent with Pablo's 3.7 decision for reassignment); the UI
      explains "Cancel the agent run first".
    - Update TaskTransitions.ForDrag, the domain tests, docs/architecture/state-machines/
      task-status.md (diagram + table), the client mirror web/src/lib/board/transitions.ts and its
      logic tests, the board drop-zone rules and the MoveMenu; Done cards become draggable to
      ToDo/Backlog.
F4  Manual retries of the agents ("Retry" buttons).
    - Analyst: on a Backlog task with no active run, "Run analyst again" queues a new Analyst run
      even when the last round was Ready or NeedsAnotherRound or the automatic round limit was
      reached. Rules: `Agents__Analyst__MaxRounds` (default 3) now limits only the AUTOMATIC
      re-evaluation chain; manual runs are limited by `Agents__Analyst__MaxManualRounds` (default
      10 rounds per task in total, 409 Refinement.MaxRoundsReached beyond it). An open round with
      unanswered questions is closed as `NeedsAnotherRound` (superseded) by the manual retry
      (domain command `RefinementRound.Supersede(now)` or equivalent, DECISION) so the new round
      starts clean; previous questions and answers stay in the prompt as history. Pre-checks
      otherwise as QueueAnalystRun. Reuse the QueueAnalystRun operation with an optional body
      `{ "mode": "retry" }` or add `RetryAnalystRun`; architect's call, contract updated.
    - Pipeline: new operation `RetryAgentRun` (POST agent-runs/{runId}/retry, 202 + the new run,
      ProjectAccess) for a terminal Pipeline run (Failed, Escalated, Cancelled) that is the latest
      run of a task still assigned to the Agent. Optional body `{ "additionalInstruction": string?
      (<= 4000) }` appended to the memory as a human note (TaskSummary author = the human, outcome
      Partial, "Retry instruction: ...") so the prompt sees it. Pre-checks: provider configured,
      repository synced, task status ToDo, Doing or Review (Review -> the run's start moves it
      back to Doing through a new choreography rule `ReturnToDoingOnRetry`; ToDo -> StartDoing as
      today), no active run. If the task is blocked and the block was set by the Agent (escalation
      row 5), the retry clears it in the same unit of work (`ClearBlock(by human)`); a block set by
      a human must be cleared by a human first (409 Tasks.Blocked). The new run is a fresh run
      (Planner first) with the previous runs' summaries in memory; it does not resume the old one
      (resume after a crash stays the 3.6/3.8 sweeper behaviour). Activity: `AgentRunRetried`
      (appended).
    - UI: "Retry" in the agent run panel for a terminal pipeline run with an optional
      "Additional instruction" textarea; "Run analyst again" in the refinement section; both
      disabled with the reason when a pre-check would fail.
F5  Assignee control: remove the disabled "AI Agent — available in a later iteration" option from
    the assign / reassign picker (AssigneeControl and any other picker). Hand-over to the agent is
    done only through the agent hand-over dialog (05); the picker offers humans only. Remove the
    dead code and copy; update screens and tests that asserted the disabled option.
F6  Defect: "a second refinement round is done by an agent when the task is moved to Doing".
    - Reproduce first, on the stack with the e2e override (stub) and with `--profile ai`: a task
      refined by the analyst (questions -> answers -> ready -> promoted), then moved to Doing by a
      human, then handed over to the agent; also the variant where the last answer re-queues the
      analyst and the human moves the task before the run starts. Inspect rounds, runs, comments
      and activity in SQL. Candidate causes to check: the automatic re-evaluation queued after the
      last answer even though the round was already evaluated/promoted; an analyst run that starts
      after the task left Backlog and still applies effects; the pipeline planner's questions or
      the hand-over posting agent comments the UI renders as a refinement round; the refinement
      section rendering pipeline output; memory injection producing questions.
    - Fix the root cause and add guards so the invariant holds: refinement rounds are created only
      by an Analyst run whose task is in Backlog both when the run starts AND when its effects are
      committed (otherwise the run ends `Cancelled` with reason "Task left Backlog" and nothing is
      posted); once a task leaves Backlog no automatic analyst run is queued; an answer to a
      question of a round that is no longer open does not queue anything; the pipeline never
      creates rounds and its agent comments (if any) are not rendered in the Refinement section.
      Regression tests at unit and E2E level for each path that reproduced. If nothing reproduces,
      record NOT REPRODUCED with the scenarios tried and still add the guards and tests.
F7  Context note removed from assignment (supersedes the relevant parts of ADR 0040 and the 3.1/3.7
    reassignment rules; write the ADR).
    - Domain: `Reassign` no longer requires a context note (`ContextNoteRequired` removed from the
      rule and the error catalogue, or kept unused only if a migration would be needed: DECISION);
      the parameter becomes optional and is stored when given (API keeps accepting it for
      compatibility, contract marks it optional and deprecated). Working branch rules unchanged;
      the human -> agent instruction stays mandatory (it is what the agent is asked to do).
    - First assignment to the agent: the "First assignment" placeholder note is no longer written.
    - Memory (P4 of 3.7): the hand-over block shows the instruction and branch; the note only when
      present. Escalation hand-back (MissingContext) keeps writing the agent's question as the note
      (it is agent output, not a human field).
    - UI: remove the context note textbox from the human reassign dialog and from dialog 05; the
      agent step keeps instruction + working branch.
    - Update tests, contract, task-status.md, the reassign sequence docs and the TFG-facing summary
      (deviation from report requirement 8a "reassignment requires context": the task itself is
      the context).
F8  Defect: an implementer stage that ends "stopped" after retrying.
    - Reproduce with `--profile ai` and `${OLLAMA_MODEL}` (and the stub's bad-edit scenario) on a
      task that changes code in a small fixture repository (not only README): several sample
      tasks of increasing size. Capture per attempt: run status, stage outcome, escalation kind and
      reason, validation errors appended to the retry, tokens, latency, Ollama timeouts, Worker
      logs at Debug (Development only). Determine what "stopped" is in the UI (Escalated Blocked
      with the task flagged? Failed? a run stuck Running?) and record it.
    - Fix in order of evidence, each with tests:
      (a) a run must never stay Running or look stopped without a terminal state and a clear
          reason shown in the agent panel (escalation kind + sanitized reason + which edit/rule
          failed + "Retry" from F4);
      (b) make the implementer contract achievable for small local models: the implementer
          receives each FilesToChange file with line numbers; edit matching tolerates line-ending
          and trailing-whitespace differences and leading-indentation differences when the match
          is still unique (normalized comparison, exact replacement of the matched original span);
          a `Replace whole file` edit kind for files under `Agents__Pipeline__WholeFileMaxBytes`
          (default 8 KB); the validation error appended to the retry names the edit index, path,
          rule and shows the closest matching lines (top 3 by similarity) so the model can correct
          itself;
      (c) budgets: implementer `MaxOutputTokens` and the per-stage weights reviewed against the
          observed outputs; Ollama request timeout sized for CPU inference of the implementer
          (configurable, documented), a timeout is reported as such, not as invalid output;
      (d) if after (a)-(c) the local model still cannot produce a valid edit set for the medium
          sample, record it as G6 evaluation data (model limitation), not as a defect.
    - Golden prompt examples and docs/architecture/agents/pipeline.md updated (edit kinds,
      tolerance rules, error feedback format).
F9  Contract, errors, docs: every change in docs/api (RemoveAttachment, RetryAgentRun, analyst
    retry, optional context note, new 409/404 codes, new activity types), re-bundled, lint 0/0,
    the Api.Tests JSON fixture regenerated, authorization parity green, runtime-vs-contract parity
    with no differences (record the new operation count), conventions error table, a unit test per
    new error, coverage.md updated. Migrations for any domain field (round superseded marker,
    attachment removal needs none: row delete). ADRs written or superseded per section 0, with the
    README index updated. Docs updated: task-status.md, refinement-round.md, agent-run.md,
    agents/analyst.md, agents/pipeline.md, activity.md, rule-coverage.md, running-locally.md (new
    configuration keys).
F10 Tests (no new packages): Domain.Tests for F2, F3, F4, F6, F7 rules; Domain.Impl unit tests for
    every new service path and pre-check order; Infrastructure tests for the attachment cleanup;
    the EditSet tolerant matcher (CRLF, trailing spaces, indentation, ambiguity after
    normalization, whole-file kind, closest-lines feedback); llm-stub scenarios for retries
    (`[stub:pipeline-retry-pass]`: blocked first run, passes on retry) and for F6; logic.spec.ts for
    the new client transitions; API E2E for F2, F3 (every new pair, active-run refusal, Done
    reopen), F4 (both retries, limits, agent-set vs human-set block), F5, F6, F7, F8 (stub); UI E2E:
    collapsible sections (keyboard, persisted state), attachment remove, drag Done -> ToDo and
    Doing -> Backlog, retry buttons, no AI Agent option in the picker, no context note textbox;
    screenshots 1440x900 of the reworked task detail (collapsed and expanded), the retry states and
    the board with a Done card dragged back, to docs/orchestration/post-38-fixes/screens/. The whole
    existing suite stays green (update assertions only where these changes legitimately alter
    behaviour, listing each one in the report). Live smoke (opt-in, `--profile ai`): F8 sample
    tasks recorded as G6 data.

## Lead amendments (C1-C24)

**C1 Base.** `feat/agent-pipeline` is merged into `main` (cd4b7a1, PR #17). `feat/post-38-fixes` starts at `main` @ cd4b7a1.
Last ADR is 0134; ranges 0135-0144 hold as in section 3.

**C2 Transition table (F3).** `TaskTransitions.ForDrag(from, to)` after this batch (every other pair `InvalidTransition`):

| from \ to | Backlog | ToDo | Doing | Review | Done |
|---|---|---|---|---|---|
| Backlog | - | PromoteManually | x | x | x |
| ToDo | ReturnToBacklog | - | StartDoing | x | x |
| Doing | ReturnToBacklog | ReturnToToDo (new) | - | SendToReview | x |
| Review | ReturnToBacklog | ReturnToToDo (new) | ReturnToDoing | - | Complete |
| Done | ReturnToBacklog (reopen) | ReturnToToDo (reopen) | x | x | - |

`BoardDragCommand.ReturnToToDo = 6` (appended). `ReturnToToDo` and `ReturnToBacklog` are allowed while blocked, keep the block,
the assignee, the score and the working branch; from Done they clear `ResolvedAt`. The agent may call neither from Done (the
domain does not distinguish; the API only lets humans move). `Assign`, `Reassign`, `FlagBlocked` on a Done task still fail with
`TaskClosed` (Done stays closed for those until reopened).

**C3 PromoteManually score (F3).** Signature `PromoteManually(Score? score, Actor by, DateTimeOffset now)`. `score` null and
`task.Score` null -> `Tasks.ScoreRequired` (existing, Validation, 400; today raised by TaskCommands, now by the domain). `score` null and task already scored -> score kept. The Move
request's `score` becomes optional in the contract (required only Backlog -> ToDo without an existing score, explained in the
description).

**C4 Active-run refusal on Move (F3).** `TaskCommands.Move` (and only the human Move/drag path) checks
`IAgentRunRepository.GetActiveByTaskAsync` after access, If-Match and request validation, before the domain call; any active run
-> 409 `Tasks.AgentRunActive` (existing code, existing message). Order of 409s for Move: `Projects.Archived` ->
`Tasks.AgentRunActive` -> domain codes. Choreography moves (the pipeline's own StartDoing / SendToReview / EscalateForMissingContext)
do not go through Move and are unaffected. Same-column reorder (position only) is not refused.

**C5 Attachments (F2).** `TaskItem.RemoveAttachment(AttachmentId id, Actor by, DateTimeOffset now)` -> `Result<Attachment>` (the
removed entity, so the caller knows the storage key) or `Tasks.AttachmentNotFound` (404, existing). Raises
`AttachmentRemoved(TaskItemId, AttachmentId, FileName, Actor By, At)`. Activity type `AttachmentRemoved = 19`, data
`{ attachmentId, fileName }`. Allowed on Done and while blocked. API: DELETE `/api/v1/tasks/{taskId}/attachments/{attachmentId}`,
`If-Match` required (428 without, 412 stale), 204, ProjectAccess; 409 `Projects.Archived` for an archived project (as the other
task writes). The storage delete runs after `SaveCheckedAsync` succeeds; its failure is logged (Warning, event
`AttachmentFileDeleteFailed`, ids only) and does not change the 204. Startup cleanup: an `IHostedService` in the Api that lists
stored keys (new storage port method `ListKeysAsync`) and deletes keys with no `Attachments` row, idempotent, Information log with
the count; it never deletes a key whose row exists and skips keys younger than 10 minutes (an upload in flight writes the file
before its row: DECISION C5a).

**C6 Optional context note (F7).** `Reassign(to, by, string? contextNote, string? instruction, BranchName? branch, now)` keeps its
shape; a null/blank note is stored as null. `Reassignment.ContextNote` becomes nullable (column nullable: migration by the lead).
`TaskErrors.ContextNoteRequired` is removed from the domain, the catalogue and conventions.md (no persisted data refers to an
error code). API: `contextNote` optional and `deprecated: true` in AssignTask / ReassignTask schemas; 400 rules for it removed.
`AgentHandoverService` no longer requires it and no longer writes the "First assignment" placeholder. Memory provider: the
hand-over block prints `Note:` only when present. The escalation hand-back (MissingContext) still writes the agent's question as
the note.

**C7 Block author (F4).** `BlockReason` gains `bool SetByAgent` (from `by.IsAgent` in `FlagBlocked`); column `BlockedByAgent bit not
null default 0` (migration by the lead; existing blocks read as human-set: DECISION, safe direction). Exposed read-only in the task
DTO as `blocked.setByAgent` (so the UI can explain the retry).

**C8 Run trigger (F4).** `AgentRun` gains `AgentRunTrigger Trigger` (`Normal = 0`, `Retry = 1`) and `AgentRunId? RetryOf`. New
factory overload / optional parameters on `AgentRun.Queue(..., AgentRunTrigger trigger = Normal, AgentRunId? retryOf = null)`;
a Pipeline run with `Trigger = Retry` requires `RetryOf`. `AgentRunQueued` carries both. Activity: a run queued with
`Trigger = Retry` produces `AgentRunRetried = 20` (data `{ runId, kind, previousRunId? }`, actor the human) instead of
`AgentRunQueued`/`AgentHandover`. Columns `Trigger int not null default 0`, `RetryOf uniqueidentifier null` (lead migration).
API: AgentRun DTO gets `trigger` and `retryOf`.

**C9 Analyst retry (F4).** Architect's call: reuse `QueueAnalystRun` with an optional body `{ "mode": "normal" | "retry" }`
(absent body = normal). No new operation. Rules:
- Every queue (normal, re-evaluation, retry): total rounds of the task `>= Agents:Analyst:MaxManualRounds` (default 10) ->
  409 `Refinement.MaxRoundsReached`.
- Normal and automatic re-evaluation: rounds in the current chain `>= Agents:Analyst:MaxRounds` (default 3) -> 409
  `Refinement.MaxRoundsReached`. The chain = the rounds created since (and including) the latest round whose run had
  `Trigger = Retry`; with no retry round, every round. Unanswered open questions -> 409 `Refinement.QuestionsUnanswered` as today.
- Retry: allowed whatever the last round's outcome and whatever the chain count; an Open round (answered or not) is closed by
  `RefinementRound.Supersede(now)` in the same unit of work as the queue. `Supersede`: only from `Open` (else
  `Refinement.NotOpen`), sets `Outcome = NeedsAnotherRound` and `SupersededAt = now` (nullable column, lead migration); no event
  beyond the round's own state (the activity row is the AgentRunRetried of the new run).
- `RefinementRound` gains `bool StartedByRetry` (set at `Create` from the run's trigger; column, lead migration) so the chain is
  computable from rounds alone. `RefinementRound.Create` checks its caps from caller-provided `chainRounds`, `maxRounds`,
  `totalRounds`, `maxManualRounds` and `startedByRetry` (WS0 picks the exact signature, DECISION).
- `AnalystOptions.MaxManualRounds` (default 10, validated `>= MaxRounds`), bound from `Agents:Analyst:MaxManualRounds`.
- Pre-check order for retry: 404 -> 409 `Projects.Archived` -> `Agents.ProviderNotConfigured` -> `Tasks.InvalidTransition`
  (not Backlog or blocked) -> `Agents.RunAlreadyActive` -> `Refinement.MaxRoundsReached` (total). Retry needs at least one
  existing round (else it is a normal queue: DECISION, the button only shows after a round).

**C10 Pipeline retry (F4).** New operation `RetryAgentRun` POST `/api/v1/agent-runs/{runId}/retry`, body optional
`{ "additionalInstruction": string | null }` (<= 4000 after trim, blank = none), 202 + `AgentRun` (the new one), ProjectAccess,
no If-Match (the run id and the active-run check are the concurrency guard, like CancelAgentRun). Errors in order:
404 (run not found or no access: the same code GetAgentRun answers) -> 400 `Validation.Failed` (instruction too long) -> 409 `Projects.Archived` ->
`Agents.RunNotRetryable` (new: not a Pipeline run, not terminal-Failed/Escalated/Cancelled, or not the latest run of the task)
-> `Tasks.AgentNotAssigned` (new: the task's assignee is not the agent) -> `Agents.ProviderNotConfigured` ->
`Projects.RepositoryNotSynced` -> `Tasks.InvalidTransition` (status not ToDo/Doing/Review) -> `Tasks.Blocked` (block set by a
human) -> `Agents.RunAlreadyActive`. In one unit of work: ClearBlock (agent-set block, actor the human), AddSummary (instruction
given: author the human, outcome Partial, body `Retry instruction: <text>`, runId null), queue the Pipeline run
(`Trigger = Retry`, `RetryOf = runId`, limits from the current `PipelineOptions`); publish after commit as the hand-over does.
Choreography `ReturnToDoingOnRetry`: when a Pipeline run with `Trigger = Retry` starts on a task in Review, `ReturnToDoing(agent)`;
on ToDo the existing StartDoing rule applies; on Doing nothing.

**C11 F6 guards (WS1).** Root cause in `lead-repro-f6.md`. `AnalystRunHandler` checks Backlog at start (and not blocked, as today)
and Backlog again inside the effects unit of work before writing anything (a block during the call keeps the 3.6 R1-02 behaviour:
round stored, promotion fails; DECISION: the F6 invariant is about Backlog); otherwise the run ends `Cancelled` (today the start check ends it `Failed`) with the existing constant
`AgentRunReasons.TaskNotInBacklog`, whose text becomes `"Task left Backlog."` (F6 wording; assertions on the old text are
legitimately updated); no round, comment or score is written. `RefinementCommands.AnswerAsync` queues the re-evaluation only when
the round is still Open after the answer AND the task is still in Backlog; otherwise it returns `reevaluationQueued = false` with
no error code. The web Refinement section renders only `RefinementRound`s (never comments by the agent, never pipeline output).

**C12 Edit kinds (F8, WS2).** `EditKind.ReplaceFile = 3` (appended): `Content` holds the full new file, allowed only for an
existing file whose current size is `<= Agents:Pipeline:WholeFileMaxBytes` (default 8192), new validation rule
`WholeFileTooLarge`. Schema catalogue + golden files updated by WS2 (the stub keys on schema properties, WS5 adds the kind).

**C13 Tolerant matching (F8).** Order: exact match (unique) -> entity-decoded exact (3.8 R1-01) -> normalized match: lines
compared after CRLF->LF, trailing whitespace trimmed, and leading whitespace trimmed; accepted only when exactly one window of
the file matches; the replaced span is the original lines of that window, the replacement keeps the model's text but re-indents
it by the indentation difference of the first matched line (DECISION WS2 may refine, documented). Zero or more than one match ->
validation failure `SearchNotFound` / `SearchAmbiguous` (never a guess).

**C14 Retry feedback (F8).** The validation error text appended to the implementer retry: `Edit #<i> (<path>): <rule>.` plus,
for SearchNotFound, `Closest lines:` and the top 3 lines of the file by similarity (normalized Levenshtein ratio over trimmed
lines, ties by line number) with their line numbers; the whole block is delimited and escaped like the other untrusted sections.
The implementer prompt's file sections are numbered `<n>| <line>`; the model is told not to copy the numbers (and the matcher
strips a leading `^\s*\d+\| ` prefix from every search line when the raw and normalized searches fail: DECISION C14a).

**C15 Visible terminal reason (F8a).** `AgentRun` DTO gets `escalationKind` (already there if present) and `failureDetail`
(sanitized, <= 500 chars: the last validation error summary `Edit #i (path): rule`, never prompt or model output beyond it).
Every handler exit path ends the run terminal (Succeeded/Failed/Escalated/Cancelled) with a reason; a stage timeout is reported
as escalation reason `AgentRunReasons.ProviderTimeout = "The AI provider did not answer in time."`, not as invalid output.

**C16 Timeouts and budgets (F8c).** New `Agents:Pipeline:ImplementerTimeoutSeconds` (default 600) used for the implementer call;
`Ai:Ollama:RequestTimeoutSeconds` stays the default for other calls. Budget values changed only on evidence and recorded in
ws2-report.md with the observed numbers.

**C17 Fixture repository for F8 (DECISION).** `https://github.com/octocat/Spoon-Knife` (public, github.com is in the e2e
allow-list; files `index.html`, `styles.css`, `README.md`) for the live samples: S (README line), M (change a CSS rule in
`styles.css`), L (add a section to `index.html` and its style to `styles.css`). The stub keeps `octocat/Hello-World`.

**C18 Error catalogue.** New: `Agents.RunNotRetryable` (409), `Tasks.AgentNotAssigned` (409).
Removed: `Tasks.ContextNoteRequired`. Reused: `Tasks.ScoreRequired` (now domain-raised), `Tasks.AgentRunActive`, `Tasks.AttachmentNotFound`, `Refinement.MaxRoundsReached`,
`Refinement.NotOpen`. Each new code: conventions.md row, a unit test, the API contract.

**C19 Activity types.** `AttachmentRemoved = 19`, `AgentRunRetried = 20` appended; web ActivityTypes list grows to 21.

**C20 Operation count.** 67 -> 69 operations (RemoveAttachment, RetryAgentRun); analyst retry reuses QueueAnalystRun.
WS0 adds both controller actions returning `NotImplementedYet()` with the right attributes so parity holds; WS3 / WS2 implement.

**C21 Ownership split of shared files.** `TaskCommands` (Move, PromoteManually call, Assign without note) and
`AgentHandoverService` + the memory provider's hand-over block: WS3. `RefinementCommands`, `AnalystRunQueuer`,
`AnalystRunHandler`, `AnalystEffects`, `AgentRunCommands` (QueueAnalystRun mode): WS1. `PipelineRunHandler`, `EditSet`, prompts
and templates, `EditKind`, Llm schema catalogue and golden files, choreography handlers, the new retry service, the agent-run
controller retry action, the activity mapping for AgentRunRetried: WS2. The activity mapping for AttachmentRemoved and the
attachments controller: WS3. Domain contracts, DTO records, docs/api: WS0.

**C22 Web scope (WS4).** Consumes the WS0 contract; no contract change. `blocked.setByAgent`, run `trigger`, `failureDetail`
come from the contract. The localStorage key is `taskpilot.section.<userId>.<sectionId>` (DECISION).

**C23 Stub scenarios (WS5).** `[stub:pipeline-retry-pass]`: the first Pipeline run for the task ends Escalated Blocked (bad
edit on every attempt), every later run for the same task passes (the stub keys the state on the task title marker + a counter
per task, reset with the stub's existing reset endpoint if any). `[stub:analyst-late]`: the analyst answer is delayed (a
configurable sleep, default 5 s) so the E2E can move the task out of Backlog before effects commit (F6). `ReplaceFile` support in
the implementer scripts used by a new `[stub:pipeline-whole-file]`.

**C24 Docs sweep.** After integration no doc states Done is terminal, a context note is required, or the picker offers the AI
Agent (phase 4 grep: `terminal`, `ContextNoteRequired`, `context note is required`, `later iteration`).
