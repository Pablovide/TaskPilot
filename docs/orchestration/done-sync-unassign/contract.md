# Contract - Done sync, unassign on Backlog/ToDo, fixed app shell

Section 2 below is Pablo's text, verbatim. The lead amendments C1-C12 after it win where they settle or narrow an S item.

## 2. Fixed decisions (contract for all workstreams; do not revisit)

S1  Repository sync on Done.
    - Trigger: every transition of a task INTO Done (today only Review -> Done, by a human), in a
      project that has a repository link. Implemented as an in-process handler on
      `TaskStatusChanged` with `To == Done` (`QueueRepositorySyncOnTaskDone`) in the same unit of
      work as the move; the `SyncRepository` message is published AFTER the commit, never inside
      SaveChanges (messaging.md). If no generic after-commit publish mechanism exists for handlers,
      add one: a scoped `IPostCommitMessages` collector that handlers append to and that a
      decorator around the unit of work (never EfUnitOfWork itself, see section 0) flushes only
      after a successful commit (and discards on failure or rollback); reuse it wherever a service
      published after commit by hand only if the change is trivial, otherwise leave those call
      sites as they are (DECISION). ADR for the mechanism.
    - Coalescing: if the link is already Queued or Syncing (and not stale per git.md), nothing is
      queued; otherwise the link goes to Queued with the same domain command the manual sync uses.
      The HTTP rate limit of SyncProjectRepository does NOT apply to this internal trigger;
      coalescing is the only throttle (DECISION: many tasks closed at once produce one sync).
    - No link, archived project, or link with credentials removed: no-op, no error; the move to
      Done never fails or is delayed because of the sync (a sync failure only shows on screen 06).
    - Activity: new type `RepositorySyncRequested` (appended) on the task that triggered it, with
      `coalesced: true|false`; the project's sync status on screen 06 shows the usual states.
    - Reopening (Done -> ToDo/Backlog) triggers nothing.
S2  Unassign on Backlog / ToDo.
    - Rule: every transition INTO Backlog or ToDo leaves `Assignee = null`, whatever the source
      status and whoever moves it: human drag or Move to... menu (ReturnToBacklog, ReturnToToDo,
      manual promotion Backlog -> ToDo), the analyst's automatic promotion (PromoteToToDo), and
      the Done reopen. Implemented once inside the domain (`TaskItem` private `ClearAssignee`
      called from the transition path), not in the API, so every caller gets it.
    - Exception (Pablo's decision): the pipeline's missing-context escalation keeps today's
      behaviour: `EscalateForMissingContext` moves to Backlog and the hand-back handler reassigns
      the task to the human who delegated it, with the agent's question as the note. Implement it
      so the rule and the exception are explicit (e.g. the escalation path does not clear, or the
      handler re-assigns right after in the same unit of work; architect's call, DECISION), with
      tests for both.
    - Unassignment is recorded: new domain event `TaskUnassigned(from, by, reason: MovedToBacklog |
      MovedToToDo)` and activity type `Unassigned` (appended): "Unassigned Ada (moved to ToDo)". It
      is not a Reassignment (no note, no branch, not in the hand-over history). The working branch
      is kept.
    - Interactions to keep consistent (tests for each): ToDo -> Doing still needs an assignee, so
      the 3.3 "drop on Doing opens the assign dialog" flow becomes the normal path; hand-over to the
      agent from an unassigned ToDo task uses the existing first-assignment path; a blocked task
      moving back is unassigned too; moves with an active agent run stay refused (409, post-38 F3),
      so a run never loses its assignee; tasks with no assignee are unaffected (no event).
    - Board and detail UI: the optimistic move clears the assignee on the card immediately (cache
      helper), rolled back on error; the card shows the Unassigned avatar; the timeline shows the
      new line. If the confirmation dialogs for moves exist, add one sentence "The assignee will be
      removed" when the card has an assignee (no extra confirmation step).
S3  Docs and contract. task-status.md (rule, exception, new event and choreography row for S1),
    git.md (Done trigger and coalescing), messaging.md (after-commit collector), activity.md (two
    new types), rule-coverage.md, the ADRs (new ones and any amended: the transition ADRs of
    post-38-fixes, the hand-back ADR of 3.8), docs/api (activity type enum values; GetTask /
    board responses unchanged in shape), re-bundled, lint 0/0, fixture regenerated, parity green.
S5  Fixed app shell: the side navigation never scrolls away (Pablo, 27/12: in the task views, when
    the page content is taller than the side navigation, the whole page scrolls and the navigation
    is lost).
    - Reproduce first on the current code: Playwright at 1440x900 and 1280x800, a task detail with
      long content (many comments, activity entries, an expanded proposal diff), the board with
      long columns, project settings and admin; scroll to the bottom of the content and record
      which element scrolls (document/body vs `main`) and where the sidebar ends up. Record the
      cause in the report (typical suspects: a `min-h-screen`/`min-h-full` wrapper instead of a
      fixed-height one, a page root with `h-screen`/`100vh` inside `main`, `overflow` reset on a
      wrapper, the collapsible sections or the diff viewer breaking the height chain with
      `min-height: auto` on a flex child, the StatusMessage provider or a dialog portal adding a
      wrapper, body/html rules in globals.css).
    - Target behaviour, for every page inside the (app) layout: the document never scrolls; the
      shell is exactly one viewport tall (`h-dvh` with an `h-screen` fallback); the sidebar is
      full-height and stays in place, with its own internal scroll for a long project list (as
      today); only the main content region scrolls (vertical, and horizontal only where a page
      needs it, e.g. the board columns, which keep their own horizontal scroll); the page header
      may stay sticky at the top of the content region if it already is, otherwise unchanged.
      Fix it once in the shell and in the offending page roots (flex children get `min-h-0` /
      `min-w-0` where the height chain needs it); no per-page `position: fixed` hacks and no
      JavaScript scroll handling.
    - Side effects to check: the task detail side panel keeps scrolling with the content (it is not
      a second fixed column unless it already is: DECISION), dialogs and toasts still overlay
      correctly, anchor links (activity -> comment) and `scrollIntoView` still scroll the content
      region, keyboard focus moving into a collapsed or off-screen section scrolls it into view,
      the login page (outside the shell) is unchanged, no layout shift at 1280 wide.
    - Tokens only, no arbitrary values; docs/design/components.md gets one line on the shell
      scrolling rule.
S4  Tests (no new packages).
    - Domain.Tests: every transition into Backlog/ToDo clears the assignee and raises
      TaskUnassigned exactly once; no event when already unassigned; escalation path keeps the
      hand-back; Done/other transitions keep the assignee.
    - Domain.Impl unit tests: S1 handler (link/no link, archived, Queued/Syncing coalescing, stale
      re-queue, message published only after commit and not on rollback), the collector, the
      analyst promotion now unassigning, the hand-back exception, activity handlers.
    - API E2E (web/e2e/api-done-sync-unassign.spec.ts, e2e override, outbound network as in 3.5b
      or NOT RUN for the sync part): Review -> Done queues a sync and the link reaches Succeeded;
      closing two tasks quickly produces one sync (coalesced entry); project without repository ->
      Done works, no sync; each move into Backlog/ToDo returns the task unassigned with the
      activity line; the stub missing-context scenario returns the task to Backlog assigned to the
      delegator.
    - UI E2E: drag an assigned card to ToDo -> card shows Unassigned at once and after reload;
      drag to Doing opens the assign dialog.
    - Shell E2E (web/e2e/shell-scroll.spec.ts): on the task detail with long content, the board,
      project settings and admin, at 1440x900 and 1280x800: after scrolling the content region to
      the bottom, `document.scrollingElement.scrollTop === 0`, the sidebar's bounding box still
      starts at y = 0 and its last nav item is visible, and the content region's scrollTop is > 0;
      the activity -> comment anchor still brings the comment into view. The spec fails on the
      code before the fix (record it in the report).
    - Screenshots 1440x900 to docs/orchestration/done-sync-unassign/screens/: card unassigned after
      a move, the timeline lines, and the task detail scrolled to the bottom with the sidebar
      visible.
    - Whole existing suite green; assertions that expected the assignee to survive a backwards move
      are updated and listed in the report.

## Lead amendments (phase 1)

- **C1 (base, ADR range).** `feat/postgres` and `feat/claude-code-provider` are both merged: `main` @ be59d00 is the base and runs
  on PostgreSQL. The last ADR is 0157, so this batch starts at **0158**: WS0 0158-0159, WS1 0160, WS2 0161 (only if needed). The
  prompt's numbers 0157-0160 are shifted by one.
- **C2 (activity types: BLOCKED).** The prompt assumes that new activity types are appended enum values without a schema change.
  They are not: `ActivityEntryConfiguration` calls `HasEnumCheck<ActivityEntry, ActivityType>("Type")`, so the enum generates
  `CK_ActivityEntries_Type CHECK ("Type" IN (0..20))` in the model snapshot, the migration and `db/init/010-schema.sql`. Value 21 or
  22 fails the INSERT (and with it the whole move) and makes `HasPendingModelChanges` true. Section 0 forbids the migration and
  says to record it as BLOCKED. Therefore, in this batch:
  * `ActivityType` is NOT changed. No `Unassigned`, no `RepositorySyncRequested`, no handler that writes them, no API enum value,
    no activity.md row, no web timeline line, no test or screenshot of those lines.
  * No substitute either: do not write another type in their place, do not add fields to `StatusChanged` data, do not touch or
    bypass the CHECK.
  * Everything else of S1 and S2 is built, including the domain event `TaskUnassigned` (raised, with no activity handler yet).
- **C3 (a Done move never fails because of the link).** The handler changes the `RepositoryLink` in the move's unit of work, and
  the link has its own concurrency token (ADR 0103, 0154). A parallel link write (another Done move, a manual Sync, the Worker)
  would make the save fail and the move answer 412. `TaskCommands.MoveAsync` therefore retries on
  `ConcurrencyErrors.PreconditionFailed` from the SAVE: discard, reload through the guard with the same expected version, apply
  again, at most 3 attempts. A task that really changed is refused by the guard at the reload (412, as today); a link that changed
  is now Queued or in a final state and is judged again. Owner: WS1.
- **C4 (collector semantics).** Pending messages are taken and cleared before they are published; discarded when the save throws,
  returns a failure, or `DiscardChanges` is called. Publishing runs after the commit, not on the request token, with its own limit of
  2 seconds in total. A publish that fails or times out is logged as a Warning (no payload secrets) and never changes the result of
  the save. The link then stays Queued and recovers through the existing stale rule (`syncStale`, ADR 0103).
- **C5 (credentials).** `Credential == null` also means "public repository", so it cannot be told apart from "credentials removed".
  A link without a credential IS queued; if the host needs one, the sync fails on screen 06 and the move is unaffected.
- **C6 (time and staleness).** The handler uses the event's `OccurredAt` as `now` (the domain reads no clock) and
  `RepositorySyncTiming.StaleAfter`. Coalescing = the condition of `ProjectRepositoryService.SyncAsync`.
- **C7 (escalation exception).** `EscalateForMissingContext` does not clear the assignee and raises no `TaskUnassigned`; the hand-back
  handler then reassigns as today. Clearing first would break `Reassign` (it needs an assignee and records from -> to). With no
  delegator the task stays with the agent, as today. The rule and the exception are explicit in the code of the transition path.
- **C8 (event order).** `TaskStatusChanged` first, then `TaskUnassigned`, same `OccurredAt` and actor.
- **C9 (existing call sites).** `ProjectRepositoryService` and the agent services keep publishing by hand: they need the publish
  outcome (`NetworkError` on the link, the run answer). Not moved to the collector.
- **C10 (S5 hypothesis, to be verified, not assumed).** `main` is `overflow-auto` but not positioned. `sr-only` elements and other
  `position: absolute` descendants then have the initial containing block as their containing block, are not clipped by `main`, and
  extend the document: a long timeline or diff makes the document scroll although the shell is `h-screen`.
- **C11 (dialog sentence).** The only move dialog is the score dialog (Backlog -> ToDo without a score). It gets "The assignee will be
  removed." when the card has an assignee. No new dialog.
- **C12 (observing "one sync" without the activity entry).** The coalescing spec proves it from the link state or the Worker, not from
  a timeline line.
