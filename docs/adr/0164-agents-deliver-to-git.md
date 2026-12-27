# ADR 0164 - Agents deliver to Git

- Status: Accepted
- Date: 2026-12-27
- Implements: G1, G2, G3, G4 (ports), G7 and C3 to C9, C11, C12, C14, C15 of the git delivery batch
  (`docs/orchestration/git-delivery/contract.md`)
- Supersedes: [0009](0009-read-only-git-repository-access.md) (reading stays behind its port; writing is now possible)
- Relates to: [0103](0103-repository-link-rules-and-sync-state.md), [0126](0126-ports-for-the-pipeline-and-the-hand-over.md),
  [0132](0132-read-only-agent-file-reader.md), [0159](0159-post-commit-messages-of-in-process-handlers.md),
  [0160](0160-every-move-to-done-queues-a-repository-sync.md), [0165](0165-push-from-the-shallow-clone.md)

## Context

A pipeline run ends with a reviewed patch that a person has to download and apply. The product promises that the agent does the task, so
the change should arrive where the team reviews code: as a commit on the working branch and a pull request. ADR 0009 excluded every write.

## Decision

**A delivery per run.** `AgentDelivery` is an aggregate of its own with one row per succeeded pipeline run. A run is final when it succeeds;
nothing that happens to its delivery changes the run or the task.

| Status | Meaning | Leaves to |
|---|---|---|
| `Pending` | Nothing is known to be on the remote | `Pushed`, `Conflict`, `Failed` |
| `Pushed` | The commit is on the remote; the pull request is to do, or failed (failure code) | `Delivered`, `Conflict`, `Failed` |
| `Delivered` | Done; without a pull request only on a host without an adapter | - |
| `Conflict` | The branch moved; the way out is a new run | - |
| `Failed` | A person must look at it | `Pending` or `Pushed`, by a manual retry |

**One permission per project.** `RepositoryLink.AllowAgentPush` is false for every new and existing link and needs a stored token. Another
URL and removing the token turn it off. A delivery stores the URL it was made for and never goes to another one, and agents push neither to
the default branch of the link nor to the one the remote itself names ([0168](0168-agent-delivery-lifecycle-and-recovery.md)).

**The same commit every time.** The delivery stores the cleaned commit subject when it is created, and the commit id before the push. An
attempt after a crash therefore recognises its own commit at the remote head, even when the base has left the clones.

**Rules in one place.** `AgentDeliveryRules` and `CiPaths` are pure. The hand-over, both retries, the pipeline and the Worker call them, so
the Api and the Worker cannot disagree. Without agent push they refuse nothing.

**Attempts.** The message names the attempt, so an old message is ignored. A lost attempt starts the next one, at most three in a row, then
`Interrupted`. A manual retry starts that count again. A delivery that has not changed for longer than the longest attempt
(`AgentDeliveryTiming`) is stale: it blocks nothing and can be retried.

**Ports.** `IDeliveryChangeBuilder` turns the stored proposal into net changes (it needs the edit rules of Domain.Impl).
`IRepositoryWriter` reads one remote head and pushes one commit to one branch. `IPullRequestClient` ensures one pull request. All of them
answer with codes whose texts are fixed in the domain.

**Approval.** `ApproveAgentRunProposal`, a 501 since the design phase, is removed: the approval is the review of the pull request.
`RetryAgentRunDelivery` is new, so the API still has 69 operations.

Smaller choices:

- A URL change turns agent push off even when the same request sends `true`. A client may only repeat what it read, so allowing another
  repository is a request of its own.
- A change of the switch alone is saved without a sync: the content of the repository did not change. The exception is switching it on while the
  default branch of the remote is unknown (ADR 0168).
- A message that never arrived counts as an attempt. Sending it again without an end would refuse the hand-over for as long as the broker is
  down.
- A delivery whose branch became the default branch while the agent worked is created and then fails visibly.
- `RepositoryLinkId` has no foreign key: the delivery is history and outlives the link.
- The delivery event is raised for status and failure code only, not for the start of an attempt or the saved commit id.

## Options considered

- **States on `AgentRun`.** Rejected: a finished run would change again, and a failed push would look like a failed run.
- **A child entity of the run.** Rejected: both would share one concurrency token, and the Worker writes the delivery while people act on the
  run.
- **Holding the task in Doing until the pull request exists.** Rejected: the board would depend on an external service.
- **A second credential for writing, or a permission check when the switch is turned on.** Rejected: one token is what the hosts give, and
  the only honest check is a write.
- **Keeping the approval operation beside the pull request.** Rejected: two approvals of one change.

## Consequences

- TaskPilot can write to a customer's repository. The switch, the branch rule, the CI file rule and the transport of ADR 0165 limit it to one
  new commit on a branch that is not the default one.
- The repository's own CI may run on the push, before anyone reviewed the code. The settings text must say so.
- A new run waits until the last agent commit of its branch is synced, otherwise it would start from an old base and end in a conflict.
- The patch stays downloadable in every case.
- One migration: `agents."AgentDeliveries"` with checks for the data of each status, `AllowAgentPush`, `RemoteDefaultBranch`, activity types 23 and 24.
