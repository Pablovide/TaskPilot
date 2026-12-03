# Analyst agent

Skeleton written by WS0 of task 3.6 with the contract facts (`docs/orchestration/analyst-agent/contract.md`, R7-R9, C4, C10-C17);
WS2 completes it with the prompt, examples and the observed behaviour. Runtime contract: [ADR 0115](../../adr/0115-agent-runtime-abstractions.md).

## Purpose

Refine a Backlog task on explicit human request: ask only what a human must decide, propose a Fibonacci score (1, 2, 3, 5, 8, 13)
with a rationale, or declare the task ready and promote it to ToDo. Runs only on `QueueAnalystRun` or on the automatic
re-evaluation after the last open question of a round is answered (R1, R8); never on task creation.

## Inputs

- The task (key, title, description, status, score). At start it must still be in Backlog and not blocked, else the run fails with
  "Task is no longer in Backlog." / "Task is blocked." and posts nothing (R7, C4).
- All comments, oldest first; agent comments are marked as such.
- All previous rounds (questions, answers, outcomes) and the Open round, if any, with answers linked to comments (ADR 0043).
- Repository context when the project has a successfully synced repository: query = title + description, branch = the default
  branch, budget = `Agents__Analyst__RepositoryContextShare` (default 0.4) of the call budget. Without one the section says
  "No repository linked" and the run continues. The analyst never triggers a sync.
- The reserved `memory` section, empty until task 3.7.
- Every input except the template is untrusted data, escaped and delimited (`PromptSection.IsUntrusted`).

## Prompt

Template `Prompts/analyst.v1.md` (English), recorded on the run as `promptTemplate = analyst.v1`. Content (R7): role (analyst
refining a backlog item for a small dev team), what "ready" means (clear goal, acceptance criteria inferable, no blocking unknowns,
estimable), the score scale with one-line meanings, ask only what a human must decide, never ask what the repository context
answers, never invent repository facts, output only the JSON schema; one short ready and one not-ready invented example.
Golden prompt for a fixed input: `analyst.prompt-example.md` (WS1/WS2).

## Output rules

One structured call `AnalystOutput` (temperature `Agents__Analyst__Temperature` 0.2, `MaxOutputTokens` 1024). Validated after
parsing; a violation counts as `Llm.InvalidOutput` for the retry (initial call + 2 retries):

- `IsReady = true` requires zero questions.
- `IsReady = false` requires 1..`Agents__Analyst__MaxQuestionsPerRound` (5) questions, each 10-500 characters, deduplicated against
  the questions already asked on the task (case- and whitespace-insensitive).
- `ProposedScore` is one of 1, 2, 3, 5, 8, 13; `Rationale` is 1-2000 characters.

## Effects

One unit of work at the end of a successful run, committed by the executor with `Succeed` (R8, ADR 0114):

- Open round exists: `Evaluate(verdict, proposedScore, rationale, runId, now)`. Ready -> `ToReadyRefinement` ->
  `TaskItem.PromoteToToDo(ready, Actor.Agent())`; NeedsAnotherRound -> `Create` the next round with the new questions if rounds
  remain.
- No Open round: `Create` round 1 with the questions, the rationale and the run id (or with zero questions evaluated Ready at once).
- Agent comments (C17): preface `Analyst (round {n}): proposed score {s}. {rationale}`; questions `Question {i}/{m}: {text}`;
  ready `Analyst (round {n}): ready for ToDo with score {s}. {rationale}`; max rounds `Refinement needs a human decision: maximum
  rounds reached.`
- Activity: `AgentRunStarted`, `RefinementEvaluated {roundNumber, outcome, proposedScore, confirmedScore?, questions}`,
  `AgentRunFinished` with model, tokens, cost and duration (C16).

## Limits

- `Agents__Analyst__MaxRounds` (default 3, 1..10). "Rounds left" = an Open round exists or fewer than MaxRounds rounds (C10).
  After the last round is evaluated NeedsAnotherRound no new round is created; `QueueAnalystRun` then answers
  `Refinement.MaxRoundsReached`.
- Token budget copied at queue time from `MaxTokensPerRun`; the call never starts over the remaining budget (R4).
- Run timeout `Agents__RunTimeoutSeconds` (900). One active run per task (ADR 0044).
- Queue pre-checks in order (C11): `Projects.Archived`, `Agents.ProviderNotConfigured` (409), `Refinement.MaxRoundsReached`,
  `Refinement.QuestionsUnanswered`, `Tasks.InvalidTransition`, `Agents.RunAlreadyActive`.

## Failure table

| Situation | Run ends | Reason (`AgentRunReasons`) | Effects |
|---|---|---|---|
| Task left Backlog before start | Failed | Task is no longer in Backlog. | none |
| Task blocked at start | Failed | Task is blocked. | none |
| No provider configured at start | Failed | No AI provider is configured. | none |
| Invalid output after 3 attempts | Escalated (Blocked) | The model output was invalid after 3 attempts. | none; usage of every attempt kept |
| Provider unavailable / rate limited after 2 retries | Failed | The AI provider is unavailable. / The AI provider rate limited the run. | none |
| Model not available | Failed | The configured model is not available. | none |
| Context too large | Failed | The request is too large for the model context window. | none |
| Provider not supported / invalid request | Failed | The AI provider cannot run this request. | none |
| Budget does not fit after shrinking, or overrun | Escalated (TokenBudget) | The run would exceed its token budget. | none |
| Timeout | Failed | The run timed out. | none |
| Human cancellation | Cancelled | (none) | partial results discarded, usage kept |
| Worker crash, attempts left | back to Queued | (none) | re-published by the sweeper |
| Worker crash, attempts used up | Failed | Worker interrupted too many times. | none |
| Promotion fails (task blocked or moved meanwhile) | Succeeded | (none) | round stays Ready, activity entry; `PromoteTask` retries |
| Max rounds reached, still not ready | Succeeded | (none) | round NeedsAnotherRound, "maximum rounds reached" comment |
| Unexpected exception / dead letter | Failed | The run failed unexpectedly. | none |
