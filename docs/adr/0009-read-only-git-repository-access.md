# ADR 0009 - Read-only repository access with LibGit2Sharp

- Status: Superseded by 0164 (agents can deliver to Git; the read-only context port stays)
- Date: 2026-10-20

## Context

The agent needs repository context and inspection while preserving a clear separation between domain contracts and Git implementation details. D2 requires provider-neutral domain types; D6 assigns repository-context access to a port.

## Decision

Expose read-only repository access through a Domain-owned repository-context port bounded by a token budget; implement the adapter with LibGit2Sharp in Infrastructure. Do not expose LibGit2Sharp types through Domain. (D2, D6)

## Options considered

- Shell out to the `git` binary: rejected because requires git in every image, parsing text output and has no bounded, typed API.
- Read-write repository access by agents: rejected because an agent bug or bad model output could rewrite history; results are returned as `ChangeProposal` patches that a human reviews instead.
- Send whole repositories to the model: rejected because exceeds context limits and cost; a token-budgeted context provider selects what is needed (ADR 0023).

## Consequences

The adapter opens repositories read-only with LibGit2Sharp inside Infrastructure and returns plain TaskPilot types. Applying a patch and creating branches or pull requests is out of scope here (it is the M14 Could item).

Amendment (task 3.5b, G9): repository access itself is task 3.5b (ADRs 0103-0105 and the later ADRs of that task). The original
text of this section said "out of scope here (task 3.5)" for patches, branches and pull requests; they belong to the M14 Could item.
