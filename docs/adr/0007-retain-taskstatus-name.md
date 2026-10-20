# ADR 0007 - Retain the TaskStatus name

- Status: Accepted
- Date: 2026-10-20

## Context

The domain contract and consumers already use TaskStatus. Renaming now would diverge from the agreed model. Implicit System.Threading.Tasks imports can create ambiguity in consumers. (A-7)

## Decision

Keep TaskStatus and use a consumer-local alias where needed, such as TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus. Revisit before adding an application layer.

## Options considered

- Rename to `TaskItemStatus` or `BoardColumn`: rejected because the board columns are the status of a task in the product language and the report; the clash only affects files that also import `System.Threading.Tasks`.
- Global alias in a shared file: rejected because C# aliases are per file, so a global one would hide the type in every file.

## Consequences

Files that need both use `using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;` (done in Infrastructure configurations, repositories and tests). Revisit if the clash starts appearing in many files.
