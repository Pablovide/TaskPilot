# ADR 0162 - The Full pipeline profile, chosen by configuration

- Status: Accepted
- Date: 2026-12-27
- Implements: F0, F1, F5, F6, C6-C8 of the full pipeline batch (`docs/orchestration/full-pipeline/contract.md`)
- Amends: [0123](0123-pipeline-profile-and-missing-context-outcome.md) (Full was refused at startup),
  [0124](0124-stage-records-edits-and-proposal-shape.md) (API shape of the proposal, test summary)

## Context

The domain has known the five-stage sequence since task 2, but `PipelineOptions.Validate()` refused it because the architect and the
tester had no implementation. Both are built now. The Minimal profile is being evaluated at the same time, so its prompts, limits,
budgets and proposal text must not change.

## Decision

- `PipelineOptions.Validate()` accepts Minimal and Full; `FullProfileNotAvailable` is deleted. The default stays Minimal in code,
  compose and `.env.example`. `Agents__Pipeline__Profile=Full` is set on the Api and the Worker.
- The profile is copied into `RunLimits.Profile` when the run is queued. Everything after that reads the run, never the option, so a run
  finishes with the profile it was queued with. A retry is a new run and takes the configured profile.
- New options `ArchitectMaxOutputTokens` (1500) and `TesterMaxOutputTokens` (1024), positive like the others. Both calls use the
  provider's request timeout.
- `PipelineStageBudget` takes the profile. Minimal stays 30 / 50 / 20. Full is planner 20, architect 15, implementer 40, reviewer 15,
  tester 10, divided by the sum of the stages still expected: 100, 80, 65, 25, 10. A stage outside the profile throws.
- Output bounds: design notes 1-6000 characters, test summary 1-3000, after trimming. The tester's outcome is pass, bounce or blocked.
- `ChangeProposal.StaticValidationOnly` holds the line `Static validation by the tester agent. No test was executed.` It stands before
  the tester's text wherever that text is shown or stored for people. The model's words are not filtered.
- API: the proposal gains `designNotes` (empty in Minimal); the stage detail gains `architect` and `tester`. No new operation, no schema
  change: the columns exist since the first migration.
- `MaxStageExecutions` stays 20 and `Agents__RunTimeoutSeconds` stays 900 for both profiles. The documentation recommends 1500 seconds for
  Full on a CPU-only Ollama and never more than 1700, because the broker closes an unacknowledged message after 30 minutes.
- `MinimalPromptsAreUnchanged` compares the complete rendered Minimal calls with golden files written before any of this.

## Options considered

- A profile per run or per project: rejected for now, it needs a column and a selector; configuration is enough to evaluate both.
- Read the option in the handler: rejected, a configuration change would switch the stages of a run in the middle.
- Defaults that depend on the profile (timeout, stage cap): rejected, they hide a cost change behind another setting.
- A higher stage cap for Full: rejected, it raises the worst-case cost; the cap may end a run before a fourth bounce does.
- A filter that removes claims such as "all tests pass" from the tester's text: rejected, it would be guesswork; the fixed line is certain.

## Consequences

- With the same token budget every stage of a Full run gets a smaller share than in Minimal. 1.5 times the budget restores it.
- An Api and a Worker with different values do not break a run: the run's own profile decides.
- The API change is additive for readers. A strict client must accept the new members.
