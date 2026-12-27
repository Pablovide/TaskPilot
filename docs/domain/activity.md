# Activity entry data schema (v1)

**Binding for WS1 (handlers write exactly this) and WS3 (`web/src/lib/activity.ts` parses exactly this).** A change needs a request to
the lead, who updates this file, the handlers and the parser together. Decision record: [ADR 0088](../adr/0088-activity-data-schema-v1.md).

## Purpose

An `ActivityEntry` (R12, append-only) is one line of a task's timeline. Its columns say who (`Actor`), when (`OccurredAt`), what kind
(`Type`) and, for agents, the cost (`TokenUsage`). The `Data` column (`text`, so any size here fits; entries stay well under
1 KB) holds the details of that line as compact JSON text. The API exposes it unchanged as the string `ActivityEntry.data`
(`docs/api/modules/tasks.yaml`): clients parse it per `type`.

The entry is written by one in-process handler per domain event, in the same transaction as the change (ADR 0086). It records what
happened and links to things by id; it is not a copy of the content.

## Serializer rules

- A JSON **object** serialized with `System.Text.Json` (source generation or one shared `JsonSerializerOptions`): **camelCase** property
  names, **no indentation**, no trailing whitespace, UTF-8 text as a normal .NET string (non-ASCII characters may be written as is or
  escaped; clients parse JSON, they never compare text).
- The first property is always **`v`**, the integer schema version, `1` today. A reader that sees another `v` renders the generic line.
- **Optional fields are omitted when absent** (never written as `null`). Fields listed with `?` below are optional.
- Ids are Guid strings in lowercase "D" format (`3f2b8c1e-5a47-4c0e-9d1a-0b6e2f7a9c10`). Enums are written by **name** as strings
  (`"ToDo"`, `"Blocks"`), never as integers. Numbers are plain integers.
- **Never stored:** comment bodies, task descriptions, task titles, block reasons, file contents, instructions or context notes of a
  reassignment, passwords, tokens, secrets. Allowed: ids, status names, the score, the file name, the file size, the link type, the
  task key (`TP-n`), a user display name (see `ref` below), and field names.
- Readers must **ignore unknown properties** and render a **generic line** for an unknown `type` or `v` (never crash). Writers only
  add optional properties inside `v: 1`; a removal or a meaning change bumps `v`.
- The actor of the entry is the actor of the event (`By`, `ChangedBy`, `Author`, `Editor`). `TokenUsage` stays null for human actions.

## Shared shapes

| Shape | Fields | Notes |
|---|---|---|
| `ref` (an actor) | `kind` (`"Human"` or `"Agent"`), `id?` (user id, humans only), `name?` (display name at the time of the event) | DECISION: a short display-name **snapshot** is stored for humans (`name`), because the timeline sentence "assigned to Ada" must not need one extra request per entry, and a display name is not sensitive. It is the name at the time of the event and is never updated. The agent has no `id` and no `name` (clients show the "AI Agent" label). `name` is omitted when the lookup fails; a handler never fails because of it. |
| status name | `"Backlog"`, `"ToDo"`, `"Doing"`, `"Review"`, `"Done"` | The `TaskStatus` names. |
| link type | `"RelatesTo"`, `"Blocks"`, `"DependsOn"` | The `LinkType` names. |

## Types

One row per `ActivityType`. The integer is the stored value (`ActivityType` enum, asserted by a test). The example is the exact JSON
text of `data`.

| # | Type | Written for event | Fields (`v: 1`) | Example `data` |
|---|---|---|---|---|
| 0 | `TaskCreated` | `TaskCreated` | `key` (string, `<ProjectKey>-<Number>`) | `{"v":1,"key":"TP-42"}` |
| 1 | `StatusChanged` | `TaskStatusChanged` | `from` (status name), `to` (status name), `score?` (integer 1..N, present only when the move set the score: manual or refined promotion Backlog to ToDo) | `{"v":1,"from":"Backlog","to":"ToDo","score":5}` |
| 2 | `Assigned` | `TaskAssigned` (first assignment) | `assignee` (`ref`) | `{"v":1,"assignee":{"kind":"Human","id":"3f2b8c1e-5a47-4c0e-9d1a-0b6e2f7a9c10","name":"Priya Nair"}}` |
| 3 | `Reassigned` | `TaskReassigned` | `from` (`ref`), `to` (`ref`) | `{"v":1,"from":{"kind":"Human","id":"3f2b8c1e-5a47-4c0e-9d1a-0b6e2f7a9c10","name":"Priya Nair"},"to":{"kind":"Agent"}}` |
| 4 | `Blocked` | `TaskBlocked` | none | `{"v":1}` |
| 5 | `Unblocked` | `TaskUnblocked` | none | `{"v":1}` |
| 6 | `CommentAdded` | `CommentAdded` | `commentId` (id), `replyTo?` (id of the parent comment) | `{"v":1,"commentId":"6a2d8f30-5e19-4b7c-9d04-e1c3a5b7f299"}` |
| 7 | `RefinementEvaluated` | `RefinementRoundEvaluated` (3.6) | `roundNumber`, `outcome` (`"Ready"` or `"NeedsAnotherRound"`), `proposedScore`, `confirmedScore?` (Ready only), `questions` (count of the round's questions), `promotion?` (`"Failed"` when the automatic promotion to ToDo failed, R8), `error?` (its domain error code, e.g. `Tasks.Blocked`, `Tasks.InvalidTransition`) | `{"v":1,"roundNumber":1,"outcome":"Ready","proposedScore":5,"confirmedScore":5,"questions":0,"promotion":"Failed","error":"Tasks.Blocked"}` |
| 8 | `AgentRunStarted` | `AgentRunStatusChanged` into `Running` (3.6) | `kind` (`"Analyst"` or `"Pipeline"`), `attempt` (integer, the run's attempt after the start; a restart after an interruption writes a new entry) | `{"v":1,"kind":"Analyst","attempt":1}` |
| 9 | `AgentRunFinished` | `AgentRunStatusChanged` into `Succeeded`, `Failed`, `Escalated` or `Cancelled` (3.6) | `kind`, `status` (`"Succeeded"`, `"Failed"`, `"Escalated"`, `"Cancelled"`), `escalationKind?` (the `EscalationKind` name, Escalated only), `reason?` (the run's sanitized reason, Failed and Escalated only), `tokens` (`{input, output, total}`, the run totals), `durationMs` (integer, `FinishedAt - StartedAt`, the last attempt only: a run re-executed after an interruption reports the duration of its final attempt; 0 for a run cancelled while Queued), `promptTemplate?` (for example `"analyst.v1"`); Pipeline runs only (3.7, C14): `profile` (`PipelineProfile` name), `reviewCycles` (integer, review loops used), `testCycles?` (integer, test loops used; Full profile only), `followUp?` (`"not-applied:<error code>"` when a choreography follow-up did not apply, P5) | `{"v":1,"kind":"Analyst","status":"Escalated","escalationKind":"Blocked","reason":"The model output was invalid after 3 attempts.","tokens":{"input":3600,"output":900,"total":4500},"durationMs":42500,"promptTemplate":"analyst.v1"}` |
| 10 | `DetailsEdited` | `TaskDetailsEdited` | `fields` (array of the changed field names, in this order, at least one: `"title"`, `"description"`) | `{"v":1,"fields":["title","description"]}` |
| 11 | `CommentEdited` | `CommentEdited` | `commentId` (id) | `{"v":1,"commentId":"6a2d8f30-5e19-4b7c-9d04-e1c3a5b7f299"}` |
| 12 | `AttachmentAdded` | `AttachmentAdded` | `attachmentId` (id), `fileName` (string, the sanitised display name as stored on the attachment, at most 255 chars), `sizeBytes` (integer) | `{"v":1,"attachmentId":"1b4d7e92-0a68-4c3f-8e5b-d2f9a1c6b377","fileName":"design.pdf","sizeBytes":245760}` |
| 13 | `LinkAdded` | `TaskLinkAdded` | `linkId` (id), `targetTaskId` (id), `targetKey?` (`<ProjectKey>-<Number>` of the target, omitted when it cannot be resolved), `linkType` (link type) | `{"v":1,"linkId":"0c9f2e41-8d37-4b5a-a6e0-3f1b7d9c5a44","targetTaskId":"7d1c4a90-2b6e-4f35-9a18-c0e5b3d2f711","targetKey":"TP-43","linkType":"Blocks"}` |
| 14 | `LinkRemoved` | `TaskLinkRemoved` | same as `LinkAdded` | `{"v":1,"linkId":"0c9f2e41-8d37-4b5a-a6e0-3f1b7d9c5a44","targetTaskId":"7d1c4a90-2b6e-4f35-9a18-c0e5b3d2f711","targetKey":"TP-43","linkType":"Blocks"}` |
| 15 | `AgentRunQueued` | `AgentRunQueued` (3.6, closes G1) | `kind`, `tokenBudget` (integer, the budget copied from the provider configuration) | `{"v":1,"kind":"Analyst","tokenBudget":20000}` |
| 16 | `AgentStageCompleted` | `AgentStageRecorded` (3.7, C14) | `runId` (id), `stage` (`PipelineStage` name), `cycle` (integer, the review loop), `outcome` (`StageOutcome` name), `findings` (array of `ReviewFindingKinds` names, empty when none), `tokens` (`{input, output, total}`, the stage's own usage), `promptTemplate?` | `{"v":1,"runId":"5c7e1a2b-9d34-4f60-8b1e-2a3c4d5e6f70","stage":"Reviewer","cycle":1,"outcome":"Bounce","findings":["Other"],"tokens":{"input":100,"output":20,"total":120},"promptTemplate":"reviewer.v1"}` |
| 17 | `AgentHandover` | Pipeline `AgentRunQueued` of a hand-over (3.7, C14) | `runId` (id), `from` (`ref`, the human), `to` (`ref`, the agent), `instruction` (one line, at most 140 characters, `…` when cut), `branch?` | `{"v":1,"runId":"5c7e1a2b-9d34-4f60-8b1e-2a3c4d5e6f70","from":{"kind":"Human","id":"3f2b8c1e-5a47-4c0e-9d1a-0b6e2f7a9c10","name":"Priya Nair"},"to":{"kind":"Agent"},"instruction":"Fix the greeting in README.","branch":"tp-42-greeting"}` |
| 18 | `SummaryAdded` | `TaskSummaryAdded` (3.7, C14) | `summaryId` (id), `outcome` (`SummaryOutcome` name), `authorKind` (`"Human"` or `"Agent"`), `runId?` (the run of a run summary) | `{"v":1,"summaryId":"8e1f3a5c-7b29-4d60-a1c3-e5f7091b2d34","outcome":"Completed","authorKind":"Agent","runId":"5c7e1a2b-9d34-4f60-8b1e-2a3c4d5e6f70"}` |
| 19 | `AttachmentRemoved` | `AttachmentRemoved` (ADR 0136) | `attachmentId` (id), `fileName` (string, as stored on the removed attachment) | `{"v":1,"attachmentId":"1b4d7e92-0a68-4c3f-8e5b-d2f9a1c6b377","fileName":"design.pdf"}` |
| 20 | `AgentRunRetried` | `AgentRunQueued` with `Trigger = Retry` (ADR 0138); replaces `AgentRunQueued` / `AgentHandover` for that run; actor = the human | `runId` (id), `kind` (`"Analyst"` or `"Pipeline"`), `previousRunId?` (the retried run) | `{"v":1,"runId":"5c7e1a2b-9d34-4f60-8b1e-2a3c4d5e6f70","kind":"Pipeline","previousRunId":"0e1f2a3b-4c5d-4e6f-8a7b-9c0d1e2f3a4b"}` |
| 21 | `Unassigned` | `TaskUnassigned` (ADR 0158); actor = who moved the task, the agent for the analyst's promotion | `from` (`ref`, the former assignee), `reason` (`"MovedToBacklog"` or `"MovedToToDo"`) | `{"v":1,"from":{"kind":"Human","id":"3f2b8c1e-5a47-4c0e-9d1a-0b6e2f7a9c10","name":"Priya Nair"},"reason":"MovedToToDo"}` |
| 22 | `RepositorySyncRequested` | `TaskStatusChanged` into Done in a project with a repository link (ADR 0160); written by `QueueRepositorySyncOnTaskDone` | `coalesced` (boolean, true when a pending sync already covered the request, so no new one was queued) | `{"v":1,"coalesced":false}` |
| 23 | `AgentChangesDelivered` | `AgentDeliveryStatusChanged` into Delivered (ADR 0168); actor = the agent | `runId` (id), `branch` (the working branch), `commit` (first 7 characters of the commit id), `pullRequestNumber?` (integer), `pullRequestUrl?` (https only); both are absent on a host without pull request support | `{"v":1,"runId":"5c7e1a2b-9d34-4f60-8b1e-2a3c4d5e6f70","branch":"tp-42-greeting","commit":"9fceb02","pullRequestNumber":12,"pullRequestUrl":"https://github.com/org/repo/pull/12"}` |
| 24 | `AgentDeliveryFailed` | `AgentDeliveryStatusChanged` with a failure code (ADR 0168); actor = the agent | `runId` (id), `status` (`"Failed"`, `"Conflict"`, or `"Pushed"` when only the pull request failed), `failureCode` (`AgentDeliveryFailure` name) | `{"v":1,"runId":"5c7e1a2b-9d34-4f60-8b1e-2a3c4d5e6f70","status":"Conflict","failureCode":"BranchMoved"}` |

Decisions behind the rows:

- **`Blocked` stores no reason.** The block reason is free text written by a person and can hold anything (names, secrets pasted by
  mistake), so it counts as sensitive free text. The task already shows the current reason (`blocked.text`); the timeline line is
  "blocked the task". Rejected: storing the first N characters (still free text).
- **`StatusChanged` carries the score** only when the move set it (`PromoteManually`, `PromoteToToDo`), so the line "set score 5 and
  moved to ToDo" needs no second entry.
- **`Assigned` exists only for the first assignment** (`TaskAssigned`); later changes are `Reassigned`.
- **`DetailsEdited` names fields, not values**: the old and new text are not stored.
- **One entry per final state of a delivery attempt.** The creation, the push itself, an automatic new attempt and a manual retry write
  nothing. A failure is stored as its code; readers have the texts.
- **Titles are not stored.** The `LinkAdded` and `AttachmentAdded` lines show a key and a file name, which are short labels the
  attachments and links sections show anyway.
- **Comment entries link to the comment by id** (`commentId`) so the UI can scroll to it; the body is never copied.
- Agent types 8, 9 and 15 are written by 3.6 (WS1 handlers, ADR 0116); type 7 (`RefinementEvaluated`) is the analyst's (WS2,
  `{roundNumber, outcome, proposedScore, confirmedScore?, questions, promotion?, error?}`, C16). `promotion: "Failed"` and `error`
  (the domain error code, e.g. `Tasks.Blocked`) are present only when the analyst's automatic promotion of a Ready round failed;
  that failure is carried by this one entry, never by a second one (3.6 review 1 R1-15).

- **Pipeline entries (3.7, C14, ADR 0127/0128).** A hand-over from a human to the agent writes ONE entry, `AgentHandover`
  (actor: the human who handed over; time: the reassignment), never also `Reassigned`; agent -> human and human -> human stay
  `Reassigned`. DECISION: the source is the Pipeline `AgentRunQueued` of the hand-over's unit of work (it carries the run id; the
  new run is not yet visible to a query) and the task's last reassignment. The `instruction` excerpt is the one piece of free text
  an entry carries, because the contract asks for it. `AgentStageCompleted` has actor the agent and fills `TokenUsage` (the stage's
  usage) and `Model` (the run's last model) but not `EstimatedCostUsd` (DECISION: the run's cost is on `AgentRunFinished`; a
  per-stage cost would be counted twice). `SummaryAdded` has the summary's author as actor; the summary body is never copied.

## Agent-run entries (task 3.6, C16)

- **Actors.** `AgentRunQueued`: the human who asked for the run (QueueAnalystRun, or the answer that triggered the re-evaluation).
  `AgentRunStarted`: the agent. `AgentRunFinished`: the agent, or the human who cancelled (the event's actor).
- **Columns.** Only `AgentRunFinished` fills `TokenUsage` (the run total), `Model` (the run's last model; null when no call was
  made) and `EstimatedCostUsd`. `AgentRunQueued` and `AgentRunStarted` leave all three null.
- **Cost.** When the provider reported a cost for the run (`AgentRuns.ReportedCostUsd`, summed over its calls, failed attempts
  included; the Claude Code CLI does), `EstimatedCostUsd` is that figure (ADR 0147). Otherwise it comes from `ILlmPricing` with
  the configured provider kind: always 0 for Ollama, null when no provider is configured or the price of the model is unknown.
  The CLI figure is its own client-side estimate; with a subscription token it is not an invoice.
- **Reason.** `reason` is the run's `FailureReason`, which is always one of the fixed sanitized texts of `AgentRunReasons` (C4) or
  a fixed pipeline text; it never contains model output, prompts, exception messages or secrets.
- DECISION: an interruption (Running back to Queued, by the sweeper or a redelivery) writes no entry; the following start writes
  `AgentRunStarted` with the new attempt. Rejected: a fourth type for "interrupted" (no contract row, the attempt number tells it).
- DECISION: the cost uses the provider kind configured when the run finishes (there is one installation-wide configuration).

## Goal G6: per-run evaluation query

Each `AgentRuns` row stores the totals (R6), so the evaluation of goal G6 (tokens, duration, model and outcome per run) needs no
activity parsing. Enum columns are stored as numbers: `Kind` 0 Analyst, 1 Pipeline; `Status` 0 Queued, 1 Running, 2 Succeeded,
3 Failed, 4 Escalated, 5 Cancelled; `EscalationKind` 0 MissingContext, 1 Blocked, 2 ReviewLoopLimit, 3 TestLoopLimit,
4 StageLimit, 5 TokenBudget.

Duration caveat (3.6 review 1 R1-09, accepted): `StartedAt` is the start of the **last attempt** (`Start` overwrites it after an
`Interrupt`), so `FinishedAt - StartedAt` and the `durationMs` of `AgentRunFinished` cover only that attempt; a run recovered
after a Worker restart under-reports its wall time. `FinishedAt - QueuedAt` gives an upper bound that includes queue time. No
column is added for the first start.

```sql
-- One row per finished agent run: tokens, duration, model, outcome (goal G6).
SELECT
    r."Id"                                          AS "RunId",
    p."Key" || '-' || CAST(t."Number" AS varchar(10)) AS "TaskKey",
    CASE r."Kind" WHEN 0 THEN 'Analyst' WHEN 1 THEN 'Pipeline' END AS "Kind",
    CASE r."Status" WHEN 2 THEN 'Succeeded' WHEN 3 THEN 'Failed' WHEN 4 THEN 'Escalated' WHEN 5 THEN 'Cancelled' END AS "Outcome",
    CASE r."EscalationKind" WHEN 0 THEN 'MissingContext' WHEN 1 THEN 'Blocked' WHEN 2 THEN 'ReviewLoopLimit'
        WHEN 3 THEN 'TestLoopLimit' WHEN 4 THEN 'StageLimit' WHEN 5 THEN 'TokenBudget' END AS "EscalationKind",
    r."FailureReason"                               AS "Reason",
    r."Model",
    r."PromptTemplate",
    r."Attempt",
    r."TokensIn",
    r."TokensOut",
    r."TokensIn" + r."TokensOut"                    AS "TokensTotal",
    r."TokenBudget",
    EXTRACT(EPOCH FROM (r."FinishedAt" - r."StartedAt")) * 1000 AS "DurationMs",   -- NULL when cancelled before it started
    r."QueuedAt",
    r."StartedAt",
    r."FinishedAt"
FROM agents."AgentRuns" AS r
JOIN tasks."TaskItems" AS t ON t."Id" = r."TaskItemId"
JOIN projects."Projects" AS p ON p."Id" = t."ProjectId"
WHERE r."Status" IN (2, 3, 4, 5)
ORDER BY r."FinishedAt" DESC;

-- Aggregate per model and outcome (median latency needs percentile_cont over the same rows).
SELECT r."Model", r."Status", COUNT(*) AS "Runs",
       AVG(CAST(r."TokensIn" + r."TokensOut" AS float)) AS "AvgTokens",
       AVG(EXTRACT(EPOCH FROM (r."FinishedAt" - r."StartedAt")) * 1000) AS "AvgDurationMs"
FROM agents."AgentRuns" AS r
WHERE r."Status" IN (2, 3, 4, 5) AND r."StartedAt" IS NOT NULL
GROUP BY r."Model", r."Status";
```

The estimated cost per run is on the `AgentRunFinished` entry (`[tasks].[ActivityEntries]`, `Type = 9`, column
`EstimatedCostUsd`). The entry stores the task, not the run, so join on `e.[TaskItemId] = r.[TaskItemId] AND e.[OccurredAt] =
r.[FinishedAt] AND e.[Type] = 9` (one finish per run instant; the event time is the finish time).

## Goal G6: per-stage evaluation query (3.7)

Each recorded stage is a row of `[agents].[StageExecutions]` (C6), so tokens, outcome and findings per stage need no activity
parsing. Enum columns are numbers: `Stage` 0 Planner, 1 Architect, 2 Implementer, 3 Reviewer, 4 Tester; `Outcome` 0 Pass, 1 Bounce,
2 Blocked, 3 MissingContext; `Findings` is a flags value. The stage output (`Output`) is model data and stays out of the query.

```sql
-- One row per recorded pipeline stage: run, stage, cycle, outcome, tokens (goal G6).
SELECT
    s."AgentRunId"                                  AS "RunId",
    p."Key" || '-' || CAST(t."Number" AS varchar(10)) AS "TaskKey",
    CASE s."Stage" WHEN 0 THEN 'Planner' WHEN 1 THEN 'Architect' WHEN 2 THEN 'Implementer' WHEN 3 THEN 'Reviewer'
        WHEN 4 THEN 'Tester' END AS "Stage",
    s."Cycle",
    CASE s."Outcome" WHEN 0 THEN 'Pass' WHEN 1 THEN 'Bounce' WHEN 2 THEN 'Blocked' WHEN 3 THEN 'MissingContext' END AS "Outcome",
    s."Findings",
    s."PromptTemplate",
    s."TokensIn",
    s."TokensOut",
    s."TokensIn" + s."TokensOut"                    AS "TokensTotal",
    r."Model",
    s."At"
FROM agents."StageExecutions" AS s
JOIN agents."AgentRuns" AS r ON r."Id" = s."AgentRunId"
JOIN tasks."TaskItems" AS t ON t."Id" = r."TaskItemId"
JOIN projects."Projects" AS p ON p."Id" = t."ProjectId"
ORDER BY s."AgentRunId", s."At";

-- Aggregate per stage and outcome.
SELECT s."Stage", s."Outcome", COUNT(*) AS "Stages", AVG(CAST(s."TokensIn" + s."TokensOut" AS float)) AS "AvgTokens"
FROM agents."StageExecutions" AS s
GROUP BY s."Stage", s."Outcome";
```

## Ordering and paging

`ListTaskActivity` returns newest first by `OccurredAt`, ties broken by `Type` and then `Id`, both descending, cursor-paginated. Handlers use the event's
`OccurredAt` as the entry time. Entries that share an instant are ordered by `Type`, the higher number as the newer one, and then by
`Id`, a random Guid (ADR 0161). A move writes `StatusChanged` and then `Unassigned` or `RepositorySyncRequested` at one instant, so
those lines always follow their move. Two entries of the same type and instant still have no defined order.
