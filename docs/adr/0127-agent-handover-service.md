# ADR 0127 - Agent hand-over service: pre-check order, first assignment, agent -> human refusal

- Status: Accepted (amended by 0137: the context note checks of the 400 steps and the "First assignment" placeholder note are removed; amended by [0160](0160-every-move-to-done-queues-a-repository-sync.md): the repository check accepts any earlier successful sync; see [0158](0158-a-move-into-backlog-or-todo-unassigns-the-task.md) for the hand-back of row 4; amended by [0168](0168-agent-delivery-lifecycle-and-recovery.md): with agent push on, the default branch is refused as working branch and a hand-over waits for the delivery and its sync)
- Date: 2026-12-04
- Implements: P3, P5, C12, C13, C16, C20 of tasks 3.7 + 3.8
- Relates to: [0040](0040-assignee-resource-and-agent-handover.md), [0044](0044-run-cancellation-and-single-active-run.md),
  [0119](0119-analyst-handler.md), [0126](0126-ports-for-the-pipeline-and-the-hand-over.md)

## Context

`AssignTask` answered 501 for every path that involved the agent. Handing a task to the agent must reassign it and queue a
Pipeline run atomically, refuse early when the run could not work (no provider, unsynced repository, wrong column, blocked, a run
already active), and come back to a human without silently killing a running agent. The Tasks module may not reference Agents,
so it reaches the service through the `IAgentAssignment` port (ADR 0126). The 3.4 choreography table left three gaps open: G2
(agent -> human with an active run), G4 (first assignment to the agent queues nothing) and G7 (hand-over from Backlog or Review).

## Decision

- `AgentHandoverService` (`Domain.Impl/Agents/Handover`) implements `IAgentAssignment`. `TaskCommands.AssignAsync` delegates when
  the new assignee is the agent or the current assignee is the agent; human -> human keeps the 3.4 code path.
- **Hand-over order** (C13): 404 (project access) -> 412 (`If-Match`) -> 400 (`Tasks.InstructionRequired`,
  `Tasks.ContextNoteRequired`, branch syntax) -> 409 in P3 order (`Projects.Archived`, `Agents.ProviderNotConfigured`,
  `Projects.RepositoryNotSynced` read from the project's repository link: one sync has succeeded (until ADR 0160: the last sync),
  `Tasks.AgentHandoverNotAllowed` unless ToDo or Doing, `Tasks.Blocked`, `Agents.RunAlreadyActive`) -> domain. A request failing
  several checks answers the first.
- **One unit of work**: `Reassign(Agent, caller, note, instruction, branch)` and `AgentRun.Queue(Pipeline,
  provider.MaxTokensPerRun, RunLimits(profile: PipelineOptions.Profile), caller)`, saved with the task's expected version; then
  `RunAgentRun` is published after commit through `IAgentRunDispatcher` with a 10 s bound, as `AnalystRunQueuer` does (a failed
  publish is a Warning; the 3.6 sweeper re-publishes the Queued run). The answer is 202 with the run and `Location` of GetAgentRun.
- **Race**: the filtered unique index on the active run (ADR 0044) and the row version both surface as `PreconditionFailed`.
  After discarding the attempt, an active run in the store means a concurrent hand-over won (409 `Agents.RunAlreadyActive`);
  otherwise it was the version (412).
- **First assignment** (G4): `Assign(caller)` then `Reassign(Agent)` in the same unit of work, the context note defaulting to
  "First assignment" (removed by ADR 0137: no note is written). The timeline shows `Assigned` then `AgentHandover`; the pre-checks and the run are those of any hand-over.
  No handler on `TaskAssigned`.
- **Agent -> human** (G2): 404 -> 412 -> 400 (`Tasks.AssigneeNotAccessible`, `Tasks.ContextNoteRequired`, branch) ->
  `Projects.Archived` -> `Tasks.AgentRunActive` while a Queued or Running run exists -> `Reassign`. A run is never cancelled
  implicitly; the human cancels it first. Answer 200.
- **Wrong column** (G7): from Backlog, Review or Done the hand-over is refused (`Tasks.AgentHandoverNotAllowed`), so the
  `StartTaskOnRunStarted` follow-up always finds ToDo or Doing.
- **Choreography** (P5, C16, `Domain.Impl/Agents/Choreography`): rows 1 (`StartTaskOnRunStarted`), 2
  (`SendTaskToReviewOnRunSucceeded`), 4 (`HandBackTaskOnMissingContext`: Backlog, reassigned to the human who handed over, the
  planner's question in the note; the escalation keeps the assignee so that `Reassign` can move it, ADR 0158), 5 (`FlagTaskBlockedOnRunEscalated`) and 6 (`CancelRunOnTaskBlocked`, human blocks only, via
  `RequestCancellation`). Pipeline runs only; idempotent; a business failure is a Warning plus a `followUp` on the run's
  `AgentRunFinished` entry, never a rollback. The follow-up travels through the scoped `PipelineFollowUps`; the dispatcher runs
  handlers in full type-name order, so the choreography handlers run before `Tasks.Activity`.

## Consequences

- AssignTask answers 202 (run queued) or 200 (task); the 501 branch is gone.
- Module convention: `Agents.Handover` may read `Tasks` and `Projects`; `Agents.Choreography` may read `Tasks`.
- Alternatives rejected: a `QueueRunOnReassignedToAgent` event handler (queues after validation could no longer answer 409 to the
  caller, and the run id would not reach the 202); cancelling the active run on agent -> human (P3: never implicit); always 409 on
  `PreconditionFailed` (would hide a concurrent task edit).
