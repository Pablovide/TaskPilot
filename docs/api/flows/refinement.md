# Flow: refinement

Module: `docs/api/modules/agents.yaml`. State machine: `docs/architecture/state-machines/refinement-round.md` (ADR 0019).
Rules: A-09 to A-14, T-03. Decisions: R5, R7, R11, ADR 0042, 0043.

## Analyst round with answers and promotion

The analyst is triggered by a human (`QueueAnalystRun`). The worker creates the round and posts the questions as comments.
The human answers each question (`AnswerRefinementQuestion`), triggers the analyst again, and the worker evaluates the round:
Ready promotes the task to ToDo, otherwise the next round is created.

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL Server
    participant RabbitMQ
    participant Worker
    participant LLM
    Web->>Api: QueueAnalystRun (POST /tasks/{taskId}/analyst-runs)
    Api->>Domain: AgentRun.Queue(taskId, Analyst, tokenBudget, limits, now)
    Domain-->>Api: AgentRun (Queued)
    Api->>SQL Server: save run
    Api->>RabbitMQ: RunAgentRun { AgentRunId, Attempt }
    Api-->>Web: 202 Accepted + Location /agent-runs/{runId}
    RabbitMQ->>Worker: RunAgentRun
    Worker->>Domain: AgentRun.Start(now)
    Worker->>LLM: AnalystOutput request
    LLM-->>Worker: questions, proposedScore, isReady, rationale
    Worker->>Domain: RefinementRound.Create(existingRounds, maxRounds, proposed, questions, now)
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
    Worker->>Domain: RefinementRound.Evaluate(verdict, now)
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

While the round is Ready and before promotion, a human may override the score. Errors are Problem Details with the domain code.

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL Server
    Web->>Api: ConfirmRefinementScore { score }
    Api->>Domain: RefinementRound.ConfirmScore(score, human)
    alt round Ready
        Domain-->>Api: Result.Success
        Api->>SQL Server: save round
        Api-->>Web: 200 RefinementRound (confirmedScore)
    else round not Ready
        Domain-->>Api: Refinement.NotReady
        Api-->>Web: 409 problem+json code Refinement.NotReady
    end
```

## Notes

- Only the answer text goes through the API; the comment and the link are created in one unit of work (DECISION in the module).
- `MaxRoundsReached` stops the loop: `QueueAnalystRun` answers 409 `Refinement.MaxRoundsReached` and the task stays in Backlog.
- Evaluate, Create and PromoteToToDo are worker/handler commands and are not exposed (see the report).
