# ADR 0137 - Assignment without a context note

- Status: Accepted
- Date: 2026-12-07
- Supersedes: the context-note rule of [0040](0040-assignee-resource-and-agent-handover.md)

## Context

A reassignment required a context note (ADR 0040, rules of tasks 3.1 and 3.7), and a first assignment to the agent wrote the
placeholder "First assignment". The note duplicated what the task already says.

## Decision

- `Reassign` takes an optional note; blank is stored as null. `Reassignment.ContextNote` and its column become nullable.
- `Tasks.ContextNoteRequired` is removed from the domain and the error table: no persisted data refers to an error code.
- The API keeps accepting `contextNote`, marked optional and deprecated.
- The working-branch rules and the mandatory human -> agent instruction are unchanged. The placeholder is no longer written, and the
  memory hand-over block prints the note only when present. The agent's escalation hand-back still writes its question as the note.

This is a deviation from report requirement 8a ("reassignment requires context"): the task itself is the context.

## Options considered

- Keep the error code unused: rejected, dead catalogue entries mislead clients.
- Remove the field from the API: rejected, it would break existing clients.

## Consequences

Older reassignments keep their notes, including the stored placeholder.
