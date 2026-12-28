# Pipeline agent (tasks 3.7 + 3.8)

Contract facts from `docs/orchestration/agent-pipeline/contract.md` (P1-P12, C1-C30), skeleton by 3.7/3.8 WS0, completed by WS2
with the handler, the prompts and one prompt example per stage. ADRs: 0123 (profile, MissingContext), 0124 (stage records, edits,
proposal), 0125 (task memory), 0126 (ports), 0129 (handler, stage flow, resume), 0130 (edit model, validation, diff), 0131
(per-stage side-scope commit), 0140 (tolerant matching, whole-file edits, retry feedback), 0141 (pipeline retry), 0162 (Full profile),
0163 (architect, tester, routing, static line). The analyst (`analyst.md`) is the pattern it copies.

## Purpose

A member hands a ready task (ToDo or Doing) to the AI Agent with an instruction, a working branch
(`AssignTask`, ADR 0040). The Worker runs a bounded pipeline (three stages in Minimal, five in Full) over the task, its memory and a bounded repository
context and produces a reviewable change proposal: the plan, structured edits validated against the clone, and a unified diff to
download. The task moves ToDo -> Doing -> Review on its own. The run itself writes nothing to Git. When the project
allows agents to push, a delivery then pushes the validated edits as one commit and opens a pull request (ADR 0164, [git.md](../git.md));
otherwise a person applies the patch (`git apply`). The agent has no Git tool in either case.

## Profile

`PipelineProfile` on `RunLimits.Profile`, copied into the run at queue time from `Agents__Pipeline__Profile` (C3, C18).

| Profile | Sequence | Reviewer bounce | Status |
|---|---|---|---|
| Minimal (0, default) | Planner -> Implementer -> Reviewer; Reviewer Pass -> `NextStage` null | always back to the Implementer (findings stored) | built in 3.8 |
| Full (1) | Planner -> Architect -> Implementer -> Reviewer -> Tester; Tester Pass -> `NextStage` null | Design / Pattern -> Architect, else Implementer | built in task 9b, off by default (ADR 0162, 0163) |

The handler reads the run's profile, never the option: a run finishes with the profile it was queued with.

```mermaid
flowchart LR
    P[Planner] --> A[Architect]
    A --> I[Implementer]
    I --> R[Reviewer]
    R -->|pass| T[Tester]
    R -->|bounce: design, pattern| A
    R -->|bounce: other, none| I
    T -->|bounce| I
    T -->|pass| D[Proposal]
```

In Full a tester bounce goes to the Implementer, then the Reviewer and the Tester again; it has its own counter (`TestCycles`,
`MaxTestCycles` 3) and the fourth one escalates `TestLoopLimit`. `ReviewCycles` counts the whole run and is not reset by it.

Recording Architect or Tester on a Minimal run answers `Agents.WrongStage`. Loop rule (C2): a bounce while `ReviewCycles <
MaxReviewCycles` (3) increments the counter and goes back to the Implementer; the fourth bounce escalates `ReviewLoopLimit` with
`ReviewCycles == 3` after 9 stage executions (P, I, R x4 with I between). Global cap `MaxStageExecutions` (20) unchanged.

## Stages

| Stage | Template | Output record (catalogue name, golden file) | Wire schema name | Outcomes |
|---|---|---|---|---|
| Planner | `planner.v1` | `PlannerOutput` (`planner-output`) | `PlannerOutput` | Pass, Blocked, MissingContext |
| Architect (Full) | `architect.v1` | `ArchitectOutput` (`architect-output`) | `ArchitectOutput` | Pass |
| Implementer | `implementer.v2`; Full `implementer.v3` | `ImplementerOutput` (`implementer-output`) | `ImplementerOutput` | Pass, Blocked, MissingContext |
| Reviewer | `reviewer.v1`; Full `reviewer.v2` | `ReviewerOutput` (`reviewer-output`) | `ReviewerOutput` | Pass, Bounce, Blocked |
| Tester (Full) | `tester.v1` | `TesterOutput` (`tester-output`) | `TesterOutput` | Pass, Bounce, Blocked |

Golden schemas: `docs/architecture/ai-schemas/<catalogue name>.schema.json`. The adapter passes the record's type name as the JSON
schema name; Ollama's `/api/chat` receives only the schema body in `format`, so a stub tells the stages apart by its properties
(`steps` = planner, `designNotes` = architect, `edits` = implementer, `comments` = reviewer, `testSummary` = tester). Every property is required; nullable ones (`missingContext`,
`search`, `replace`, `content`, a comment's `path`) must be sent as `null`. The outcome enum the model sees is `pass | bounce |
blocked`: a stage asks for context through its `missingContext` text, which the handler records as outcome MissingContext.

## Handler

`PipelineRunHandler` (`Domain.Impl/Agents/Pipeline`, `Kind = Pipeline`), registered by `AddPipelineAgent()` with its embedded
templates (`Prompts/*.md`). `PipelineProgress` derives the plan, the design notes, the last edits and the pending feedback from the
recorded stages. Per execution:

1. Start checks (C23), nothing recorded on failure: project archived, task not ToDo/Doing, blocked, assignee not the agent.
2. Base (C10, C11): unless the run already has one (resume), `IRepositoryFileReader.ResolveBaseAsync(project, task working
   branch)` -> the working branch head when the clone has it, else the default branch head; recorded with the task's working
   branch through the stage recorder (side scope) before the planner call. No synced clone -> Failed `RepositoryNotSynced`.
3. Stages from the run's `NextStage` (Planner for a new run), each: sections -> plan -> structured call (P6 bounds and, for the
   implementer, the `EditSet` rules in the validation callback) -> `RecordStageAsync` (side scope, ADR 0131) -> next stage from
   the recorder's answer. Escalations (MissingContext, Blocked, ReviewLoopLimit, StageLimit) are written by the domain at
   record time; the handler returns the matching outcome.
4. The last Pass (Reviewer in Minimal, Tester in Full) -> `Succeeded(ChangeProposal(plan, "", diff, TestsNotExecuted, editsJson, base, branch))`, no effects: the task
   moves to Review through choreography (P5 row 2). In Full the proposal has the last design notes, and its test summary is the
   line `Static validation by the tester agent. No test was executed.`, a blank line and the tester's text, whatever that text claims.

Cancellation, timeout and host stop arrive through the token (3.6); the handler also checks it between stages. Logs: one
Information line per stage (`Pipeline.StageCompleted`: run id, attempt, stage, cycle, model, tokens in/out, latency, outcome
class) and `Pipeline.StageEnded` when a stage call ends the run; prompts, outputs and the diff only through `IAgentRunLog.Detail`.

## Inputs per stage

All sections are untrusted data, delimited and escaped (`IsUntrusted: true`); prompts and outputs are logged at Debug only. The
builder renders the R3 sections first (task, conversation, repository context, memory), then the others in plan order.

"Full" marks what only a Full run sends; the rest is the same in both profiles.

| Section | Planner | Architect (Full) | Implementer | Reviewer | Tester (Full) | Budget / shrink |
|---|---|---|---|---|---|---|
| `task` (key, title, status, description) | yes | yes | yes | yes | yes | Minimal: cut to the prompt budget; Full: never cut |
| `instruction` (latest hand-over to the agent) | yes | yes | yes | yes | yes | Minimal: cut to the prompt budget; Full: never cut |
| `conversation` (comments, author kind only) | yes | - | - | - | - | prompt budget, shrink 2 (oldest first) |
| `memory` (`ITaskMemoryProvider`, C17) | yes | yes | yes | yes | yes | `MemoryShare` (0.15) of the prompt budget, shrink 3 |
| `repository-context` (`IRepositoryContextProvider`) | query = title + description + instruction | + path hints = files to read + files to change | as architect | as architect | as architect | `RepositoryContextShare` (0.4) of the prompt budget, shrink 1 |
| `plan` (plan, numbered steps, files to read / change) | - | yes | yes | yes | yes | Minimal: cut to the prompt budget; Full: never cut |
| `files` (FULL content of `FilesToChange` at the base, lines numbered `n\| text`, 64 KiB per file, or its status; says whether `replaceFile` is allowed) | - | yes | yes | - | - | never cut (a cut file breaks the edits) |
| `design` (last design notes) | - | - | Full | Full | yes | never cut |
| `previous-design` (the notes the reviewer rejected) | - | after a design / pattern bounce | - | - | - | never cut |
| `diff` (rendered unified diff) | - | the rejected change, after a design / pattern bounce | - | yes | yes | never cut |
| `previous-diff` (the rejected change; never applied, edits are written against the base) | - | - | Full, after any bounce | - | - | never cut |
| `review-feedback` (last reviewer outcome, rationale, comments) | - | after a design / pattern bounce | after a review bounce | - | - | Minimal: prompt budget; Full: never cut |
| `test-feedback` (the tester's bounce) | - | - | Full, after a tester bounce | Full, the first review after a tester bounce | - | never cut |
| `implementer-notes` | - | - | - | yes | yes | Minimal: cut to the prompt budget; Full: never cut |
| `changed-files` (new content, 20 lines around each change, numbered) | - | - | - | yes | yes | prompt budget, shrink 2 |

In Full only `conversation`, `memory`, `repository-context` and `changed-files` can be cut. Everything else is required (C10): the
helper's guard shrinks those four, and when the rest still does not fit the run escalates `TokenBudget` instead of working on a cut
task or plan.

Pending feedback (C4) depends on the recorded stages only. It is the last reviewer or tester stage when it bounced and no implementer
stage followed; an architect stage in between does not clear it. The reviewer gets `test-feedback` when exactly one implementer stage
and no review followed the tester's bounce; after that review it is gone.

Call budget (C22): `remaining * weight / sum(weights of the stages still expected in this loop)`, weights planner 30,
implementer 50, reviewer 20 in Minimal (a loop restarts at the implementer: 50 / 70, then 20 / 20) and planner 20, architect 15,
implementer 40, reviewer 15, tester 10 in Full (15 / 80 after a bounce to the architect, 40 / 65 to the implementer); the prompt budget is `call budget -
MaxOutputTokens` (at least 1). The helper's 3.6 guard still renders within the real remainder, shrinking repository context,
conversation, memory, and escalates `TokenBudget` when even that does not fit.

## Outputs per stage

- `PlannerOutput(Plan 1-6000, Steps 1-12, FilesToRead 0-20, FilesToChange 1-20, MissingContext null | 10-500)`.
- `ImplementerOutput(Edits 1-30 of ProposedEdit(Path, Kind, Search?, Replace?, Content?), Notes 0-2000, MissingContext)`.
- `ArchitectOutput(DesignNotes 1-6000)`. A valid answer is a Pass: the architect cannot bounce, block, ask or add files to change.
- `TesterOutput(Outcome pass | bounce | blocked, TestSummary 1-3000)`. Static validation: the tester reads, nothing is run.
- `ReviewerOutput(Outcome, Findings, Rationale 1-3000, Comments 0-20 of ReviewComment(Path?, Note))`.

With MissingContext set, Steps / FilesToChange / Edits may be empty. Bounds are checked by the handler (WS2), not the records. The
validated output is stored on the stage as camelCase JSON (`StageExecution.Output`) with its template id.

## Edit rules

Validated against the clone at the run's base commit (`EditSet`, pure, ADR 0130, 0140), on the states `IRepositoryFileReader`
returned for the plan's `FilesToChange` (an edit of any other path is refused).

| Kind (wire value) | Needs |
|---|---|
| `modify` | an existing file, `search` matching exactly one place, a non-null `replace` (may be empty) |
| `replaceFile` | an existing file of at most `WholeFileMaxBytes` (8192) at the base, non-empty `content` (the whole new file) |
| `create` | a missing path, non-empty `content` |
| `delete` | an existing path |

Path rules: not empty, at most 400 characters, no control characters, `/` separators, relative, no empty / `.` / `..` segment,
no `.git` segment; reader statuses Excluded / TooLarge / Binary / Invalid refused. The running total of `search + replace +
content` (UTF-8 bytes) is at most `MaxEditBytes` (200 KiB). Edits of one path apply in order on the evolving content; a set whose
net effect is empty is refused.

### Tolerance rules (`modify`)

Tried in order; a step that finds more than one place ends with `SearchAmbiguous`, none finding one ends with `SearchNotFound`.

1. Exact text (overlapping matches count). An LF search of a CRLF file is converted, replacement included.
2. The same after decoding `&lt;`, `&gt;`, `&amp;` (sections reach the model escaped).
3. Whole lines compared without line ends and without leading and trailing whitespace; accepted only when one window of the
   file matches. The original lines of the window are replaced; the replacement is re-indented by the difference between the
   first non-blank search line and the matched file line, and takes the file's line ends.
4. Steps 1-3 again after removing copied line-number prefixes (`12| `) from the search and the replacement, only when every
   non-blank search line has one.

`replaceFile` content takes the file's line ends and final line end; copied line numbers (starting `1| `) and escaped markup of a
file that has raw markup are undone.

### Error feedback

A violation is the structured-call validation message, sent back after the rejected attempt. It is delimited and escaped like
every untrusted section:

```text
<section name="edit-error">
Edit #2 (styles.css): SearchNotFound.
The search text was not found. Copy it from the file, without the line numbers.
Closest lines:
7|   font: 30px Monaco;
8|   color: #333333;
2|   margin: 0;
</section>
```

`Closest lines` (SearchNotFound only) are the 3 file lines most similar to the search (normalized Levenshtein ratio over trimmed
lines, ties by line number). `SearchAmbiguous` and `WholeFileTooLarge` carry one hint line; other rules only the first line. The
first line (`Edit #i (path): rule`) is stored as the run's `FailureDetail` when the attempts are used up (at most 500
characters; a schema violation stores `The output did not match the schema`).

Diff (`UnifiedDiffRenderer`): Git format (`diff --git a/p b/p`, `new file mode 100644` / `deleted file mode 100644`, `--- /dev/null`
for created and `+++ /dev/null` for deleted files), 3 lines of context, `\ No newline at end of file`, line ends kept as they are
(CRLF preserved), `git apply` compatible (checked by a test with a real `git apply` when a git binary exists).

## Limits

`MaxReviewCycles` 3, `MaxTestCycles` 3, `MaxStageExecutions` 20, `MaxAttempts` 3, token budget from `AiProviderConfig.MaxTokensPerRun`; options
(C18): temperature 0.2, output tokens planner 1500 / implementer 4096 / reviewer 1024 / architect 1500 / tester 1024, `MaxFileBytes` 65536, `MaxEditBytes`
204800, `WholeFileMaxBytes` 8192, `ImplementerTimeoutSeconds` 600 (implementer call only; other calls use
`Ai__Ollama__RequestTimeoutSeconds`, 300), `RepositoryContextShare` 0.4; memory share 0.15 (`Agents__Memory__Share`).

## Failure table

Start (before any call):

| Situation | Run | Reason | Task (P5) |
|---|---|---|---|
| Project archived / task not ToDo or Doing / blocked / not assigned to the agent | Failed, nothing recorded | `The project is archived.` / `Task is not in ToDo or Doing.` / `Task is blocked.` / `Task is no longer assigned to the agent.` | unchanged |
| No successfully synced clone, or the base commit is in neither the current nor the previous clone (`ResolveBaseAsync` or a later `ReadAsync` answers RepositoryNotSynced; ADR 0160) | Failed | `The repository is not synced.` | unchanged |

Per stage (any stage unless noted):

| Stage | Situation | Stage recorded | Run | Reason | Task (P5) |
|---|---|---|---|---|---|
| Planner (Minimal) | Valid plan | Pass | Running -> Implementer | - | Doing (row 1 at start) |
| Planner | `missingContext` set (10-500 chars) | MissingContext | Escalated MissingContext | `The agent needs more context from a human.` | back to Backlog, reassigned to the delegating human |
| Planner (Full) | Valid plan | Pass | Running -> Architect | - | Doing (row 1 at start) |
| Architect (Full) | Valid notes | Pass | Running -> Implementer | - | - |
| Implementer | Valid edits | Pass | Running -> Reviewer | - | - |
| Implementer | `missingContext` set | MissingContext | Escalated MissingContext | as above | as above |
| Implementer | Edits break a rule 3 times (the error feedback above each time) | none | Escalated Blocked, `FailureDetail` = `Edit #i (path): rule` | `The model output was invalid after 3 attempts.` | flagged blocked, assignee kept |
| Reviewer (Minimal) | Pass | Pass | Succeeded with the proposal | - | Doing -> Review |
| Reviewer (Full) | Pass | Pass | Running -> Tester | - | - |
| Reviewer | Bounce, cycles < 3 | Bounce (findings) | Running -> Implementer (Full with design or pattern: Architect), `ReviewCycles + 1` | - | - |
| Reviewer | Fourth bounce | Bounce | Escalated ReviewLoopLimit, `ReviewCycles == 3`, 9 stages in Minimal | `The reviewer bounced more than 3 times.` | flagged blocked |
| Reviewer | Blocked | Blocked | Escalated Blocked | `The Reviewer stage was blocked.` | flagged blocked |
| Tester (Full) | Pass | Pass | Succeeded with the proposal | - | Doing -> Review |
| Tester (Full) | Bounce, cycles < 3 | Bounce | Running -> Implementer, `TestCycles + 1` | - | - |
| Tester (Full) | Fourth bounce | Bounce | Escalated TestLoopLimit, `TestCycles == 3` | `The tester bounced more than 3 times.` | flagged blocked |
| Tester (Full) | Blocked | Blocked | Escalated Blocked | `The Tester stage was blocked.` | flagged blocked |
| any | A resumed run needs a recorded output that cannot be read | none | Failed | `The run failed unexpectedly.` | unchanged |
| any | Output breaks the P6 bounds or the schema 3 times | none | Escalated Blocked | `The model output was invalid after 3 attempts.` | flagged blocked |
| any | The call does not fit the remaining budget after shrinking, or the usage overruns it | none | Escalated TokenBudget | `The run would exceed its token budget.` | flagged blocked |
| any | Stage cap (20 executions) used up | the last one | Escalated StageLimit | `The pipeline used all 20 allowed stage executions.` | flagged blocked |
| any | A call runs past its timeout (not retried) | none | Escalated Blocked | `The AI provider did not answer in time.` | flagged blocked |
| any | Provider unavailable / rate limited after 2 retries, model missing, context too large | none | Failed | 3.6 reasons | unchanged |
| any | Human cancels, run timeout | none | Cancelled / Failed `The run timed out.` | - | unchanged |
| any | Worker stops | the stages already recorded stay | Running, resumed at `NextStage` (Attempt + 1) | - | unchanged |

Every terminal Pipeline run adds one `TaskSummary` (P4, C15). In Full it also has the design notes and the tester's text after the
static-validation line, each cut to 600 characters, and the test loops. It has the reason and
the run facts before the long texts and the file list last, so a cut at 4000 characters loses only part of the long texts.

## Prompt examples

Generated from the real builder and templates for task TP-12 ("Update the README greeting", instruction "Change the README
greeting to Hello TaskPilot!", README = `Hello World!`; status Doing because row 1 moved the task at run start). The system prompt is the stage template plus the fixed data sentence;
below is the user message.

Planner:

```text
<section name="task">
Key: TP-12
Title: Update the README greeting
Status: Doing
Description:
The README should greet TaskPilot users.
</section>

<section name="conversation">
No comments yet.
</section>

<section name="repository-context">
Commit: 1111111111111111111111111111111111111111
Branch: main

--- file: README ---
Hello World!
--- end ---
</section>

<section name="memory">
Latest hand-over (2026-12-03 09:00 UTC): human -&gt; agent on tp-12-readme. Instruction: Change the README greeting to Hello TaskPilot!
</section>

<section name="instruction">
Change the README greeting to Hello TaskPilot!
</section>
```

Answer: `{"plan":"Replace the greeting in the README.","steps":["Change the greeting line of README."],"filesToRead":[],"filesToChange":["README"],"missingContext":null}`

Implementer (second attempt, after a bounce; task, repository context, memory and instruction as above):

```text
<section name="plan">
Plan:
Replace the greeting in the README.

Steps:
1. Change the greeting line of README.

Files to read: (none)
Files to change: README
</section>

<section name="files">
File: README
Status: present (modify, replaceFile or delete it)
----- begin README -----
1| Hello World!
----- end README -----
</section>

<section name="review-feedback">
Reviewer outcome: bounce
Rationale: One detail is missing.
Comments:
- README: Keep the exclamation mark.
</section>
```

Answer: `{"edits":[{"path":"README","kind":"modify","search":"Hello World!","replace":"Hello TaskPilot!","content":null}],"notes":"Changed the greeting.","missingContext":null}`

Reviewer (task, repository context, memory, instruction and plan as above):

```text
<section name="diff">
diff --git a/README b/README
--- a/README
+++ b/README
@@ -1 +1 @@
-Hello World!
+Hello TaskPilot!

</section>

<section name="implementer-notes">
Changed the greeting.
</section>

<section name="changed-files">
File: README (modified)
    1| Hello TaskPilot!
</section>
```

Answer: `{"outcome":"pass","findings":[],"rationale":"The diff does what the task asks.","comments":[]}`

### Full profile

Same task; repository context, memory, instruction and plan as above.

Architect after a design bounce (in the first cycle the prompt ends after `files`):

```text
<section name="files">
File: README
Status: present (modify, replaceFile or delete it)
----- begin README -----
1| Hello World!
----- end README -----
</section>

<section name="previous-design">
README: replace the greeting on line 1. Keep it a single line and do not add other text.
</section>

<section name="diff">
diff --git a/README b/README
--- a/README
+++ b/README
@@ -1 +1 @@
-Hello World!
+Hello TaskPilot

</section>

<section name="review-feedback">
Reviewer outcome: bounce
Rationale: The notes do not say that the punctuation stays.
Comments:
- README: Keep the exclamation mark.
</section>
```

Answer: `{"designNotes":"README: replace the greeting on line 1 and keep its exclamation mark. Do not add other text."}`

Tester:

```text
<section name="design">
README: replace the greeting on line 1 and keep its exclamation mark. Do not add other text.
</section>

<section name="diff">
diff --git a/README b/README
--- a/README
+++ b/README
@@ -1 +1 @@
-Hello World!
+Hello TaskPilot!

</section>

<section name="implementer-notes">
Changed the greeting.
</section>

<section name="changed-files">
File: README (modified)
    1| Hello TaskPilot!
</section>
```

Answer: `{"outcome":"pass","testSummary":"Read README: the greeting names TaskPilot."}`

## Retry (F4, ADR 0141)

`POST agent-runs/{runId}/retry` (`RetryAgentRunService`) on the latest run of a task assigned to the agent, when it is a Pipeline
run that Failed, was Escalated or Cancelled. Pre-checks in order: 404, instruction over 4000 characters, `Projects.Archived`,
`Agents.RunNotRetryable`, `Tasks.AgentNotAssigned`, `Agents.ProviderNotConfigured`, `Projects.RepositoryNotSynced`,
`Tasks.InvalidTransition` (not ToDo / Doing / Review), `Tasks.Blocked` (block set by a human), `Agents.RunAlreadyActive`. One unit
of work: clear the agent's block, add the human summary `Retry instruction: ...` (outcome Partial), queue a fresh run (`Trigger =
Retry`, `RetryOf`); published after commit. When it starts on a task in Review, `ReturnToDoingOnRetry` moves it to Doing (ToDo is
started by row 1). Activity: `AgentRunRetried`.

## Resume

Each stage and the base are committed in a side scope as they happen (`IAgentRunStageRecorder`, implemented by `AgentRunSession`,
ADR 0131). On `Attempt > 1` the handler continues at `NextStage` from the recorded outputs (C8): the plan is the last Planner
output; before the Reviewer (or the proposal after a recorded Pass) the last edits are re-read, re-validated and re-rendered
against the run's `BaseCommit` (never resolved again); before the Implementer after a bounce the last Reviewer output is the
feedback. Nothing recorded runs again; edits that no longer validate fail the run with `The run failed unexpectedly.`

A Full run also needs its design notes, the tester's text for the proposal, and the previous design, edits and feedback after a
bounce. `PipelineProgress` is the same function of the recorded stages for a fresh and a resumed run, so the remaining prompts are byte
for byte the same (`FullResumeAfterEachRecordedStageMatchesAnUninterruptedRun`). An output it needs and cannot read fails the run.
