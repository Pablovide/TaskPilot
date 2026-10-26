# ADR 0043 - Refinement answers are posted as text and linked atomically

- Status: Accepted
- Date: 2026-10-22

## Context
`RefinementRound.AnswerQuestion(questionId, commentId, now)` links an existing comment as the answer. Asking the client to
create a comment first and then link it takes two calls and can leave an orphan comment when the link fails (for example
`Refinement.AlreadyAnswered`).

## Decision
`POST /refinement-rounds/{roundId}/questions/{questionId}/answer` takes `{ body }`. The server creates a human comment on the
task and calls `AnswerQuestion` with its id in one unit of work; a domain failure rolls both back. The response is the
updated `RefinementRound`. The score override is `PUT /refinement-rounds/{roundId}/confirmed-score` (`ConfirmScore`, human
only). Starting the analyst again after answering is a separate explicit call (`QueueAnalystRun`), because `Evaluate` is the
worker's command.

## Options considered
- Client posts the comment, then sends `{ commentId }`: rejected, two calls and orphan comments.
- Answering by posting a comment with a `questionId` link on the tasks module: rejected, splits one command across modules.

## Consequences
The answer text is validated with the comment rules (`Tasks.CommentBodyRequired`). The domain still receives a `CommentId`, so
no domain change is needed. Auto-promotion by the handler `EvaluateRefinementOnAnalystSucceeded` stays (the architecture is authoritative), so `ConfirmRefinementScore` is valid only while the round is Ready and the task is still in Backlog; the domain cannot detect a promoted task, so the application refuses with 409 `Refinement.AlreadyPromoted` (API-layer code). `PromoteTask` is the manual retry path after `Tasks.Blocked`. A domain/application request records making the promoted state a domain rule.
