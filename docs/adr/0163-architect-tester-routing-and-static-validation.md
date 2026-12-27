# ADR 0163 - Architect and tester stages, feedback routing and the static-validation line

- Status: Accepted
- Date: 2026-12-27
- Implements: F1-F5, C3-C6, C10, C11 of the full pipeline batch (`docs/orchestration/full-pipeline/contract.md`)
- Amends: [0129](0129-pipeline-handler-stage-flow-and-resume.md) (stages, feedback and resume),
  [0128](0128-task-memory-summary-writer-composer-provider.md) (run summary of a Full run)
- Relates to: [0009](0009-read-only-git-repository-access.md), [0130](0130-edit-model-validation-and-diff.md),
  [0140](0140-tolerant-edit-matching-and-retry-feedback.md), [0162](0162-full-pipeline-profile-by-configuration.md)

## Context

ADR 0162 made the Full profile selectable, but the handler had no architect and no tester. Two loops now meet in one run, and a Worker can
stop at any point of them. Minimal is being evaluated and must not change by one byte.

## Decision

- One `PipelineRunHandler` for both profiles; the run's own `RunLimits.Profile` selects stages, templates and sections. Full uses new
  template versions (`architect.v1`, `implementer.v3`, `reviewer.v2`, `tester.v1`); no existing template is edited.
- `PipelineProgress` holds the recorded stages and derives everything else from them: plan, last design notes, last edits, pending
  feedback, cycle numbers. A fresh execution adds each stage as it is recorded, a resumed one reads them from the run. There is no
  separate feedback state, so both send the same prompts.
- Pending feedback is the last reviewer or tester stage when it bounced and no implementer stage followed. The reviewer after a tester
  bounce gets that `test-feedback` once.
- The rejected change is rendered again from the recorded edits: `diff` for the architect, `previous-diff` for the implementer. Edits are
  always written against the base commit, never on top of a rejected diff.
- The architect always passes. It cannot add files to the plan's list; when one is missing its notes say so.
- The tester validates by reading. Its text is stored as written, and the proposal and the run summary put
  `ChangeProposal.StaticValidationOnly` before it.
- In Full the task, instruction, plan, design notes, previous design, files, diffs, implementer notes and feedback are never cut. A
  section budget equal to the stage's share would cut them although the whole prompt fits, because the Full shares are small. The guard
  shrinks the optional sections; when the rest does not fit, the run escalates `TokenBudget`. Minimal keeps its section budgets.
- The summary of a Full run has the ending, the counters and the run facts before the long texts, and the file list last, because the
  cut at 4000 characters takes the end. The Minimal summary does not change.
- A resumed Full run that needs an output it cannot read (broken JSON, or an empty design or test summary) ends Failed with the
  generic reason. No recorded stage runs again.

## Options considered

- One handler class per profile: rejected, most of each stage is shared and two copies would drift.
- Keep the pending feedback in a field and rebuild it on resume: rejected, two rules for one fact.
- Give the implementer its previous result as the new base: rejected, the proposal is one diff against the base commit.
- Let the architect extend the files to change: rejected, the edit rules validate against the planner's list.
- Filter claims such as "all tests pass": rejected in ADR 0162; the fixed line is certain, a filter is guesswork.

## Consequences

- A Full run without bounces makes five calls instead of three, and each bounce repeats two or three.
- The files to change are sent twice per cycle (architect and implementer), so large files cost more than in Minimal.
- A resumed run reads the files to change once more to render the last edits.
