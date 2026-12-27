# ADR 0168 - Agent delivery: lifecycle, idempotency and recovery

- Status: Accepted
- Date: 2026-12-27
- Implements: G1, G3, G7 and C5 to C9, C15 of the git delivery batch (`docs/orchestration/git-delivery/contract.md`)
- Amends: [0127](0127-agent-handover-service.md), [0141](0141-pipeline-retry.md) and
  [0160](0160-every-move-to-done-queues-a-repository-sync.md) (pre-checks of a new run while agent push is on)
- Relates to: [0103](0103-repository-link-rules-and-sync-state.md), [0107](0107-repository-clone-store-and-sync-worker.md),
  [0159](0159-post-commit-messages-of-in-process-handlers.md), [0164](0164-agents-deliver-to-git.md),
  [0165](0165-push-from-the-shallow-clone.md)

## Context

A delivery changes two systems that share no transaction with TaskPilot's database: the Git remote and the API of its host. The Worker can
die between any two steps, a message can be lost or arrive twice, and people change the project meanwhile. The result must still be one
commit and one pull request, or a visible failure, and a dead delivery must never lock a task.

## Decision

**Creation.** `CreateDeliveryOnRunSucceeded` adds the `AgentDelivery` in the unit of work that finishes the run and gives `DeliverAgentRun`
to the after-commit collector. The task moves to Review in that same save and never waits for the delivery.

**One attempt, one scope.** `AgentDeliveryService` saves after every external effect:

1. Load the delivery. Another attempt number, or a delivery that is not open, means an old message: ignore it.
2. Save the start of the attempt. Two workers with the same message meet here, and the concurrency token lets one through.
3. Check the project again (C8).
4. With a saved commit id, read the remote head first. Equal means already pushed (C15).
5. Otherwise build the changes and push. When the base looks missing, build once more after three seconds. The writer calls back with the
   commit id, which is saved before anything is sent (C4). Then the project is read once more, and a change stops the push (SA-3).
6. Discard the loaded rows, load again, and save the result and the queued sync together: Pushed (C5) or Conflict. A lost race is repeated
   up to five times.
7. Check the project again, ensure the pull request, save Delivered.

**A started attempt is never continued.** When its message comes back, `Interrupt` starts the next attempt with a new message. After three
in a row the delivery stops as `Interrupted`. Lost messages, crashes and exceptions all count, so every loop ends.

**The sweep** runs in the Worker at start-up and at the interval of the agent run sweep. It does the same for an open delivery that has not
changed for `AgentDeliveryTiming.StaleAfter`.

**A business failure ends the attempt with a code.** The person retries it (`RetryAgentRunDelivery`) or starts a new run.

The state diagram, the sequence and the table of crash points are in
[agent-delivery.md](../architecture/state-machines/agent-delivery.md).

**New runs wait.** With agent push on, a hand-over and a run retry are refused with 409 while a delivery of the task is in progress, and
while the last agent commit of the branch, or the conflict that ended the newest delivery of the task, is newer than the last sync. These checks come after `Projects.RepositoryNotSynced`. The default
branch as working branch is a 400 in the hand-over, before its 409s. With agent push off nothing is read and nothing is refused.

**A conflict queues a sync (CB-1).** The clone does not have the commit that moved the branch. Without the sync a new run would start from the
same old base, spend its tokens and end as `Conflict` again. The new run waits for that sync with the existing code
`Agents.DeliveredCommitNotSynced`. The ways out are the same as after a push: the sync succeeds, "Sync now" (also when the sync failed or its
message was lost), agent push off, another repository.

**A delivery belongs to one repository address (CB-5, SA-1).** A link keeps its id when its URL changes, so the delivery stores the URL of the
link at the moment the run succeeded. The delivery retry (`Agents.PushNotEnabled`) and the re-check of the Worker (`PushNotAllowed`) need the
same id and the same URL. The permission to push was given to one repository, and a delivery never follows the link to another one.
A renamed repository looks the same as a replaced one, so its old deliveries cannot be retried either. The way out is a new run, or a pull
request by hand from the branch that was pushed.

**Both default branches are refused (SA-2).** `RepositoryLink.DefaultBranch` is what a person typed. The branch that HEAD of the remote names can
be another one, and the host merges into that one. Each successful sync stores it as `RemoteDefaultBranch`, and a new URL drops it. The
hand-over, the run retry, the re-check and the writer refuse both names. The value is unknown on a link from before this batch, and when the remote does
not say it. While it is unknown only the name of the link counts, so branch protection on the host is still advised. Switching agent push on queues a sync
when the value is unknown.

**The last look is right before the send (SA-3).** The writer may wait minutes for the lock of the link while a sync runs. In that time somebody may
switch agent push off, remove or replace the token, archive the project or change a default branch. After the commit id is saved, still
under the lock, the project is read in a scope of its own (this unit of work would answer with the project it already tracks), and the re-check
runs on it. A replaced token is `PushNotAllowed`: the one in the request is no longer the one of the link, and a retry uses the new one.
Nothing is sent, and the delivery is Failed without `PushedAt`. A change in the moment between this read and the send is not seen.

**Only the newest delivery of a task can be retried (CB-4).** The retry of an older one could put an older change on top of a newer one, and a
hand-over looks only at the newest. The answer is `Agents.DeliveryNotRetryable`.

**A path is a file or a folder (CB-3).** The writer refuses a commit in which one path is both, although the patch is valid. When the change will be pushed,
`EditSet` refuses this in the implementer's answer, together with the CI files, so that the agent corrects it before a person approves it.
It compares only the paths of the change itself.

Smaller choices:

- The re-check refuses the target branch of the delivery as well as the current default branch. When the default branch was changed after the
  run, the old one is still a branch the agent was never meant to write to.
- The re-check includes the host allow-list (`HostNotAllowed`), which may have changed since the link was made. Archived, no link, another
  link, push off and no credential all end as `PushNotAllowed`.
- The re-check runs a second time before the pull request. A token must not be used after someone switched agent push off.
- A sync that is already Queued is used and gets no second message, but its row is written all the same. A sync that starts at that moment then
  loses or wins the race visibly. A running sync is always replaced, because it may have fetched before the push.
- `PushedAt` is read after the project is loaded, so it is never later than the end of a sync that contains the commit.
- Saves that record a known external result ignore the stop of the Worker. A failure that a port reports while the Worker stops is not
  recorded: the message stays unacknowledged and the next worker continues.
- The pull request step has its own limit (`PullRequestLimit`). Reaching it is `PullRequestUnavailable`, not an interruption.
- An error without a known code becomes `Unexpected`; its text is dropped, because it could repeat what the remote sent.
- The builder reads the clone without its lock, so a sync that swaps the folder at that moment looks like a missing base. That is why
  `BaseNotAvailable` is only believed the second time.
- A disk error of the Worker's machine is an exception, so it interrupts the attempt and is not recorded as a failure of the remote.
- With the largest sync and push timeouts an attempt can outlast RabbitMQ's consumer timeout of 30 minutes. The broker then closes the
  channel and delivers the message again while the first handler still runs. `AgentDeliveryConsumer` handles one delivery at a time per
  process, across channels, as `RepositorySyncConsumer` does. The second message waits until the first handler has ended, finds a finished
  delivery or another attempt number, and is ignored. This gate is per process: with a second Worker process, the attempt number and the
  concurrency token decide, and the first handler writes nothing more after it lost.
- The consumer makes three passes with a pause, as in ADR 0107, and then dead-letters the message. That happens only when nothing can be
  saved, and the sweep recovers the delivery later. An unknown delivery id is dead-lettered too.

## Options considered

- **Continue a started attempt.** Rejected: nobody can tell whether its worker is dead or slow, and two workers would act as one.
- **An outbox table for the messages.** Rejected: the sweep already recovers a lost message, as for runs (ADR 0159).
- **Automatic retries of business failures.** Rejected: most need a person (a permission, a moved branch). Short network errors are
  retried inside the push.
- **Record Pushed on the rows loaded before the push.** Rejected: the push takes minutes, and any sync or settings change in that time would
  lose the save.
- **Compare the remote head before the pull request of a retried delivery, and accept a renamed repository.** Rejected: a head that moved on does
  not tell whether it contains our commit, so the check would stop normal cases or let another repository through.
- **A new link id for every URL change.** Rejected: the clone, its folder and the sync messages are tied to the id.
- **A lock in the database for the whole attempt.** Rejected: it would be held during network calls.

## Consequences

- A crash at any point ends with one commit and one pull request. `ACrashAtEveryPointEndsWithOneCommitAndOnePullRequest` proves it per point.
- A lost message is found only after `StaleAfter`, the longest attempt plus a margin. Until then the task refuses a new run.
- A delivery that waits in the queue longer than `StaleAfter` is counted as lost, and its old message is ignored when it arrives.
- When a worker dies right after the push and a person pushes on top before the next attempt, the delivery ends as `Conflict`, although the
  agent's commit is in the branch.
- A stale delivery blocks nothing. If its commit had reached the remote unrecorded, a new run starts from the old base and ends as `Conflict`.
- The same holds when the host took the commit, its answer was lost and the next look at the head failed too (`TimedOut`, `NetworkError`,
  `Interrupted`). The delivery is Failed without `PushedAt`, although its commit may be on the remote. "Retry delivery" finds it there and goes on.
- A delivery retry and a hand-over at the same instant can both pass their checks. The later push then ends as `Conflict`; nothing is lost.

## Known limits

- With agent push off, the board, a succeeded pipeline run and the run list each run one constant query more than before (CB-8, accepted).
- Only one Worker process is supported (`git.md`). With two and a duplicate message, a pull request could get the same comment twice (CB-10, accepted).
- `EditSet` cannot know that an edited file is a symbolic link, nor that a new path lies below a file that the change does not touch. The writer refuses
  both after the approval, as `PatchMismatch`.
- The URL is stored when the run succeeds, not when it starts. A URL that is changed and allowed again during a run gives that run a delivery for the
  new repository. It ends as `BaseNotAvailable` unless the new repository has the same base commit.
