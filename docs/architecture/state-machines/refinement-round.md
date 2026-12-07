# RefinementRound state machine

Source: `TaskPilot.Domain.Contracts/Agents/Refinement/RefinementRound.cs`, `RefinementOutcome.cs`.

## States

`RefinementOutcome`: `Open` (initial), `Ready`, `NeedsAnotherRound`. `Ready` and `NeedsAnotherRound` are final for the round; the next
attempt is a new round (`RoundNumber` + 1). Two caps apply (ADR 0138): `Agents__Analyst__MaxRounds` (default 3) limits the
current automatic chain (the rounds since, and including, the latest one opened by a manual retry; every round when there is none),
and `Agents__Analyst__MaxManualRounds` (default 10) limits the task's rounds in total.

```mermaid
stateDiagram-v2
    [*] --> Open : Create
    Open --> Open : AnswerQuestion
    Open --> Ready : Evaluate(Ready)
    Open --> NeedsAnotherRound : Evaluate(NeedsAnotherRound)
    Open --> NeedsAnotherRound : Supersede (manual retry)
    Ready --> Ready : ConfirmScore
    Ready --> [*]
    NeedsAnotherRound --> [*]
```

## Command table

| Command | Valid in | Guards | Effect / event |
|---|---|---|---|
| `Create(taskId, chainRounds, maxRounds, totalRounds, maxManualRounds, startedByRetry, proposed, questions, rationale, producedBy, now)` | - | task id set; `totalRounds < maxManualRounds`, and unless `startedByRetry`, `chainRounds < maxRounds` (`MaxRoundsReached`); proposed score not 0 (`ScoreRequired`); rationale; each question has text and a comment id | Outcome `Open`, `RoundNumber = totalRounds + 1`, `StartedByRetry`; no event |
| `Supersede(now)` | Open (`NotOpen`) | - | `NeedsAnotherRound`, `SupersededAt = now`; answered or not; no event (the retry's `AgentRunRetried` entry records it) |
| `AnswerQuestion(questionId, commentId, now)` | Open (`NotOpen`) | question exists, not yet answered, comment id set | marks the question answered; no event |
| `Evaluate(verdict, now)` | Open | verdict is `Ready` or `NeedsAnotherRound` (`InvalidVerdict`); all questions answered (`QuestionsUnanswered`) | sets Outcome and `EvaluatedAt`; Ready: `ConfirmedScore = ProposedScore`; raises `RefinementRoundEvaluated(RoundId, TaskItemId, Outcome, Actor.Agent(), now)` |
| `ConfirmScore(score, human)` | Ready (`NotReady`) | human id set (`HumanRequired`); score not 0 | `ConfirmedScore = score`; no event |
| `ToReadyRefinement()` | Ready with `ConfirmedScore` (`NotReady`) | - | returns the `ReadyRefinement` proof used by `TaskItem.PromoteToToDo` |

Existing DECISIONs in code: starting a round while the previous one is Open is not checked by the domain (the application decides,
suggested: no); a round may have zero questions and be evaluated at once; `ConfirmScore` after the task was promoted cannot be detected by
the domain (the application must refuse).

## Analyst sequence

AgentRun Succeeded (Analyst) -> `Evaluate` / `ToReadyRefinement` -> `PromoteToToDo`. The handler is planned (row 3 of the choreography
table in `task-status.md`); WS5 designs the dispatch.

```mermaid
sequenceDiagram
    participant W as Worker (Analyst run)
    participant R as AgentRun
    participant H as EvaluateRefinementOnAnalystSucceeded
    participant RR as RefinementRound
    participant T as TaskItem
    W->>R: Succeed(null, now)
    R-->>H: AgentRunStatusChanged(To=Succeeded, Kind=Analyst)
    H->>RR: Evaluate(verdict from AnalystOutput.isReady)
    alt isReady
        RR-->>H: RefinementRoundEvaluated(Ready)
        H->>RR: ToReadyRefinement()
        RR-->>H: ReadyRefinement
        H->>T: PromoteToToDo(ready, Actor.Agent(), now)
        T-->>H: TaskStatusChanged(Backlog to ToDo)
    else not ready and rounds left
        RR-->>H: RefinementRoundEvaluated(NeedsAnotherRound)
        H->>RR: Create(chainRounds, maxRounds, totalRounds, maxManualRounds, startedByRetry, proposed, questions)
    else MaxRoundsReached
        H-->>H: task stays in Backlog, ActivityEntry only
    end
```

Gaps after task 3.6 (ADRs 0114, 0119):

- **R1** Closed: the analyst evaluates the open round (`NeedsAnotherRound`) and `Create`s the next one with the new questions in the
  same unit of work; a ready verdict evaluates it `Ready` with the analyst's latest score (`Evaluate(verdict, score, rationale, run)`).
- **R2** Unchanged by design: `Create` raises no event; humans see the questions through the `CommentAdded` of the agent question
  comments (`Question i/m: ...`) and the preface comment with the proposed score and rationale.
- **R3** Closed as designed: a failed `PromoteToToDo` keeps the round Ready, writes an activity entry, and the run still succeeds;
  the task detail offers `ConfirmRefinementScore` and `PromoteTask` for the retry.
- **R4** Closed for the MVP: on the last allowed round still not ready, the round is `NeedsAnotherRound`, no new round is created and
  an agent comment says "Refinement needs a human decision: maximum rounds reached."; `QueueAnalystRun` answers
  `Refinement.MaxRoundsReached`. Notifications stay out of scope.
- **R5** Closed: evaluation and promotion are one unit of work, and `ConfirmRefinementScore` refuses once the task left Backlog
  (`Refinement.AlreadyPromoted`).
- **R11** (rationale) closed: `Rationale`, `EvaluationRationale`, `ProducedByRunId`, `EvaluatedByRunId` are persisted.

The sequence above shows the logical order; in the code the effects are staged by `AnalystRunHandler` and committed with `Succeed`
by the executor (not by an `AgentRunStatusChanged` handler).

Task memory in the analyst prompt (3.7, C17, ADR 0128): when the task has history (a reassignment or a summary),
`AnalystRunHandler` appends the `memory` section from `ITaskMemoryProvider` after its own sections, with the configured share of
the call budget (`Agents__Memory__Share`, 0.15). It is untrusted data like the description and the conversation, and the builder
shrinks it last (after the repository context and the conversation). A task in refinement usually has no history, so the
analyst prompt and its golden example (`agents/analyst.prompt-example.md`) are unchanged; nothing else in the round's machine
changes.
