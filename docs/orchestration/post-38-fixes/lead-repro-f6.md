# F6 reproduction (lead, phase 2) - "a second refinement round is done by an agent when the task is moved to Doing"

Stack: `main` @ cd4b7a1 code, `docker compose -f docker-compose.yml -f docker-compose.e2e.yml --profile ai up -d --build`,
provider = LLM stub (`useStubProvider`), throwaway project. Driver: a temporary Playwright API spec (not committed). Times UTC,
2026-12-07.

## Result: REPRODUCED

Root cause: **the analyst effects commit a refinement round (questions, comments, RefinementEvaluated) on fresh task state
without re-checking that the task is still in Backlog.** `AnalystRunHandler` checks Backlog only at run start; a human who
promotes the task (Backlog -> ToDo, manual promotion) and starts it (ToDo -> Doing) while the model call is in flight gets a new
round posted on a ToDo/Doing task. `AnalystEffects` documents this as intended since 3.6 review 1 (R1-02: "task blocked or no
longer in Backlog -> the round is still stored"), and only the promotion is skipped. The most common trigger is the automatic
re-evaluation queued by the last answer: the human answers and immediately drags the task forward; with Ollama on CPU the call
takes tens of seconds, so the window is wide. The pipeline and the hand-over write no rounds (only `AnalystEffects` calls
`RefinementRound.Create`; checked by grep).

## Scenarios

| # | Scenario | Observed | F6? |
|---|---|---|---|
| S1 | `[stub:slow]` run Running; human: ToDo (score 3) -> assign -> Doing during the call | run Succeeded; round 1 **Ready** stored + 1 agent comment on a **Doing** task; promotion skipped | yes (round on a non-Backlog task) |
| S2 | `[stub:ask1]` round 1 with 1 question; human answers (re-evaluation queued and started at once) and moves ToDo -> Doing | round 1 NeedsAnotherRound, **round 2 Open with 1 question** created on a **Doing** task | **yes, the reported defect** |
| S3 | `[stub:ask1]` round 1 open; human moves ToDo -> Doing; then answers the open question | answer 200 (the round stays answerable on a Doing task); no run queued (queuer refuses non-Backlog, silently) | no new round; open round left on a Doing task |
| S4 | `[stub:ask2]` run Queued; human moves to ToDo before it executes | run Succeeded; **round 1 Open with 2 questions** on a **ToDo** task | yes |
| F6-live | Ollama `qwen2.5:3b`, run Running, human moves ToDo -> Doing during the call | see `lead-repro-f8.md` (same run of the live spec) | |

## SQL evidence (S2, task 532688e9-aac7-46c7-a8f2-8936fb54e7ca)

```
agents.RefinementRounds
RoundNumber|Outcome|CreatedAt                    |EvaluatedAt                  |EvaluatedByRunId|ProducedByRunId
1          |2 (NeedsAnotherRound)|11:13:32.892 |11:13:33.692                 |3A58422F        |796849C0
2          |0 (Open)             |11:13:33.692 |NULL                         |NULL            |3A58422F
agents.AgentRuns
Id      |Kind       |Status       |QueuedAt    |StartedAt   |FinishedAt
796849C0|0 Analyst  |2 Succeeded  |11:13:32.832|11:13:32.853|11:13:32.912
3A58422F|0 Analyst  |2 Succeeded  |11:13:33.475|11:13:33.576|11:13:33.696
tasks.ActivityEntries (Type|OccurredAt|ActorKind 0 human 1 agent)
 0 TaskCreated        32.808 human
15 AgentRunQueued     32.832 human
 8 AgentRunStarted    32.853 agent
 6 CommentAdded x2    32.892 agent   (round 1 question + rationale)
 9 AgentRunFinished   32.912 agent
 6 CommentAdded       33.475 human   (the answer)
15 AgentRunQueued     33.475 human   (automatic re-evaluation)
 8 AgentRunStarted    33.576 agent   <- task still in Backlog: the start check passes
 1 StatusChanged      33.591 human   (Backlog -> ToDo)
 2 Assigned           33.619 human
 1 StatusChanged      33.653 human   (ToDo -> Doing)
 7 RefinementEvaluated 33.692 agent  <- round 2 committed on a Doing task
 6 CommentAdded x2    33.692 agent
 9 AgentRunFinished   33.696 agent
```

## Fix direction (contract C11, WS1)

Re-check Backlog inside the effects unit of work, before writing anything; on failure end the run `Cancelled`
with `TaskNotInBacklog` ("Task left Backlog.") and post nothing (this reverses the 3.6 R1-02 "round still stored" choice for the
non-Backlog case; the blocked case keeps R1-02). Start check -> `Cancelled` too. Answers to a round whose task left
Backlog queue nothing (already true via the queuer; make it explicit, no error code). Optional (WS1 DECISION): close an open
round when the task leaves Backlog, or leave it and let the UI hide answering outside Backlog.
