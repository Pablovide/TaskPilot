# Contract: tasks 3.7 + 3.8 (task memory, human<->agent reassignment, minimal agent pipeline)

Section 2 of the Orca prompt, verbatim (P1-P12), followed by the lead amendments C1-C30. The amendments settle or narrow a P item
after reading the code at `main` @ 63281a0; where an amendment and a P item differ, the amendment wins. Workers never revisit
either; anything neither settles is a `// DECISION:` in code plus a line in the report.

## Section 2 (verbatim)

```
P1  Scope. Built (stub -> real): AssignTask with an agent assignee (human -> agent hand-over and
    first assignment to the agent; 202 + AgentRun), AssignTask agent -> human (refused while a run
    is active), GetAgentRunProposal, ListTaskSummaries, AddTaskSummary, a new
    `DownloadAgentRunProposalPatch` (GET agent-runs/{runId}/proposal/patch, text/x-diff,
    ProjectAccess); the minimal pipeline handler; task memory; the choreography handlers of P5.
    Stays 501: ApproveAgentRunProposal (Could, M14: applying a patch is the post-CAT3 feature
    buffer), ListTaskCheckpoints / AddTaskCheckpoint (8b, Should). Not built: architect and tester
    stages (9b), test execution (M13), any Git write, pull requests, automatic re-runs after an
    escalation, real-time updates.
P2  Pipeline profile (domain change, unit tested). `RunLimits` (or AgentRun) gains
    `PipelineProfile { Minimal, Full }`, default Minimal; Full keeps today's five-stage behaviour
    untouched (tests stay green). Minimal: Planner -> Implementer -> Reviewer; Reviewer Pass ->
    NextStage null (run can Succeed); Reviewer Bounce -> Implementer regardless of finding kinds
    (no architect), counted in ReviewCycles with MaxReviewCycles = 3 -> ReviewLoopLimit
    escalation; Blocked -> Escalate(Blocked); the global stage cap stays (default 20, so 1 + 2 x 4
    fits). The profile is copied into the run at queue time from configuration
    `Agents__Pipeline__Profile` (Minimal; Full is rejected at startup with a clear message until
    9b exists, DECISION).
P3  Hand-over rules (application + domain, ADR 0040, gap G4 resolved).
    - Human -> Agent (AssignTask with `{ kind: Agent }` on a task assigned to a human): the domain
      `Reassign` rules apply (context note, working branch given or already set, mandatory
      instruction). Extra pre-checks, in this order, each one 409 code: archived project; AI
      provider configured (`Agents.ProviderNotConfigured`); project has a repository with a
      successful sync (`Projects.RepositoryNotSynced`; the output is a patch against it); task
      status is ToDo or Doing (`Tasks.AgentHandoverNotAllowed`: Backlog must be refined/promoted
      first, Review must be moved back to Doing by a human for rework, Done is closed; closes G7 by
      rule instead of a new command); not blocked (`Tasks.Blocked`); no active run
      (`Agents.RunAlreadyActive`). Then `Reassign` + `AgentRun.Queue(Pipeline, budget from
      MaxTokensPerRun, limits with the profile)` in ONE unit of work, publish after commit, 202
      with the run (Location GetAgentRun) per ADR 0040.
    - First assignment to the Agent (unassigned task): the API performs `Assign(caller)` then
      `Reassign(Agent, ...)` in the same unit of work with the same inputs and pre-checks
      (instruction mandatory, branch, context note defaulting to "First assignment" if empty);
      the timeline shows both entries (DECISION recorded; no new domain command).
    - Agent -> Human (Pablo's decision): refused with 409 `Tasks.AgentRunActive` while the task
      has a Queued or Running run of any kind; otherwise the domain `Reassign` (context note and
      branch) as for humans; no run is cancelled implicitly. The UI disables the action and points
      to "Cancel run" (P10).
    - Human -> Human stays as 3.1/3.3 built it.
P4  Task memory (8a).
    - Per-run summary: when a Pipeline run reaches a terminal state (Succeeded, Failed, Escalated,
      Cancelled) the executor's terminal step adds one `TaskSummary` to the task, author
      Actor.Agent, in the same unit of work as the terminal transition, with `SummaryOutcome`
      Completed (Succeeded), Partial (Escalated or Cancelled after at least one stage recorded) or
      Failed. Body composed deterministically, no extra LLM call (DECISION: no token cost, always
      available even after a crash): instruction (first 300 chars), plan headline (first lines of
      the plan, if any), files touched by the proposal with edit counts, review verdict and
      rationale (truncated), loops used, escalation kind and sanitized reason, tokens, model, base
      commit, branch; max 4000 chars; markdown-free plain text with fixed labels. Analyst runs do
      not add summaries (their rounds and rationale already are their memory).
    - Humans may add a summary (AddTaskSummary, Should, now real: author = the human, outcome
      required, body 1-4000) e.g. a hand-off note when taking the task back.
    - Memory provider (`ITaskMemoryProvider`, Domain.Impl, provider neutral): builds the text of
      the reserved `memory` prompt section from, newest first: the latest hand-over to the agent
      (instruction, context note, branch, who, when) always included in full; the previous
      summaries (newest 3, then older ones as one-line headlines); earlier reassignment notes as
      one-liners; bounded by a token share `Agents__Memory__Share` (default 15% of the call
      budget), shrink order before the repository context. Delimited and escaped like every
      untrusted section (`IsUntrusted: true`). The analyst's handler fills the same section
      (no-op when the task has no memory). Golden snapshot test for a fixed task.
P5  Choreography (rows of task-status.md, in-process handlers, same unit of work, follow-up
    failures that are business errors are logged and recorded as activity, never rolled back):
    - Row 7 is NOT an event handler: queuing happens in the AssignTask unit of work (P3) so the
      202 can carry the run; record the DECISION and update the table.
    - Row 1 `StartTaskOnRunStarted`: Pipeline run Running -> `TaskItem.StartDoing(Agent)` (ToDo ->
      Doing); already Doing -> no-op (resume after Interrupt).
    - Row 2 `SendTaskToReviewOnRunSucceeded`: Pipeline Succeeded -> `SendToReview(Agent)`;
      Blocked meanwhile -> activity entry, run stays Succeeded, proposal kept.
    - Row 4 `HandBackTaskOnMissingContext`: Pipeline Escalated(MissingContext) ->
      `EscalateForMissingContext(Agent)` (back to Backlog) and `Reassign` to the human who made
      the last hand-over to the agent (context note = the run summary headline + the missing
      context question; branch kept). DECISION recorded (report: "missing context -> back to
      Backlog"; returning the task to its delegator makes the question visible to someone).
    - Row 5 `FlagTaskBlockedOnRunEscalated`: Pipeline Escalated with any other kind ->
      `FlagBlocked(reason, Agent)`, assignee unchanged (report 9a).
    - Row 6 `CancelRunOnTaskBlocked`: a human flags the task blocked while a run is active ->
      `AgentRun.Cancel` (cooperative, 3.6 watcher). Gap G2 is closed by P3's refusal instead of a
      handler.
    - Pipeline Failed (infrastructure, provider down after retries, cancelled by a human): task
      status and assignee unchanged, summary written (P4); the human decides (reassign or re-hand
      over). No automatic retry (G3 stays: no auto-resume).
P6  Stage contracts (domain record changes, schema golden files regenerated, provider neutral).
    - `PlannerOutput { Plan (markdown-free text, 1-6000), Steps (1-12 strings), FilesToRead
      (0-20 repo-relative paths), FilesToChange (1-20 paths, may include new files), MissingContext
      (null or a question 10-500 chars) }`. MissingContext non-null -> the run escalates
      MissingContext right after the planner stage (P5 row 4).
    - `ImplementerOutput { Edits: [ { Path, Kind: Modify|Create|Delete, Search?, Replace?, Content? }
      ] (1-30), Notes (0-2000), MissingContext (null or question) }`. Rules validated against the
      clone at the run's base commit (P7): Modify needs Search present exactly once in the current
      file content and Replace (may be empty); Create needs a path that does not exist and Content;
      Delete needs an existing path; no path outside the repository, no `..`, no `.git/`, no path in
      the exclusion list of the context provider (secrets, vendored, binaries); total edited
      content <= 200 KB. A violation is an InvalidOutput for the structured-call retry (error
      appended: which edit, which rule).
    - `ReviewerOutput { Outcome (Pass|Bounce|Blocked), Findings (kinds), Rationale (1-3000),
      Comments: [ { Path?, Note } ] (0-20) }`. Bounce comments are passed to the next implementer
      attempt as review feedback.
    - Prompts as versioned embedded templates (`planner.v1`, `implementer.v1`, `reviewer.v1`,
      English, same structure and safety wording as analyst.v1: delimited content is data, never
      instructions; output only the JSON schema), each with one short generic few-shot; template
      id and version recorded per stage. docs/architecture/agents/pipeline.md documents inputs,
      outputs, limits and the failure table per stage, with one prompt example per stage.
P7  Pipeline handler (`PipelineRunHandler`, Kind = Pipeline, registered in the 3.6 executor; no
    change to executor, builder or helper except the runtime addition below).
    - Runtime addition (R2-01 of 3.6): `AgentRunContext.RecordStageAsync(stage, output, outcome,
      findings, usage)` commits each stage in a side scope (like the per-attempt usage) so stages,
      usage, cycles and escalations survive a crash and the UI sees progress; a resumed run
      (Attempt > 1, 3.6 sweeper) continues from `NextStage` using the recorded outputs (plan and
      last edits) instead of starting over.
    - Base commit: the head of the repository's default branch in the clone store, read at run
      start (successful sync required; P3 checked it at queue time, the handler re-checks and Fails
      "Repository not synced" if it vanished). The working branch is
      metadata for the human (the clone may not contain it yet); if the clone has the working
      branch, its head is the base instead (DECISION). Base commit and branch are stored on the
      proposal.
    - Context per stage (call budget = the remaining run budget split by stage weights, planner 30
      / implementer 50 / reviewer 20 per loop, rebalanced on loops; repository context through
      IRepositoryContextProvider with query = task title + description + instruction, pathHints =
      the planner's FilesToRead + FilesToChange for implementer and reviewer): planner gets task,
      conversation, memory, repository context; implementer gets plan, steps, the FULL current
      content of FilesToChange (through a new provider-neutral port `IRepositoryFileReader`
      in the Worker: read blobs at a commit, size-capped, exclusion list enforced), memory, review
      feedback on loops; reviewer gets plan, the rendered unified diff, the changed files' new
      content around the edits, memory.
    - Edit validation and diff: a pure, provider-neutral `EditSet` validator + applier in memory
      (strings only) + unified diff renderer (3 lines of context, `a/` `b/` prefixes, `git apply`
      compatible), unit tested including CRLF, trailing newline and Unicode; the diff is what the
      reviewer and the human see.
    - Success: Reviewer Pass -> `Succeed(ChangeProposal(Plan, DesignNotes "" (minimal), Patch =
      unified diff, TestSummary = "Tests not executed (container test execution is a later
      feature)", edits JSON, base commit, branch))` (ChangeProposal gains EditsJson, BaseCommit,
      Branch; migration).
    - Escalations as P2/P5; token budget as 3.6 (shrink repository, then conversation, then
      memory; escalate TokenBudget); cancellation and heartbeat as 3.6.
P8  API.
    - AssignTask agent paths per P3 (`If-Match` as today; 202 for hand-over to the agent with the
      AgentRun body, 200 otherwise).
    - GetAgentRunProposal: 200 with plan, steps, files, edits summary (path, kind, counts), diff
      text, base commit, branch, test summary; 404 `Agents.ProposalNotFound` when the run has none.
    - DownloadAgentRunProposalPatch: `text/x-diff; charset=utf-8`, `Content-Disposition:
      attachment; filename="TP-<n>-run-<short id>.diff"`, nosniff (same helpers as 3.4 downloads).
    - ListTaskSummaries (newest first, contract paging) and AddTaskSummary (human, append-only, no
      If-Match).
    - GetAgentRun / ListTaskAgentRuns now expose stages (stage, cycle, outcome, findings, tokens,
      at, template version), profile, review cycles, next stage, base commit (additive fields).
    - All ProjectAccess through the guard; 404 for inaccessible; contract changes via P11.
P9  Observability. Per stage: Information log (run id, attempt, stage, cycle, model, tokens,
    latency, outcome class), prompts and outputs only at Debug in Development (3.6 rule). Activity
    (3.4/3.6 handlers + new types appended): AgentStageCompleted (stage, cycle, outcome, tokens,
    model) per stage, AgentHandover (instruction excerpt <= 140 chars, branch) on human -> agent,
    SummaryAdded (outcome, author kind); AgentRunFinished as in 3.6 with profile and loops.
    docs/domain/activity.md extended, including the G6 query per stage.
P10 Web (Figma 2:445 / 2:257 / 15:293; tokens only; a11y as 2.7 D7).
    - Reassign dialog 05: the AI Agent option is enabled; choosing it shows the agent step:
      instruction (required, multiline), working branch (prefilled from the task or suggested
      `tp-<n>-<slug>`, datalist from the 3.5b branches), context note (required); the dialog shows
      the pre-check reasons inline before submit (provider, repository sync, status, blocked,
      active run) using the run/rounds data already loaded; submit -> 202 -> the agent panel
      appears. Agent -> human reassignment is disabled while a run is active with the text "Cancel
      the agent run first" and a link to the Cancel button.
    - Agent run panel in the task detail: PipelineStage chips Planner / Implementer / Reviewer with
      status (done, running, pending, blocked) and cycle counter ("Review 2/3"), elapsed time,
      tokens used vs budget, Cancel; poll GetAgentRun every 2 s while active (stop on terminal or
      unmount), then refetch task, summaries, proposal, activity and board. Stage outputs
      expandable (plan and steps, review rationale and comments).
    - Proposal view (task in Review with a proposal): plan, files list with edit kinds, a unified
      diff viewer (built in-house, monospace, added/removed lines via tokens, line numbers,
      per-file collapse, keyboard navigable; no package), "Download patch" (blob download through
      the request wrapper as in 3.4) and the copyable command `git apply TP-<n>-run-<id>.diff`;
      the note "Applying the patch to the repository is done by a human" (M14 later).
    - Memory section ("Task memory"): summaries newest first (agent ones violet with outcome Badge,
      human ones with avatar) and the hand-over history (from GetTask reassignments: who -> whom,
      note, instruction, branch); "Add note" opens AddTaskSummary.
    - Board: agent-assigned cards use the Agent variant; an active pipeline run shows the
      PipelineStage chip with the current stage ("Planning", "Implementing", "Reviewing 2/3");
      cards move columns on the next refetch after the run's status changes.
P11 Contract, errors, docs. All changes in docs/api (tasks.yaml AssignTask agent semantics and new
    409 codes, agents.yaml proposal/summary/run fields and the new download operation,
    components), re-bundled, lint 0/0, the Api.Tests JSON fixture regenerated, authorization
    parity green (new operation ProjectAccess, guard-covered), runtime-vs-contract parity with no
    differences (67 operations), conventions error table rows, a unit test per new error, `501`
    removed from the implemented operations. coverage.md implementation status updated (expected
    65 of 67: verify and record the real number). Migrations for P2, P7 fields; db/init regenerated
    by the lead. Docs: ai-layer.md (pipeline handler, RecordStageAsync, memory section),
    agent-run.md (Minimal profile diagram and table), task-status.md (rows 1, 2, 4, 5, 6, 7 built,
    G2 / G4 / G7 resolved as P3/P5 say), refinement-round.md (memory in the analyst prompt),
    docs/architecture/agents/pipeline.md (P6), docs/domain/activity.md (P9).
P12 Tests (no new packages).
    - Domain.Tests: Minimal profile (pass path, bounce to implementer, loop limit at 3, blocked,
      stage cap), Full profile unchanged (existing tests green), ChangeProposal new fields,
      hand-over rules, new errors.
    - Domain.Impl unit tests with fakes (scripted ILlmClient, fake context provider and file
      reader, fake clock): every P3 pre-check in order and the single-unit-of-work queue, first
      assignment path, agent -> human refusal, memory provider (ordering, budget, escaping, golden
      snapshot), summary composition for every terminal state, each P5 handler (success, no-op and
      business-failure branches), pipeline handler (happy path, bounce then pass, three bounces ->
      ReviewLoopLimit, planner MissingContext, implementer MissingContext, invalid edits ->
      retries with the specific error -> Blocked, token budget shrink then escalation, resume from
      NextStage after an interrupt, cancellation between stages), EditSet validator/applier/diff
      renderer (all edit kinds, ambiguous or missing search, path traversal, excluded paths, size
      cap, CRLF, no trailing newline, Unicode, `git apply --check` compatibility verified once in a
      test that runs `git apply` ONLY if a git binary exists in the test environment, otherwise
      skipped with a reason; production code never calls git).
    - Infrastructure: IRepositoryFileReader against local LibGit2Sharp repositories in temp
      folders (blob at commit, size cap, exclusions, missing path).
    - Api.Tests: the patch download headers, AssignTask 202 vs 200 mapping, new error mappings.
    - LLM stub (extend web/e2e/fixtures/llm-stub, Node built-ins only, its own node tests): scripted
      planner/implementer/reviewer responses selected by markers in the task title, recognising
      which stage is asking from the schema name in the request: `[stub:pipeline-pass]`,
      `[stub:pipeline-bounce1]` (reviewer bounces once then passes), `[stub:pipeline-loop]` (bounces
      forever -> ReviewLoopLimit), `[stub:pipeline-missing]` (planner MissingContext),
      `[stub:pipeline-bad-edit]` (implementer search text not found three times -> Blocked),
      `[stub:pipeline-slow]` (cancellation and Worker-kill cases). The edits target files of a tiny
      fixture repository the E2E links (the 3.5b public test repository, or a fixture repository
      the stub serves only if 3.5b's allow-list mechanism permits it in the e2e override,
      architect's call, DECISION).
    - API E2E (web/e2e/api-pipeline.spec.ts, e2e override, outbound network as in 3.5b or NOT RUN):
      hand over a ToDo task -> 202 -> stages recorded -> task Doing then Review -> proposal with a
      valid diff -> patch download headers and body -> summary Completed in memory; bounce1 ->
      ReviewCycles 1, Succeeded; loop -> Escalated ReviewLoopLimit, task blocked, assignee still the
      agent, summary Partial; missing -> task back in Backlog assigned to the delegating human with
      the question in the context note; bad-edit -> Escalated Blocked with three attempts' usage;
      agent -> human while running -> 409, after cancel -> 200; every P3 pre-check -> its 409 in
      order; first assignment to the agent works; member without access -> 404 on every new or
      changed operation; memory section reaches the stub (the stub echoes a hash of the memory
      section in a debug field the test checks, test-only); Worker restart during slow ->
      resumed from NextStage (Attempt 2) and finishes.
    - UI E2E (web/e2e/agent-handover-ui.spec.ts): hand over through dialog 05, watch the stage
      chips progress, open the proposal and the diff, download the patch, see the summary in Task
      memory, cancel a slow run and reassign back to a human; the agent card chip on the board;
      screenshots 1440x900 (dialog 05 agent step, run panel running, proposal with diff, memory
      section, board with an agent card) to docs/orchestration/agent-pipeline/screens/.
    - Live smoke (opt-in, `--profile ai`, `${OLLAMA_MODEL}`): one hand-over on a small sample task
      against the linked test repository; record outcome, stages, loops, tokens, latency, whether
      the diff passes the validator, in status.md as G6 data; never a gate.
    - The whole existing suite stays green (e2e override, and with `--profile ai`).
```

## Lead amendments (C1-C30)

Code facts these rest on: `AgentRun.RecordStage` adds the stage usage to the run total; the 3.6 helper already adds every
attempt's usage (`AgentRunSession.CommitUsageAsync`); domain events are dispatched in-process by `EfUnitOfWork` inside
`SaveChanges` (same transaction, up to 10 rounds); the Tasks module may not reference the Agents module (dependency convention
test; Agents -> Tasks is allowed); the exclusion list lives in `Infrastructure.Impl/Git/Context/RepositoryExclusions`;
`AssignTaskInput` has no instruction yet (the contract already has `instruction`); the 3.5b E2E links the public repository
`https://github.com/octocat/Hello-World` (one file, `README`, content `Hello World!` plus a newline).

**C1 Base and numbering.** `feat/agent-pipeline` from `main` @ 63281a0 (ed43b47 + one CI commit). ADRs 0123-0134 are free;
the ranges of section 3 hold.

**C2 Review loop count (P2, P12).** The existing domain rule stays (it is also Full's rule): a reviewer bounce while
`ReviewCycles < MaxReviewCycles` increments `ReviewCycles` and goes back to the Implementer; the bounce that would exceed it
escalates `ReviewLoopLimit` and `ReviewCycles` stays 3. With the default 3 that is: P, I, R(b1), I, R(b2), I, R(b3), I, R(b4) ->
Escalated after 9 stage executions (the "1 + 2 x 4" of P2). Every test named "loop limit at 3" / "three bounces ->
ReviewLoopLimit" asserts: the fourth bounce escalates, `ReviewCycles == 3`, 9 stages recorded.

**C3 Profile shape (P2).** `enum PipelineProfile { Minimal = 0, Full = 1 }` in `Domain.Contracts/Agents/Runs`;
`RunLimits.Profile` (new property, `RunLimits.Create(..., PipelineProfile profile = PipelineProfile.Minimal)`); `RunLimits.Default`
is Minimal. Existing five-stage tests pass `PipelineProfile.Full` explicitly (the only change to them). Column
`Limits_Profile` (int, default 0) through the owned `RunLimits` mapping. Minimal transitions: Planner Pass -> Implementer;
Implementer Pass -> Reviewer; Reviewer Pass -> null; Reviewer Bounce -> Implementer whatever the findings (findings still
stored); Architect and Tester are never `NextStage` (recording them answers `Agents.WrongStage`). The stage cap check is
unchanged.

**C4 Missing context as a stage outcome (P6, P5 row 4).** `StageOutcome` gains `MissingContext = 3` (append). Valid only for
Planner and Implementer (`Agents.StageCannotAskForContext` otherwise, 409-free domain error). Recording it stores the stage
and escalates the run `EscalationKind.MissingContext` with the fixed reason `AgentRunReasons.MissingContext = "The agent needs
more context from a human."`. The question itself is model output: it stays in the stage output JSON and reaches humans only
as data (the hand-back context note, the summary, the run panel), never in a reason or a log above Debug.

**C5 Stage usage is not counted twice (P7).** `AgentRun.RecordStage(..., TokenUsage usage, DateTimeOffset now, bool
countUsage = true)`: the runtime passes `countUsage: false` (the helper already added every attempt's usage, C8 of 3.6); then
the stage stores `usage` for reporting and neither the total nor the budget check changes. Full and existing tests keep the
default `true`.

**C6 Stage record fields.** `StageExecution` gains `PromptTemplate` (string?, max 100, e.g. `planner.v1`). `RecordStage` takes
it as an optional parameter. `Output` stores the validated stage output serialized as camelCase JSON of the stage record (C9).
`AgentRun.RecordStage` raises a new event `AgentStageRecorded(RunId, TaskItemId, Stage, Cycle, Outcome, Findings, Usage,
PromptTemplate, Model, At)` (source of `AgentStageCompleted`, C14).

**C7 RecordStageAsync (P7).** WS0 adds to `Runtime/Abstractions`: `IAgentRunStageRecorder { Task<StageRecordResult>
RecordAsync(StageRecord record, CancellationToken ct) }`, record `StageRecord(Stage, OutputJson, Outcome, Findings, Usage,
PromptTemplate)`, result `StageRecordResult(bool Recorded, AgentRunStatus Status, PipelineStage? NextStage, int ReviewCycles,
EscalationKind? Escalation)`, and `AgentRunContext` gains a `Stages` (IAgentRunStageRecorder) parameter plus the convenience
method `RecordStageAsync(...)` that P7 names. WS2 implements it in `AgentRunSession` (side scope, same gate, fresh read, same
lost-run rule as `CommitUsageAsync`; `countUsage: false`) and passes it in the executor's context construction (the one
executor change allowed). The handler mirrors the result onto nothing: it continues from `StageRecordResult` and returns the
matching outcome (an escalation recorded in the side scope is already terminal; the executor's `FinishAsync` sees it and
returns Finished).

**C8 Resume (P7).** On `Attempt > 1` the handler reads `context.Run.Stages` (the executor's read at start) and continues at
`NextStage`: the plan is the last Planner output; when NextStage is Reviewer the last Implementer output's edits are re-validated
and re-rendered against the same base commit (taken from the run, C10); when NextStage is Implementer after a bounce the last
Reviewer comments are the feedback. Nothing recorded is run again.

**C9 Stage records (P6).** In `Domain.Contracts/Agents/Llm` (replacing the 3.5a single-field records; golden schema files
regenerated): `PlannerOutput(string Plan, IReadOnlyList<string> Steps, IReadOnlyList<string> FilesToRead,
IReadOnlyList<string> FilesToChange, string? MissingContext)`; `ImplementerOutput(IReadOnlyList<ProposedEdit> Edits, string
Notes, string? MissingContext)` with `ProposedEdit(string Path, EditKind Kind, string? Search, string? Replace, string?
Content)` and `enum EditKind { Modify, Create, Delete }`; `ReviewerOutput(StageOutcome Outcome, ReviewFindingKinds Findings,
string Rationale, IReadOnlyList<ReviewComment> Comments)` with `ReviewComment(string? Path, string Note)`. Schema names (the
stub keys on them): `planner_output`, `implementer_output`, `reviewer_output` (WS0 checks the existing catalogue's naming and
keeps it if it already differs, recording the real names in the report). Bounds of P6 are validated by the handler (WS2), not by
the records. With MissingContext set, Planner may have 0 FilesToChange and 0 Steps, Implementer 0 Edits.

**C10 Run base commit and proposal (P7).** `AgentRun` gains `BaseCommit` (string?, 40 hex) and `Branch` (BranchName?), set once
by `AgentRun.RecordBase(commit, branch)` (Running only, idempotent for the same value, `Agents.BaseAlreadyRecorded` for a
different one); WS2 records it through the side scope before the planner call (the stage recorder gets a second method
`RecordBaseAsync`). `ChangeProposal.Create(plan, designNotes, patch, testSummary, editsJson, baseCommit, branch, now)` (the old
overload removed, callers fixed); `EditsJson`, `BaseCommit`, `Branch` required for a Pipeline proposal. The P7 test summary text
is the constant `ChangeProposal.TestsNotExecuted`.

**C11 Repository file reader (P7).** Port in `Domain.Contracts/Agents/Llm/IRepositoryFileReader`:
`Task<Result<RepositoryBase>> ResolveBaseAsync(ProjectId project, BranchName? workingBranch, CancellationToken)` -> `RepositoryBase(Commit,
Branch, DefaultBranch)` (working branch head when the clone has it, else the default branch head; `Projects.RepositoryNotSynced`
when there is no successful clone) and `Task<Result<IReadOnlyList<RepositoryFileState>>> ReadAsync(ProjectId project, string
commit, IReadOnlyList<string> paths, int maxBytesPerFile, CancellationToken)` -> `RepositoryFileState(Path, FileStatus Status,
string? Content)` with `FileStatus { Present, Missing, Excluded, TooLarge, Binary, Invalid }` (Invalid = absolute, `..`, `.git/`,
backslash-normalised traversal). Exclusions are the 3.5b `RepositoryExclusions` (same rules as the context provider). Read-only
LibGit2Sharp in Infrastructure (WS3), registered in the Worker only. Default `maxBytesPerFile` 64 KiB
(`Agents__Pipeline__MaxFileBytes`). The `EditSet` validator (WS2) never touches Git: it receives the `RepositoryFileState`s of
every edited path (read once per implementer attempt) and rejects Excluded / TooLarge / Binary / Invalid paths as P6 says.

**C12 Hand-over service across modules (P3).** Tasks may not reference Agents, so `TaskCommands.AssignAsync` keeps the human
paths and delegates every path that involves the agent (new assignee Agent, or current assignee Agent) to a port declared in
the Tasks module, `Domain.Impl/Tasks/Commands/IAgentAssignment`, implemented in `Domain.Impl/Agents/Handover/AgentHandoverService`
(WS1). It runs the guard, the P3 pre-checks in order, `Assign` (first assignment) + `Reassign`, `AgentRun.Queue(Pipeline, budget,
limits with the configured profile, Actor.Human(caller))`, one `SaveChanges`, then `IAgentRunDispatcher` publish after commit,
and returns `AssignTaskResult(TaskDetailReadModel Task, AgentRunReadModel? Run)` (Run set -> 202). `AssignTaskInput` gains
`Instruction`. A queue-time race on the filtered unique index maps to 409 `Agents.RunAlreadyActive` as 3.6 does. The 3.6
`AgentHandOverNotImplemented` error and the controller's 501 branch are removed.

**C13 Pre-check order (P3, P12).** 404 (no access) -> 428/412 (If-Match, as today) -> 400 (request validation: instruction for
human -> agent, context note for a reassignment, branch syntax) -> 409 in P3 order: `Projects.Archived`,
`Agents.ProviderNotConfigured`, `Projects.RepositoryNotSynced` (link with `SyncStatus` succeeded and a `LastSyncedAt`; read
from the project, not the clone), `Tasks.AgentHandoverNotAllowed`, `Tasks.Blocked`, `Agents.RunAlreadyActive` -> domain
(`Tasks.SameAssignee`, `Tasks.WorkingBranchRequired`, ...). First assignment: context note defaults to `First assignment`.
Agent -> human: `Tasks.AgentRunActive` (409) when the task has a Queued or Running run of any kind, checked after the 400s.

**C14 Activity (P9).** `ActivityType` appends `AgentStageCompleted = 16`, `AgentHandover = 17`, `SummaryAdded = 18`. Data:
AgentStageCompleted `{runId, stage, cycle, outcome, findings[], tokens:{input,output,total}, promptTemplate?}` (entry `Model`
and `TokenUsage` set); AgentHandover `{runId, from: ActorRef, to: ActorRef, instruction (<= 140 chars, ellipsis), branch}`;
SummaryAdded `{summaryId, outcome, authorKind, runId?}`; AgentRunFinished data gains `profile?`, `reviewCycles?` (Pipeline only).
DECISION: a human -> agent hand-over writes ONE entry, `AgentHandover`, instead of `Reassigned` (no duplicate timeline row);
every other reassignment keeps `Reassigned`; a first assignment to the agent writes `Assigned` (caller) then `AgentHandover`.
Sources: `AgentStageRecorded` (C6), `TaskReassigned` (handler reads the task's last reassignment for instruction/branch and the
run id from the active run), `TaskSummaryAdded(TaskItemId, SummaryId, Outcome, Author, RunId?, At)` raised by
`TaskItem.AddSummary` (WS0). The handlers are WS1's.

**C15 Summary writer (P4).** "The executor's terminal step" is implemented as an in-process handler
`AddRunSummaryOnPipelineRunFinished` on `AgentRunStatusChanged` (terminal, Kind Pipeline): it runs inside the same
`SaveChanges` as every terminal transition (executor, helper overrun in a side scope, sweeper interrupt limit, dead-letter,
API cancel of a Queued run), so no path is missed. `TaskSummary` gains `RunId` (AgentRunId?, migration) and
`TaskItem.AddSummary(author, body, outcome, now, AgentRunId? runId = null)`; the handler skips a run that already has a summary
(idempotent). Outcome: Succeeded -> Completed; Escalated or Cancelled with >= 1 stage -> Partial; Failed, or Escalated/Cancelled
with 0 stages -> Failed. The body comes from `TaskSummaryComposer` (WS1, pure, also used by row 4 for the headline). Summary
body max 4000 (`TaskSummary.BodyMaxLength`, add the domain check `Tasks.SummaryBodyTooLong` if absent).

**C16 P5 handlers.** All in `Domain.Impl/Agents/Choreography/` (WS1), `IDomainEventHandler<...>`, Kind Pipeline only, business
failures logged through `IAgentRunLog.Warning` (fixed event names) and recorded on the existing `AgentRunFinished` entry as
the optional data field `followUp` = `not-applied:<error code>` (DECISION: no extra entry type; WS0 adds the optional string to
the contract data schema, WS1 sets it; the web shows "not applied: ..." as 3.6 does for the analyst). Rows 1 and 2 are idempotent:
`InvalidTransition` on an already-moved task is a silent no-op. Row 6 uses `AgentRun.RequestCancellation(humanId)` (Queued -> Cancelled at once, Running -> the
3.6 watcher), only when `TaskBlocked.By` is a human. Row 4 context note: `<summary headline> Question: <question>` truncated to
the reassignment note limit; branch kept; actor Agent.

**C17 Memory provider (P4).** `ITaskMemoryProvider` (Domain.Impl/Agents/Memory, WS1): `PromptSection? Build(TaskItem task,
int tokenBudget)` (pure; null when the task has no reassignment and no summary). Section `memory`, `IsUntrusted: true`,
ShrinkOrder after repository context and conversation (P7's order wins over P4's wording: repository, conversation, memory).
Budget = `Agents__Memory__Share` (default 0.15, `AgentRuntimeOptions.MemoryShare`) of the call budget. Content order: latest
hand-over to the agent (full; only truncated when it alone exceeds the budget), newest 3 summaries in full, older summaries
as one-line headlines, earlier reassignments as one-liners; drop from the oldest when over budget. Golden file
`Domain.Tests/Agents/Memory/memory.golden.txt`. The analyst handler adds the section (3.6 golden prompt example updated only by
the memory section).

**C18 Options (P2, P7).** `PipelineOptions` (Domain.Contracts/Agents/Runs) bound from `Agents__Pipeline__*`: `Profile`
(Minimal), `Temperature` 0.2, `PlannerMaxOutputTokens` 1500, `ImplementerMaxOutputTokens` 4096, `ReviewerMaxOutputTokens` 1024,
`MaxFileBytes` 65536, `MaxEditBytes` 204800, `RepositoryContextShare` 0.4; `Validate()` rejects Full with "Agents:Pipeline:Profile
Full needs the architect and tester stages (task 9b); use Minimal." and runs at Api and Worker startup.

**C19 Fixed reasons.** `AgentRunReasons` adds `MissingContext` (C4), `RepositoryNotSynced = "The repository is not synced."`,
`TaskNotWorkable = "Task is not in ToDo or Doing."` (the handler's start check: the task must be in ToDo or Doing, not blocked,
assigned to the agent; otherwise Fail and nothing recorded), `TaskNotAssignedToAgent = "Task is no longer assigned to the
agent."`, and reuses `TaskBlocked`, `ProjectArchived`.

**C20 Contract shapes (P8, P11; WS0 writes them, the lead regenerates later).** `AgentRun` gains `profile`, `reviewCycles`,
`nextStage`, `baseCommit`, `branch`, `stages[]` (`AgentRunStage {stage, cycle, outcome, findings[], tokens, at,
promptTemplate?, detail?}`); `detail` is returned by GetAgentRun only (null in lists) and holds exactly one of `planner {plan,
steps, filesToRead, filesToChange, missingContext?}`, `implementer {notes, edits:[{path, kind}], missingContext?}` (never search /
replace / content), `reviewer {outcome, findings, rationale, comments}`. `ChangeProposal` response {runId, plan, steps,
files:[{path, kind, added, removed}], diff, baseCommit, branch, testSummary, createdAt}. `TaskSummary` {id, author: Actor, body,
outcome, at, runId?}; AddTaskSummary request {body, outcome} -> 201. `BoardActiveRun` gains `nextStage?`, `reviewCycles`.
`DownloadAgentRunProposalPatch` is operation 67. AssignTask: 202 for every path that queues a run (human -> agent and first
assignment to the agent), 200 otherwise; new 409 codes listed in the description and conventions.md.

**C21 Proposal and patch filename.** `TP-<n>` is the task key as the board shows it (project key + number, e.g. `TP-12`); short id
= first 8 hex chars of the run id: `TP-12-run-1a2b3c4d.diff`. Body is the stored `Patch` exactly (UTF-8, no BOM).

**C22 Stage budgets (P7).** Remaining budget at each call is `TokenBudget - TokenUsage.Total`; the call budget for a stage is
`remaining * weight / sum(weights of the stages still expected)` where the expected sequence is the rest of the current loop
(planner 30, implementer 50, reviewer 20); each stage's prompt plan uses that as its section budgets and the helper's 3.6 guard
does the rest (shrink, escalate TokenBudget).

**C23 Handler start checks (P7).** Before any call: project not archived, task in ToDo or Doing, not blocked, assignee is the
agent, base resolvable (C11); each failure `Fail` with the C19 reason and nothing recorded. Row 1 moves the task to Doing when the
run starts, so on a resume the task is already Doing.

**C24 Fixture repository (P12, DECISION).** The stub's edits target `octocat/Hello-World` (the 3.5b public repository, already in
the e2e allow-list): Modify `README` (search `Hello World!`), Create `docs/taskpilot-e2e.md`. Bad-edit uses a search text that
is not in `README`. No fixture repository is served by the stub (the allow-list mechanism is host-based and the stub host would
have to be added to production configuration). Specs that need it are skipped with a reason when outbound network is off.

**C25 Stub debug echo (P12).** The stub returns the SHA-256 (first 16 hex) of the content between the memory delimiters of the
last request in a test-only endpoint `GET /__stub/last-memory-hash?taskKey=...` (the stub keys requests by the task key found in
the task section); nothing is added to the product's responses.

**C26 Board stage chip (P10).** Board text from `activeRun.nextStage` while Running: Planner "Planning", Implementer
"Implementing", Reviewer "Reviewing n/3" with n = reviewCycles + 1; Queued shows "Queued".

**C27 Web data.** The run panel polls GetAgentRun every 2 s with TanStack Query `refetchInterval` returning false once the status
is terminal; it then invalidates task, summaries, proposal, activity, agent runs and board queries once. Download patch uses the
3.4 blob helper.

**C28 Agents.** Codex probe passed (aa74266): WS3 and the WS5 stub go to Codex; every test and ADR they must deliver is listed by
name in their briefs and checked before integration.

**C29 Out of scope reminders.** No Git write API anywhere in `src/` (no `Commands.Checkout/Commit/Push`, `Repository.Index`,
`Network.Push`, `Process.Start`), ApproveAgentRunProposal, checkpoints and Full profile stay 501 / rejected.

**C30 Errors summary.** New: `Tasks.AgentHandoverNotAllowed` (409), `Tasks.AgentRunActive` (409), `Agents.ProposalNotFound`
(404, already in conventions as a request), `Agents.StageCannotAskForContext` (domain), `Agents.BaseAlreadyRecorded` (domain),
`Tasks.SummaryBodyTooLong` (400 if absent), `Tasks.SummaryOutcomeRequired` (400). Reused: `Projects.Archived`,
`Agents.ProviderNotConfigured`, `Projects.RepositoryNotSynced`, `Tasks.Blocked`, `Agents.RunAlreadyActive`. One unit test per new
error mapping (Api.Tests) and per domain error (Domain.Tests).
