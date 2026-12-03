# Contract: task 3.6 Analyst agent + shared agent runtime (section 2 of the prompt, verbatim) + lead amendments

Every workstream implements this. R1-R12 are fixed: do not revisit them. C1-C20 are the lead's amendments from phase 1 (facts found
while grounding, gaps the prompt did not settle). Where a C item narrows or settles an R item it says so and wins.

## R1-R12 (verbatim)

```
R1  Scope. Built (stub -> real): QueueAnalystRun, ListRefinementRounds, GetRefinementRound,
    AnswerRefinementQuestion, ConfirmRefinementScore, ListTaskAgentRuns, GetAgentRun,
    CancelAgentRun. Shared runtime (R2-R6). Analyst executor (R7-R9). UI (R11). Not built:
    pipeline stages, ChangeProposal, GetAgentRunProposal, ApproveAgentRunProposal (3.8),
    checkpoints/summaries, human<->agent reassignment and task memory (3.7), commercial provider
    (3.5a phase 2), notifications, automatic analyst runs on task creation (the report says agents
    run only on explicit user action; the only automatic trigger is R8's re-evaluation, which
    follows a human answer).
R2  Runtime: run execution in the Worker.
    - `AgentRunConsumer` delegates to a generic `AgentRunExecutor` (Domain.Impl, provider and
      Git neutral) that: loads the run and its task; checks the message attempt equals the run
      attempt (stale or duplicate delivery -> ack and no-op); `Start` (Queued -> Running,
      Attempt+1) committed before any LLM call; resolves an `IAgentRunHandler` by `AgentRunKind`
      (Analyst now; Pipeline registered by 3.8, until then a Pipeline run fails immediately with
      reason "Pipeline arrives with task 3.8"); runs it with a cancellation token linked to the
      host stop token, the run timeout (`Agents__RunTimeoutSeconds`, default 900) and the
      cancellation watcher (R5); maps the handler's outcome to Succeed / Fail / Escalate; acks.
    - Business outcomes are committed and acked; infrastructure exceptions follow the existing
      retry -> DLQ policy, and the DLQ consumer path (or the sweep) marks the run Failed with a
      sanitized reason so no run stays Running forever.
    - Publishing: QueueAnalystRun commits the Queued run, then publishes RunAgentRun after commit
      (messaging.md); close gap G1 by raising an `AgentRunQueued` event so the activity timeline
      records "queued" (new ActivityType appended: AgentRunQueued; existing AgentRunStarted /
      AgentRunFinished / RefinementEvaluated are now written by handlers).
R3  Runtime: prompt builder and retry helper (provider neutral, Domain.Impl).
    - `PromptBuilder` composes an `LlmRequest` from named sections with per-section token
      budgets: system instructions (versioned prompt templates as embedded resources, e.g.
      `Prompts/analyst.v1.md`, with the template id + version recorded on the run's activity
      entry), task (key, title, description, status, score), conversation (human comments
      oldest-first, agent comments marked as such, truncated from the oldest when over budget),
      previous rounds (questions, answers, outcomes), repository context (from
      IRepositoryContextProvider, R7) and an empty, reserved `memory` section that 3.7 fills.
      Untrusted content (task text, comments, repository files) is always inside delimiters
      with escaping, never concatenated into instructions; the system prompt says delimited
      content is data. Token counting with ITokenEstimator; the builder refuses to exceed the
      call budget.
    - `StructuredCallHelper.CallAsync<T>`: one initial `ILlmClient.CompleteAsync<T>` + up to two
      retries on `Llm.InvalidOutput` with the validation error appended as a new user message
      (ai-layer.md); `Llm.ProviderUnavailable` / `Llm.RateLimited` get at most 2 retries with
      exponential backoff (2 s, 8 s) and then fail the run (`Fail`, sanitized reason, not
      Escalate); `Llm.ModelNotAvailable` / `Llm.ContextTooLarge` fail at once. Every attempt's
      usage is added to the run (`AddUsage`) whether it succeeded or not.
R4  Runtime: token budget. The run's budget is copied at queue time from
    AiProviderConfig.MaxTokensPerRun (domain DECISION A-9). Before each call the helper checks
    `estimated prompt tokens + MaxOutputTokens <= remaining budget`; if not, it shrinks the
    repository-context section first, then the conversation, and if it still does not fit the run
    ends `Escalated` with a new `EscalationKind.TokenBudgetExceeded` if absent (or the closest
    existing kind, DECISION) and a sanitized reason. Actual usage after each call decrements the
    remaining budget; a call is never started with a non-positive remainder.
R5  Runtime: cancellation and crash recovery.
    - CancelAgentRun (human, ProjectAccess, 202 or 200 per contract): `AgentRun.Cancel(by)` for a
      Queued run immediately; for a Running run it sets the cancellation request (domain field if
      missing: `CancellationRequestedAt`, migration) and the executor's watcher polls it between
      LLM calls and at most every 2 s during a call, cancelling the token; the run ends
      `Cancelled`; partial results (e.g. questions not yet posted) are discarded; usage already
      spent is kept. A terminal run -> 409 `Agents.RunNotActive`.
    - Crash recovery: implement the OPEN design of messaging.md: `LastHeartbeatAt` on AgentRun
      written by the executor every `Agents__HeartbeatSeconds` (default 15) while Running,
      `IAgentRunRepository.GetStaleAsync(queuedBefore, heartbeatBefore)`, index on (Status,
      QueuedAt); a hosted `AgentRunSweeper` in the Worker (interval from AgentRunSweepOptions)
      re-publishes Queued runs older than the threshold and `Interrupt`s Running runs whose
      heartbeat is stale (attempt < MaxAttempts -> back to Queued and re-published with the new
      attempt; otherwise Failed "Worker interrupted too many times"). Idempotent; safe with one
      Worker instance; multi-instance documented as a limitation.
    - Single active run per task (ADR 0044): QueueAnalystRun pre-check plus a filtered unique
      index (TaskItemId where Status in Queued, Running) as the race guard; the violation maps to
      409 `Agents.RunAlreadyActive` (add the error).
R6  Runtime: observability and activity. Each LLM call logs (Information) run id, attempt, model,
    tokens in/out, latency, outcome class; never prompts or outputs above Debug, and Debug only in
    Development. Activity entries (3.4 handlers): AgentRunQueued (actor = human who queued),
    AgentRunStarted, AgentRunFinished (status, escalation kind or sanitized reason, total tokens,
    `Model` and `EstimatedCostUsd` from ILlmPricing — 0 for Ollama — and duration),
    RefinementEvaluated (outcome, proposed/confirmed score, number of questions). The run itself
    stores totals (TokenUsage, model, duration) so the evaluation of goal G6 can be computed from
    SQL; document the query in docs/domain/activity.md.
R7  Analyst executor (`AnalystRunHandler`).
    - Inputs: the task (must still be in Backlog and not blocked when the run starts, else the run
      Fails with "Task is no longer in Backlog" / "Task is blocked" and nothing is posted), all
      comments, all previous rounds of the task, the open round if any (with the answers linked to
      comments), and repository context when the project has a successfully synced repository:
      query = title + description, branch = the default branch, budget = `Agents__Analyst__
      RepositoryContextShare` (default 40%) of the call budget; no repository or never synced ->
      the section says "No repository linked" and the run continues (the analyst asks about code
      locations instead). No sync is triggered by the analyst (DECISION: syncing is a human action
      in 3.5b; the context shows the head commit and its sync time).
    - One structured call `StructuredCallHelper.CallAsync<AnalystOutput>`, temperature
      `Agents__Analyst__Temperature` (default 0.2), MaxOutputTokens 1024 (configurable).
    - Output rules (validated after parsing, a violation counts as InvalidOutput for the retry):
      IsReady=true requires zero questions; IsReady=false requires 1..`Agents__Analyst__
      MaxQuestionsPerRound` (default 5) questions, each 10-500 chars, deduplicated against
      already-asked questions of the task (case/whitespace-insensitive); ProposedScore is one of
      1,2,3,5,8,13; Rationale 1-2000 chars.
    - Prompt (`Prompts/analyst.v1.md`, English): role (analyst refining a backlog item for a small
      dev team), what "ready" means (clear goal, acceptance criteria inferable, no blocking
      unknowns, estimable), the score scale (Fibonacci story points with one-line meaning each),
      ask only what a human must decide, never ask what the repository context answers, never
      invent repository facts, output only the JSON schema. Few-shot: one short ready and one
      not-ready example, invented, generic.
R8  Analyst effects (one unit of work at the end of a successful run, choreography of
    refinement-round.md, closing gaps R1, R4, R11):
    - Persist the analyst rationale on the round (domain change: `Rationale`, migration; closes
      R11) and the run id that produced it.
    - Open round exists: answers are already linked; `Evaluate` it with the verdict (Ready ->
      `ToReadyRefinement` -> `TaskItem.PromoteToToDo(ready, Actor.Agent())` in the same unit of
      work; NeedsAnotherRound -> `Create` the next round with the new questions if rounds remain).
      No open round: `Create` round 1 (with questions, or with zero questions and evaluated Ready at
      once when IsReady).
    - Each new question becomes an agent comment on the task (Actor.Agent, body "Question n/m: ..."
      plus a short preface comment with the proposed score and rationale, DECISION on exact copy),
      linked to the question (ADR 0043).
    - Promotion failure (task blocked or moved meanwhile: R3 gap) -> round stays Ready, activity
      entry, the run still Succeeds; PromoteTask (3.1) retries later as today.
    - Max rounds reached (`Agents__Analyst__MaxRounds`, default = RefinementRound.DefaultMaxRounds
      3) and still not ready -> round NeedsAnotherRound, no new round, an agent comment "Refinement
      needs a human decision: maximum rounds reached" (closes R4 as far as the MVP goes), run
      Succeeds; QueueAnalystRun then answers 409 Refinement.MaxRoundsReached.
    - Automatic re-evaluation: AnswerRefinementQuestion, when it answers the LAST open question of
      the round, queues a new Analyst run (same pre-checks as QueueAnalystRun, actor = the
      answering human; if a pre-check fails, the answer is still saved and the response says so
      through a `reevaluationQueued: false` + reason field, contract change). This is the only
      automatic trigger (R1).
R9  Analyst API rules (agents.yaml is the contract; follow its pre-check order exactly):
    QueueAnalystRun 202 + Location (provider configured, rounds left, task in Backlog and not
    blocked, no active run; budget copied from the config). AnswerRefinementQuestion creates the
    human comment and links it atomically (ADR 0043). ConfirmRefinementScore: human only, Ready
    round and task still in Backlog, else 409 Refinement.AlreadyPromoted / NotReady (add missing
    codes). Reads ordered as the contract says. All ProjectAccess through the guard; 404 for
    inaccessible; archived project -> 409 Projects.Archived on every write. Close the
    corresponding "Domain changes requested" items.
R10 Contract and errors. All changes in docs/api (agents.yaml, tasks.yaml for activity types,
    components), re-bundled, lint 0/0, the Api.Tests JSON fixture regenerated, authorization
    parity green (all eight operations ProjectAccess and guard-covered), runtime-vs-contract
    parity with no differences, conventions error table rows, a unit test per new error, `501`
    removed from the eight operations. coverage.md implementation status updated (expected 57 of
    66 if nothing else changed: verify and record the real number). Migrations for R5/R8 fields
    and the filtered unique index, db/init/010-schema.sql regenerated by the lead. Docs:
    ai-layer.md (runtime: executor, handlers, prompt builder, helper, budget), messaging.md (sweep
    and heartbeat now built), agent-run.md and refinement-round.md (gaps closed or restated),
    task-status.md choreography rows 3 and 4, a new docs/architecture/agents/analyst.md (prompt,
    inputs, outputs, limits, failure table).
R11 Web (task detail; Figma 2:257 for layout and copy; tokens only; a11y as 2.7 D7).
    - Refinement section on Backlog tasks: "Ask analyst" (Primary, disabled with the reason when a
      pre-check would fail: no provider configured, run active, max rounds, blocked, not Backlog);
      current run state with the PipelineStage component (Queued / Running "Analysing" with
      elapsed time / outcome) and "Cancel" while active; poll GetAgentRun every 2 s while Queued or
      Running (refetchInterval, stop on unmount or terminal), then refetch task, comments, rounds,
      activity and board.
    - Rounds: the open round's questions as a checklist (answered ones ticked, with the answer
      text), an inline answer box per unanswered question (AnswerRefinementQuestion), a note when
      the last answer re-queued the analyst (R8), the proposed score and the rationale; closed
      rounds collapsed with their outcome. Ready round on a task still in Backlog (promotion
      failed): score picker to ConfirmRefinementScore and a "Promote" button (PromoteTask).
    - Agent comments render with the Comment agent variant (violet, sparkle avatar; never
      editable, 3.3). Timeline lines for the new activity types with model, tokens and cost chip.
    - Board: a card with an active analyst run shows the PipelineStage chip "Analysing" (or the
      Agent card variant if Figma uses it for this), and a refreshed board after the run ends;
      Backlog cards promoted by the analyst move to ToDo on the next board refetch (no real-time,
      4.2).
R12 Tests (no new packages).
    - Domain.Tests: new domain fields and rules (rationale, cancellation request, heartbeat,
      TokenBudgetExceeded, stale-run query semantics, AgentRunQueued event).
    - Domain.Impl unit tests with fakes (fake ILlmClient scripted per test, fake context
      provider, fake clock): executor (stale attempt, start committed before the call, handler
      resolution, outcomes -> terminal states, ack paths), helper (InvalidOutput retry x2 with
      error appended, provider retries with backoff via fake clock, usage added per attempt),
      budget (shrink order, escalation), cancellation (queued, running between and during calls),
      sweeper (requeue, interrupt, max attempts), analyst handler (every R7 validation, ready ->
      promotion in the same unit of work, promotion failure, new round, max rounds, dedupe of
      questions, no repo, repo context share, task left Backlog before start), prompt builder
      (sections, delimiters escaped, budgets respected, golden prompt snapshot for a fixed input in
      docs/architecture/agents/analyst.prompt-example.md), API services (pre-check order,
      re-evaluation on last answer, confirm score rules, single active run race -> 409).
    - Deterministic E2E with an LLM stub: a tiny test-only HTTP server (Node built-ins only, in
      web/e2e/fixtures/llm-stub/) that implements the Ollama `/api/chat` and `/api/tags` subset the
      adapter uses and returns scripted JSON chosen by a marker in the task title (e.g. "[stub:
      ask2]" -> two questions, "[stub:ready]" -> ready score 5, "[stub:garbage]" -> invalid JSON
      three times, "[stub:slow]" -> 20 s delay for cancellation); run as a compose service in a
      test-only override file (`docker-compose.e2e.yml`), configured as the Ollama provider
      endpoint by the spec through ConfigureAiProvider. API E2E (web/e2e/api-analyst.spec.ts):
      queue -> questions posted as agent comments with rationale and score -> answer both -> run
      re-queued automatically -> ready -> task in ToDo with the score; garbage -> run Escalated or
      Failed per R3 with three attempts' usage recorded; slow -> cancel -> Cancelled; second queue
      while active -> 409; not Backlog / blocked / no provider / max rounds -> the four 409s in
      order; member without access -> 404 on all eight; confirm score after promotion -> 409;
      activity entries with model and tokens; Worker restart during "[stub:slow]" -> sweeper
      requeues and the run finishes (Attempt 2).
    - UI E2E (web/e2e/analyst-ui.spec.ts) against the stub: ask analyst, see questions, answer in
      the checklist, watch re-evaluation and promotion, cancel a slow run; screenshots 1440x900
      (refinement with open questions, running, ready/promoted, max rounds) to
      docs/orchestration/analyst-agent/screens/.
    - Live evaluation smoke (opt-in, `TASKPILOT_OLLAMA_URL` set, profile `ai`): run the analyst
      once on three seeded sample tasks (vague, medium, clear) with `${OLLAMA_MODEL}` and record in
      status.md per task: outcome, questions, score, tokens, latency, retries — input for goal G6,
      never a pass/fail gate.
    - The whole existing suite stays green with and without profile `ai`.
```

## Lead amendments C1-C20 (phase 1, 03/12/2026)

- **C1 ADRs.** Last ADR is 0112, so the ranges of the prompt hold: WS0 0113-0115, WS1 0116-0118, WS2 0119, WS3 0120, WS4 0121,
  WS5 0122. An unused number stays unused (the index says so).
- **C2 Base.** 3.5b is merged into `main` (PR #15, 5a6052c): `feat/analyst-agent` is created from `main` @ 5a6052c.
- **C3 Escalation kind (settles R4).** `EscalationKind.TokenBudget` and `AgentErrors.TokenBudgetExceeded` already exist: R4 uses
  them; no `TokenBudgetExceeded` kind is added. The pre-call check of the helper is the main guard. Change in `AgentRun.AddUsage` and
  `RecordStage`: when the actual usage of a finished call overruns the budget, the usage IS added (truthful accounting, R5 "usage
  already spent is kept") and the run is escalated with `TokenBudget`; the method still returns `Agents.TokenBudgetExceeded`.
- **C4 Final outcomes of the structured call (settles R3 for runs without stages).** Fixed sanitized reasons in one constants class
  `AgentRunReasons` (Domain.Contracts/Agents/Runs) so tests, docs and the UI agree:
  - invalid output after the initial call + 2 retries -> `Escalate(Blocked, "The model output was invalid after 3 attempts.")`
    (ai-layer.md: final invalid output = Blocked; for an Analyst run there is no stage, so the run escalates directly);
  - `ProviderUnavailable` / `RateLimited` after 2 retries -> `Fail("The AI provider is unavailable.")` / `Fail("The AI provider
    rate limited the run.")`;
  - `ModelNotAvailable` -> `Fail("The configured model is not available.")`; `ContextTooLarge` -> `Fail("The request is too large
    for the model context window.")`; `ProviderNotSupportedYet` / `InvalidRequest` -> `Fail("The AI provider cannot run this
    request.")`;
  - budget does not fit even after shrinking -> `Escalate(TokenBudget, "The run would exceed its token budget.")` (the existing
    domain text);
  - timeout -> `Fail("The run timed out.")`; no provider configured at start -> `Fail("No AI provider is configured.")`;
  - task left Backlog / blocked at start -> `Fail("Task is no longer in Backlog.")` / `Fail("Task is blocked.")` (R7 wording);
  - Pipeline kind -> `Fail("Pipeline arrives with task 3.8.")`; interruption limit -> `"Worker interrupted too many times."` (replaces
    the current `Interrupt` text, R5); DLQ / unexpected exception -> `Fail("The run failed unexpectedly.")`.
  Reasons never contain model output, prompts, exception messages or secrets.
- **C5 Cancellation (R5 wins over the current agents.yaml text).** New `AgentRun.RequestCancellation(UserId by, DateTimeOffset now)`:
  Queued -> `Cancelled` at once (actor = the human); Running -> sets `CancellationRequestedAt` and `CancellationRequestedBy` (status
  stays Running; a second request is an idempotent success); terminal -> `Agents.RunNotActive` (new, 409; replaces
  `Agents.InvalidTransition` in the CancelAgentRun contract). The executor, on seeing the request, calls the existing
  `Cancel(Actor.Human(requestedBy), now)`; usage keeps being added until that point (`AddUsage` is valid while Running). While a
  request is pending the run is still active (QueueAnalystRun answers `Agents.RunAlreadyActive`). The sweeper cancels (never
  re-queues) a stale Running run that carries a cancellation request. CancelAgentRun answers 202 with the run (Cancelled, or Running
  with `cancellationRequestedAt` set) and `Location`.
- **C6 AgentRun shape (WS0).** `Queue(taskId, kind, budget, limits, Actor queuedBy, now)` raises `AgentRunQueued(RunId, TaskItemId,
  Kind, Actor, TokenBudget, OccurredAt)`; `LastHeartbeatAt` (set by `Start` and by `Heartbeat(now)`, Running only); `Model`
  (string?, max 200, set by `AddUsage(usage, model, now)` when given; last model wins) and `PromptTemplate` (string?, max 100, e.g.
  `analyst.v1`, `RecordPromptTemplate(id)` while Running); `CancellationRequestedAt` / `CancellationRequestedBy`. Duration =
  `FinishedAt - StartedAt` (not stored). `IAgentRunRepository.GetStaleAsync(DateTimeOffset queuedBefore, DateTimeOffset
  heartbeatBefore, int max, CancellationToken)`: Queued with `QueuedAt < queuedBefore`, plus Running with `coalesce(LastHeartbeatAt,
  StartedAt) < heartbeatBefore`, oldest first. EF: index `(Status, QueuedAt)`; filtered unique index on `TaskItemId` where Status is
  Queued or Running (the filter literal follows the column's stored representation).
- **C7 RefinementRound shape (WS0, closes R11).** `Create(..., string rationale, AgentRunId producedBy, now)` stores `Rationale`
  (1-2000) and `ProducedByRunId`. `Evaluate(verdict, Score proposedScore, string rationale, AgentRunId evaluatedBy, now)` replaces the
  current overload: it records the analyst's latest proposal (`ProposedScore` updated; Ready -> `ConfirmedScore = proposedScore`),
  `EvaluationRationale` and `EvaluatedByRunId`. `RefinementRoundEvaluated` gains `ProposedScore`, `ConfirmedScore` and the
  question count so the activity handler needs no extra read. New errors: `Refinement.RationaleRequired` (400),
  `Refinement.AlreadyPromoted` (409, now a DomainError so the conventions table and tests own it).
- **C8 Ports and runtime abstractions (WS0 defines, WS1 implements, WS2 consumes).** In `Domain.Impl/Agents/Runtime/Abstractions/`
  (WS0 owns this folder only): `IAgentRunHandler { AgentRunKind Kind; Task<AgentRunOutcome> ExecuteAsync(AgentRunContext, CancellationToken) }`;
  `AgentRunOutcome` (Succeeded / Failed(reason) / Escalated(kind, reason) / Cancelled, factory methods); `AgentRunContext` (the run,
  the task, the project id, the provider config, the bound `IStructuredCallHelper`, the `IPromptBuilder`, the run clock);
  `IPromptBuilder` + `PromptSection` (name, content, token budget, priority/shrink order, `IsUntrusted`) + `PromptTemplateId`;
  `IStructuredCallHelper.CallAsync<T>(AgentRun run, PromptPlan plan, Func<T, string?> validate, CancellationToken)` returning
  `StructuredCallResult<T>` (Success(value) or a terminal outcome per C4); `IPromptTemplateStore` (embedded resources by id).
  The executor commits the run after each attempt's usage (`IUnitOfWork`), so a crash never loses spent tokens.
- **C9 Options.** Domain-side records in `Domain.Contracts/Agents/Runs/AgentRuntimeOptions.cs` (RunTimeout 900 s, Heartbeat 15 s,
  CancellationPoll 2 s, ProviderRetryDelays [2 s, 8 s]) and `AnalystOptions` (Temperature 0.2, MaxOutputTokens 1024,
  MaxQuestionsPerRound 5, MaxRounds 3, RepositoryContextShare 0.4); `AgentRunSweepOptions` (exists) gets defaults Interval 60 s,
  QueuedOlderThan 120 s, HeartbeatTimeout 60 s. Configuration keys `Agents__RunTimeoutSeconds`, `Agents__HeartbeatSeconds`,
  `Agents__Sweep__IntervalSeconds`, `Agents__Sweep__QueuedOlderThanSeconds`, `Agents__Sweep__HeartbeatTimeoutSeconds`,
  `Agents__Analyst__*`; bound and validated in the hosts (WS1 Worker, WS3 Api for `MaxRounds`); compose and `.env.example` by
  the lead.
- **C10 Rounds left (settles R9's second pre-check).** "Rounds left" = an Open round exists, or the task has fewer than
  `MaxRounds` rounds. So round 3, once answered, can still be evaluated; after round 3 is evaluated NeedsAnotherRound the task is at
  `Refinement.MaxRoundsReached`.
- **C11 Open round not fully answered.** QueueAnalystRun on a task whose Open round still has unanswered questions answers 409
  `Refinement.QuestionsUnanswered` (checked right after the rounds-left check). The analyst cannot evaluate such a round (domain
  rule) and would only repeat itself. Order: archived project (`Projects.Archived`) -> provider configured -> rounds left ->
  questions answered -> Backlog and not blocked (`Tasks.InvalidTransition`) -> no active run.
- **C12 Provider not configured is 409.** `Agents.ProviderNotConfigured` is a NotFound DomainError (404) for the admin GET; in
  QueueAnalystRun and the re-evaluation it is answered 409 with the same code (a Conflict copy of the error, same code and text).
- **C13 Race guard.** The unique index violation surfaces from `IUnitOfWork.SaveChangesAsync` as `ConcurrencyErrors.PreconditionFailed`
  (existing EfUnitOfWork mapping of 2601/2627). QueueAnalystRun (and the re-evaluation) map a PreconditionFailed on that save to
  `Agents.RunAlreadyActive`. No change to EfUnitOfWork.
- **C14 Analyst availability on the round list.** `RefinementRoundList` gains `analyst: AnalystAvailability { canQueue: boolean,
  reason: string|null (the error code the queue would answer, pre-check order of C11), activeRunId: uuid|null, roundsUsed,
  maxRounds }` so the UI disables "Ask analyst" with the reason (R11) without an admin-only read. No new operation (66 stays).
- **C15 Answer response.** `AnswerRefinementQuestion` 200 returns `RefinementAnswerResult { round, reevaluationQueued: boolean,
  reevaluationNotQueuedReason: string|null (error code), run: AgentRun|null }` (R8). The answer is saved and committed first; the
  re-evaluation queues in a second unit of work so a failed pre-check never rolls back the answer.
- **C16 Contract fields.** `RefinementRound` gains `rationale`, `evaluationRationale`, `producedByRunId`, `evaluatedByRunId`;
  `AgentRun` gains `model`, `promptTemplate`, `cancellationRequestedAt`, `lastHeartbeatAt`. `ActivityType` gains `AgentRunQueued`
  (value 15, appended). Activity data (`v:1`): AgentRunQueued `{kind, tokenBudget}`; AgentRunStarted `{kind, attempt}`;
  AgentRunFinished `{kind, status, escalationKind?, reason?, tokens:{input,output,total}, durationMs, promptTemplate?}` with
  `Model` / `EstimatedCostUsd` columns; RefinementEvaluated `{roundNumber, outcome, proposedScore, confirmedScore?, questions}`.
- **C17 Agent comments (settles R8 copy).** Preface: `Analyst (round {n}): proposed score {s}. {rationale}`; questions:
  `Question {i}/{m}: {text}`; ready: `Analyst (round {n}): ready for ToDo with score {s}. {rationale}`; max rounds: `Refinement needs
  a human decision: maximum rounds reached.` (WS2 may refine wording with a DECISION; the E2E asserts the prefixes only).
- **C18 Live smoke seed.** The three sample tasks are created by the opt-in live spec through the API (no DemoDataSeeder change).
- **C19 E2E override.** `docker-compose.e2e.yml` is new and separate from 3.5b's `docker-compose.e2e-git.yml`; it adds the
  `llm-stub` service (Node image, the stub folder mounted read-only) on the compose network. The AI provider endpoint is
  `http://llm-stub:11434` set by the spec through ConfigureAiProvider.
- **C20 Agents.** The Codex probe passed (codex-cli 0.161.0, approval `never`, sandbox `danger-full-access`): WS3 (Agents API)
  and the WS5 stub go to Codex with every test listed by name in their briefs; everything else is Claude Code.
