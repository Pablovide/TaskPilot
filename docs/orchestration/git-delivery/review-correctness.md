# Cross-review B: correctness (cycle 1)

Reviewed `51fc462..0f948b9`. No product code was changed. Throwaway tests were deleted before this commit; what they printed is quoted here.

**Count: 0 blocker, 1 major, 6 minor, 4 note.**

The core holds: I found no way to get a second commit, a second pull request or a commit that differs from the reviewed patch. The major finding
is the way out of a `Conflict`: following the text on the screen ends in the same `Conflict` again.

## Verdict per letter

| | Verdict | Evidence |
|---|---|---|
| (a) Idempotency | Holds with one Worker | Traced every step of `AgentDeliveryService.DeliverAsync` against the save that follows it. Start, commit id, Pushed and the result are separate saves under `xmin`. A lost attempt stops in `SaveCommitAsync` or `RecordPushedAsync`. Two Workers: see CB-10 |
| (b) Pushed = approved | Holds; refuses too much in one case | The stored patch is rendered again and compared byte for byte, then the old bytes are compared with the blob. A byte order mark survives, because the strict UTF-8 reader keeps it as text. Structure changes are refused: CB-3 |
| (c) Conflicts | Detection holds; the way out does not | Head read in the same advertisement as the command; a refused ref is explained by a second read. CB-1, CB-2 |
| (d) Pre-checks | No permanent lock found; two gaps | Lost message, broker down, failed sync, unlink, archive and restore all end or have a way out. Gaps: CB-4, CB-5 |
| (e) Visible final state | Mostly | All 20 failure codes are in the domain, in the web type and in `DELIVERY_FAILURE_TEXT`. CB-1, CB-2, CB-6 |
| (f) Push off | Holds, with one more query on three reads | The pre-check reads nothing without the switch; the CI rule is off; no golden prompt file is in the diff and the Domain suite passes. CB-8 |
| (g) Migration | Holds | See "What I tried that held" |
| (h) Tests, CI, documents | One gap in CI, two documents | CB-7, CB-9, CB-11 |

## Findings

### CB-1 (major): "Run the agent again" after a Conflict ends in the same Conflict

- **Where:** `src/TaskPilot.Domain.Impl/Agents/Deliveries/AgentDeliveryService.cs:321` (`MarkConflict`, no sync);
  `web/src/lib/api/delivery.ts:18` (the text); `AgentDeliveryRules.CheckNewRun` (does not refuse).
- **Scenario:** a person pushes to the working branch after the last sync. The delivery ends as `Conflict`. The clone still has the old head, and
  nothing queues a sync: only a push, a move to Done and "Sync now" do. The user does what the text says. The hand-over is accepted, the run
  resolves the same old base, spends its tokens, and ends as `Conflict` again, every time, until somebody happens to sync.
- **Verified:** probe with `DeliveryHarness`, a foreign head on the branch and two runs one after the other:

  ```
  1: Conflict BranchMoved; sync messages=0; link=Succeeded
  new run allowed: True
  delivery Conflict BranchMoved base aaaaaaa
  delivery Conflict BranchMoved base aaaaaaa
  sync messages=0
  ```

  The harness gives both runs a fixed base. That a real run also gets the old base follows from `RepositoryFileReader.ResolveBaseAsync`, which
  reads the clone only.
- **Why the tests miss it:** `web/e2e/api-delivery.spec.ts:196` posts `/repository/sync` itself before the second run. The UI spec only checks the text.
- **Smallest fix:** queue the sync in the save that records `Conflict` (`QueueSyncAsync` exists; it needs the project loaded again, and the retry
  loop of `RecordPushedAsync`). A new run must also wait for that sync, or a quick user still gets the old base: refuse it while the newest delivery
  of the task is a `Conflict` newer than `LastSyncedAt`. Remove the manual sync from the e2e test, so that it proves the way out.
- Related: a `Succeeded` run has no Retry button, so "run again" really means moving the task back to Doing and handing it over. The text could say so.

### CB-2 (minor): a commit that arrived, but whose answer was lost, is reported as "no pushed commit"

- **Where:** `web/src/lib/api/delivery.ts:122`; `AgentDeliveryMappings.ToDto` hides the commit id while `PushedAt` is null.
- **Scenario:** the host takes the commit, then the answer is lost and the next look at the head fails too. The delivery is Failed
  (`TimedOut`, `NetworkError` or `Interrupted`) with the commit on the remote. The proposal says "This change has no pushed commit. You can apply the
  patch yourself." A new run is allowed, starts from the old base and must end as `Conflict`, then CB-1.
- **Verified:** probe: `Failed TimedOut pushedAt= remote has commit=1 syncs=0`, `new run allowed: True`. "Retry delivery" does repair it.
- **Smallest fix:** for these three codes say that the commit may have arrived and that "Retry delivery" finds out. ADR 0168 names the same effect
  only for a stale delivery; add this case.

### CB-3 (minor): a file that becomes a folder, or the reverse, is approved and can never be delivered

- **Where:** `src/TaskPilot.Infrastructure.Impl/Git/Push/DeliveryTree.cs:50` and `:96`, against `EditSet.Apply`, which accepts it.
- **Scenario:** delete `util`, create `util/index.txt`; or delete `dir/a.txt` (the only file) and create `dir`. The pipeline accepts the edits, the
  reviewer approves the patch, the delivery fails as `PatchMismatch`, and each retry fails the same way. The text ("would differ from the reviewed
  patch") is not true: the patch is valid.
- **Verified:** probe: `pipeline accepts=True`, `tree built=False` for both. `git apply --index` takes both patches. An edit of a symbolic link is
  also accepted by `EditSet` and refused by the writer; that refusal is right, but it comes after the approval.
- **Smallest fix:** refuse these in `EditSet` when the change will be pushed, as for CI files, so that the implementer gets it as feedback. Allowing
  them in `DeliveryTree` (apply the deletes first, look at the evolving tree) is the larger fix.

### CB-4 (minor): the "delivery in progress" check looks only at the newest delivery of the task

- **Where:** `src/TaskPilot.Domain.Contracts/Agents/Deliveries/AgentDeliveryRules.cs:61`; `CheckRetry` does not ask whether a newer run exists.
- **Scenario:** run 1 failed to deliver, run 2 has finished. `RetryAgentRunDelivery` on run 1 is accepted. Delivery 1 is Pending again, and a
  hand-over is not refused, because only delivery 2 is read. The new run starts from a base that is about to change. The older change can also be
  pushed in place of the newer one. Only through the API: the page offers the retry of the newest run only.
- **Verified:** probe: `retry of the older one: True`, `older=Pending open=True; new run allowed=True`.
- **Smallest fix:** answer `DeliveryNotRetryable` when the delivery is not the newest of its task.

### CB-5 (minor): a new repository URL keeps the link id, so an old delivery can be retried against the new repository

- **Where:** `AgentDeliveryService.cs:154` and `AgentDeliveryRules.cs:94` compare link ids; `RepositoryLink.Update` changes the URL of the same link.
- **Scenario:** a delivery is Pushed and its pull request failed. The project gets another URL on the same host, and push is switched on again. The
  retry skips the push and asks for a pull request in the new repository, for a commit that was never sent there. Normally the host refuses it. If
  that repository has a branch of the same name, a pull request with this run's text is opened for somebody else's commits, and the task says Delivered.
- **Verified:** probe: `retry allowed=True; pull request asked on https://github.com/org/other.git; pushes=1; Delivered`.
  A delivery that is not pushed yet is safer: the new repository does not have the base. I did not run that case.
- **Smallest fix:** do not refuse by URL, because a renamed repository needs exactly this retry. For a retried `Pushed` delivery read the head first
  (`ReadHeadAsync`) and go on only when it is the saved commit.

### CB-6 (minor): a new run hides the unfinished delivery of the run before

- **Where:** `web/src/components/task/AgentRunPanel.tsx:161` shows only the newest pipeline run.
- **Scenario:** run 1 is Pushed without its pull request. The user starts run 2, which is cancelled, escalates or fails. The delivery line and the
  "Retry delivery" button of run 1 are gone from the page, and the pushed branch stays without a pull request. The timeline still shows the failure.
- **Verified:** by reading only.
- **Smallest fix:** when the newest run has no delivery, show the line of the newest delivery of the task as well. The run list already has it.

### CB-7 (minor): no PostgreSQL test runs in CI

- **Where:** `.github/workflows/ci.yml:25` runs `dotnet test` without `TASKPILOT_PG_TEST`, so every `PostgresFact` is skipped.
- **Effect:** the CHECK constraints against the domain, one delivery per run, the flow on `xmin` and the board query count are never tested there. The
  switch is older than this batch, but this batch relies on it for its database rules. The e2e job covers only part of it.
- **Verified:** my run without the variable: 1210 passed, 39 skipped. With a PostgreSQL 17 of my own: all 29 pass.
- **Smallest fix:** a `postgres:17-alpine` service and the variable in the backend job.

### Notes

- **CB-8:** with push off the board (`BoardReadStore.cs:78`), `GetAgentRun` of a succeeded pipeline run and `ListTaskAgentRuns` each run one query more
  than before. It is constant, and G7 forbids only one per card, but the brief's "number of queries unchanged" is not literally true.
  The board query also loads every delivery of the project and picks the newest in memory.
- **CB-9:** `docs/architecture/agents/analyst.md:76` still says "Agents never write to Git (ADR 0009)", which is superseded.
- **CB-10:** with two Worker processes and a duplicate message, both can be in the pull request step at once. The host refuses a second pull request
  and the client then finds the first. Two comments are possible, since find and add are two requests. `git.md` allows one Worker only. By reading.
- **CB-11:** the page blocks a new run on an open delivery for 50 minutes (`DELIVERY_STALE_MS`), the server for 12 with the default options. It only
  shows while no Worker is running, because the sweep renews or ends the delivery otherwise.

## What I tried that held

| Attempt | Result |
|---|---|
| Crash between any two saves; message twice; sweep during a push | By reading, and by the existing crash tests, which pass |
| Commit id changes between attempts (title, `Git__CommitEmail`, time zone, precision) | Stored subject and date; a saved id is looked up at the remote first |
| Sync that fetched before the push but ends after it; queued sync used for the push | `MarkSyncQueued` makes the old report stale; the shared `xmin` row decides |
| Archived during the delivery, then restored | Failed with a code; the sync state goes stale, then "Sync now" works |
| Push off after a push, on again before the sync | The new run is refused again until the sync |
| CRLF, byte order mark, missing last line end, executable bit, folder that loses its last file | Read in code; the writer tests cover them and pass |
| `db/init` twice on an empty database; schema of `51fc462`, then the new script | No error; the dumps of both schemas are identical. The old database had no rows, so the default of `AllowAgentPush` on existing links is by reading |
| Delete behaviour | `NoAction`, as for `AgentRuns`; no code deletes a task or a project |

## Commands

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings |
| Domain tests | 2695 passed |
| Api tests, no PostgreSQL | 1210 passed, 39 skipped |
| Api tests named `Postgres`, live PostgreSQL 17 | 29 passed |
| `npm run typecheck` | clean |
| `logic.spec.ts` | 193 passed, with a temporary config without the global setup, which needs the stack |

## Not checked

- The compose stack and the Playwright specs that need it, the delivery specs included: **not run**. I read `api-delivery.spec.ts` and part of `delivery-ui.spec.ts`.
- `dotnet format`, web lint and web build: not run.
- Real GitHub, GitLab and Bitbucket behaviour. The adapters were read, not compared with the vendors' documentation.
- Transport and secrets: the other review.
