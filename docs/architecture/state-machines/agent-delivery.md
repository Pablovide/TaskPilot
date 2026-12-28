# AgentDelivery state machine

Aggregate: `TaskPilot.Domain.Agents.Deliveries.AgentDelivery`, one per succeeded pipeline run of a project with agent push on. Decisions:
[ADR 0164](../../adr/0164-agents-deliver-to-git.md) (the aggregate) and
[ADR 0168](../../adr/0168-agent-delivery-lifecycle-and-recovery.md) (lifecycle and recovery).

## States

```mermaid
stateDiagram-v2
    [*] --> Pending : the run succeeds
    Pending --> Pending : StartAttempt, RecordCommit, Interrupt (attempt + 1)
    Pending --> Pushed : MarkPushed
    Pending --> Conflict : MarkConflict (the branch moved)
    Pending --> Failed : Fail, or the third Interrupt
    Pushed --> Pushed : FailPullRequest, Interrupt, Retry
    Pushed --> Delivered : MarkDelivered
    Pushed --> Failed : Fail (the project no longer allows it)
    Failed --> Pending : Retry, commit not on the remote
    Failed --> Pushed : Retry, commit on the remote
    Conflict --> [*]
    Delivered --> [*]
```

| Command | Valid in | Effect |
|---|---|---|
| `StartAttempt` | open, attempt not started | `AttemptStartedAt`; no event |
| `RecordCommit` | open and Pending | saves the commit id before the push; no event |
| `MarkPushed` | open and Pending, commit saved | Pushed, `PushedAt` |
| `MarkDelivered` | open and Pushed | Delivered; without a pull request only on a host without an adapter |
| `MarkConflict` | open | Conflict with `BranchMoved`; the same save queues a sync |
| `Fail` | open | Failed with a code |
| `FailPullRequest` | open and Pushed | stays Pushed, with a code |
| `Interrupt` | open | next attempt, or `Interrupted` after three in a row: Failed from Pending, a code on Pushed |
| `Retry` | Failed, Pushed with a code, or open and stale | next attempt; the automatic count starts again |

*Open* means Pending, or Pushed without a failure code. *Stale* means open and unchanged for longer than `AgentDeliveryTiming.StaleAfter`
(the longest attempt, which may first wait for a running sync, plus a margin). Every change of status or failure code raises
`AgentDeliveryStatusChanged`.

## Sequence

```mermaid
sequenceDiagram
    participant E as Run executor
    participant DB as PostgreSQL
    participant Q as agent-deliveries
    participant W as AgentDeliveryService
    participant G as Git remote
    participant H as Host API
    E->>DB: run Succeeded + task Review + delivery Pending (one save)
    E->>Q: DeliverAgentRun(id, attempt 1), after the commit
    Q->>W: message
    W->>DB: attempt started
    W->>W: check the project again
    opt a commit id is already saved
        W->>G: read the head of the branch
    end
    W->>W: build the changes, make the commit
    W->>DB: commit id
    W->>DB: read the project again, stop when it changed
    W->>G: push
    W->>DB: Pushed + sync Queued (one save)
    W->>Q: SyncRepository, after the commit
    W->>W: check the project again
    W->>H: find or create the pull request, comment when it is an older one
    W->>DB: Delivered
    W->>Q: ack
```

## Crash points

| The Worker dies | What is stored | What the next attempt does |
|---|---|---|
| Before the message is published | Pending, not started | The sweep starts attempt 2 with a new message |
| Before the commit id is saved | Pending, started | Builds and pushes |
| After the commit id is saved | Pending with the id | The head is not that commit: builds the same commit and pushes |
| After the push | Pending with the id | The head is that commit: records Pushed, no push |
| After Pushed is saved | Pushed, sync queued | Only the pull request. If the sync message was lost, the sync goes stale and "Sync now" queues it again (ADR 0103) |
| After the pull request | Pushed | Finds the pull request with the run id in its body |
| After the comment | Pushed | Finds the run id in the comments, adds none |
| After Delivered, before the ack | Delivered | The message is ignored and acknowledged |

The first to come back is normally the broker, which delivers an unacknowledged message again. `Interrupt` then starts the next attempt. The
sweep does the same when no message is left. Three attempts in a row that end this way stop the delivery as `Interrupted`.

## While a delivery is open

With agent push on, a new run of the task is refused:

| Situation | Answer | Ways out |
|---|---|---|
| A delivery of the task is open and not stale | 409 `Agents.DeliveryInProgress` | it ends, or it goes stale |
| The last agent commit on the branch is newer than the last sync | 409 `Agents.DeliveredCommitNotSynced` | the sync succeeds, "Sync now", agent push off, another repository |
| The newest delivery of the task is a conflict newer than the last sync | 409 `Agents.DeliveredCommitNotSynced` | the same |
