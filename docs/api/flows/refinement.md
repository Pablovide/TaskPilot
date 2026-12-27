# Flow: refinement

Module: `docs/api/modules/agents.yaml`. State machine: `docs/architecture/state-machines/refinement-round.md` (ADR 0019).
Rules: A-09 to A-14, T-03. Decisions: R5, R7, R11, ADR 0042, 0043.

## Analyst round with answers and promotion

The analyst is triggered by a human (`QueueAnalystRun`). The worker creates the round and posts the questions as comments.
The human answers each question (`AnswerRefinementQuestion`), triggers the analyst again, and the in-process handler
`EvaluateRefinementOnAnalystSucceeded` (reacting to `AgentRunStatusChanged` Succeeded, Kind=Analyst) evaluates the previous
round: Ready promotes the task to ToDo in the same unit of work, otherwise the next round is created.

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as PostgreSQL
    participant RabbitMQ
    participant Worker
    participant LLM
    Web->>Api: QueueAnalystRun (POST /tasks/{taskId}/analyst-runs)
    Note over Api: pre-checks: provider configured, rounds left, task in Backlog and not blocked, no active run
    Api->>Domain: AgentRun.Queue(taskItemId, Analyst, tokenBudget, limits, now)
    Domain-->>Api: AgentRun (Queued)
    Api->>SQL: save run
    Api->>RabbitMQ: RunAgentRun { AgentRunId, Attempt }
    Api-->>Web: 202 Accepted + Location /agent-runs/{runId}
    RabbitMQ->>Worker: RunAgentRun
    Worker->>Domain: AgentRun.Start(now)
    Worker->>LLM: AnalystOutput request
    LLM-->>Worker: questions, proposedScore, isReady, rationale
    Worker->>Domain: RefinementRound.Create(taskItemId, existingRounds, maxRounds, proposed, questions, now)
    Worker->>Domain: AgentRun.Succeed(null, now)
    Domain-->>Worker: AgentRunStatusChanged (Running to Succeeded)
    Web->>Api: GetAgentRun (poll)
    Api-->>Web: 200 AgentRun (Succeeded)
    Web->>Api: ListRefinementRounds
    Api-->>Web: 200 rounds with open questions
    Web->>Api: AnswerRefinementQuestion (body)
    Api->>Domain: RefinementRound.AnswerQuestion(questionId, commentId, now)
    Domain-->>Api: Result.Success
    Api-->>Web: 200 RefinementRound
    Web->>Api: QueueAnalystRun
    Api-->>Web: 202 Accepted
    Note over Worker,Domain: analyst run Succeeded, then the handler EvaluateRefinementOnAnalystSucceeded runs in process
    Worker->>Domain: RefinementRound.Evaluate(verdict, now) on the previous round
    Domain-->>Worker: RefinementRoundEvaluated
    alt isReady
        Worker->>Domain: RefinementRound.ToReadyRefinement()
        Worker->>Domain: TaskItem.PromoteToToDo(ready, Actor.Agent, now)
        Domain-->>Worker: TaskStatusChanged (Backlog to ToDo)
    else NeedsAnotherRound
        Worker->>Domain: RefinementRound.Create(...) next round
    end
```

## Human confirmation of the score

`ConfirmRefinementScore` is valid only while the round is Ready AND the task is still in Backlog. Auto-promotion by the handler
stays (architecture is authoritative): in the normal case the task is promoted in the same unit of work that makes the round Ready,
so the window is closed and the call answers 409 `Refinement.AlreadyPromoted` (API-layer code). The override is meaningful only
when the automatic promotion failed (`Tasks.Blocked`): the round stays Ready, the task stays in Backlog, the human confirms a
score and retries `PromoteTask`, the manual retry path. Errors are Problem Details with the code.

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as PostgreSQL
    Web->>Api: ConfirmRefinementScore { score }
    Api->>Domain: RefinementRound.ConfirmScore(score, human)
    alt task already promoted (left Backlog)
        Api-->>Web: 409 problem+json code Refinement.AlreadyPromoted
    else round Ready and task in Backlog
        Domain-->>Api: Result.Success
        Api->>SQL: save round
        Api-->>Web: 200 RefinementRound (confirmedScore)
    else round not Ready
        Domain-->>Api: Refinement.NotReady
        Api-->>Web: 409 problem+json code Refinement.NotReady
    end
```

## Notes

- Only the answer text goes through the API; the comment and the link are created in one unit of work (DECISION in the module).
- `MaxRoundsReached` stops the loop: `QueueAnalystRun` counts the rounds itself and answers 409 `Refinement.MaxRoundsReached`; the task stays in Backlog.
- `Evaluate` and `Create` are worker/handler commands and are not exposed. `PromoteToToDo` is exposed as `PromoteTask` (manual retry after `Tasks.Blocked`) and is also driven by the handler.
- Domain/application request: make the already-promoted state a first-class domain rule (or let `ConfirmScore` see the task state) so the API-layer `Refinement.AlreadyPromoted` can become a domain code.
