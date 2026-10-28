# RefinementRound state machine

Source: `TaskPilot.Domain.Contracts/Agents/Refinement/RefinementRound.cs`, `RefinementOutcome.cs`.

## States

`RefinementOutcome`: `Open` (initial), `Ready`, `NeedsAnotherRound`. `Ready` and `NeedsAnotherRound` are final for the round; the next
attempt is a new round (`RoundNumber` + 1, up to `DefaultMaxRounds = 3`).

```mermaid
stateDiagram-v2
    [*] --> Open : Create
    Open --> Open : AnswerQuestion
    Open --> Ready : Evaluate(Ready)
    Open --> NeedsAnotherRound : Evaluate(NeedsAnotherRound)
    Ready --> Ready : ConfirmScore
    Ready --> [*]
    NeedsAnotherRound --> [*]
```

## Command table

| Command | Valid in | Guards | Effect / event |
|---|---|---|---|
| `Create(taskId, existingRounds, maxRounds, proposed, questions, now)` | - | task id set; `existingRounds < maxRounds` (`MaxRoundsReached`); proposed score not 0 (`ScoreRequired`); each question has text and a comment id | Outcome `Open`, `RoundNumber = existingRounds + 1`; no event |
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
        H->>RR: Create(existingRounds, maxRounds, proposed, questions)
    else MaxRoundsReached
        H-->>H: task stays in Backlog, ActivityEntry only
    end
```

Gaps / DECISIONs for WS4 / WS5:

- **R1** `Evaluate` requires every question answered, so an Analyst run that produces new questions evaluates the previous round
  (`NeedsAnotherRound`) and then `Create`s the next one, in one unit of work.
- **R2** `Create` raises no event; humans see questions through the `CommentAdded` of the question comment.
- **R3** `PromoteToToDo` can fail with `Blocked` or `InvalidTransition` (task no longer Backlog): the round stays Ready; the handler writes
  an ActivityEntry and a retry after the block is cleared promotes.
- **R4** On `MaxRoundsReached` the task stays in Backlog with no automatic outcome (request: notify a human).
- **R5** A human `ConfirmScore` between `Evaluate` and `PromoteToToDo` is possible if they are separate units of work; handlers do both
  in one unit, so the promoted score is the one current at `ToReadyRefinement()`.
