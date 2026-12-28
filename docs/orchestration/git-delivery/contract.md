# Agents deliver to Git: contract

Section 2 of Pablo's prompt, verbatim, then the lead's amendments (C1 onwards). Where they differ, the amendment wins.

## 2. Fixed decisions (contract for all workstreams; do not revisit)

G0  Spike first, alone, before anything else is designed on top of it.
    - Question: can LibGit2Sharp 0.32.0 create a commit in the bare depth-1 clone and push it with a
      custom smart subtransport that implements receive-pack?
    - Prove it with an automated test against a local HTTPS Git server with receive-pack
      (`git http-backend` or equivalent, in-process or in a container), for: a new branch from the
      base commit; a second commit on an existing branch; a rejected non-fast-forward.
    - Plan B if a shallow push cannot work: for the delivery only, fetch the one branch with full
      history into a temporary bare repository, inside the existing size and time limits, commit and
      push from there, then delete it. Plan C if LibGit2Sharp cannot push through the custom
      transport at all: create the commit through each host's REST API with the same rules. Take
      the first that works, record the evidence of the discarded ones in ADR 0165. The git binary
      in the product images stays rejected.

G1  Domain: the delivery.
    - New entity `AgentDelivery`, one per succeeded Pipeline run that must be delivered, owned by the
      Agents module (own aggregate or child of AgentRun: architect's call, DECISION; the run's
      states do not change and a delivery problem never changes a Succeeded run).
    - Data: run, task, project, repository link id, branch, target branch, base commit, commit sha?,
      pull request number?, pull request URL?, status, failure code?, attempt, timestamps.
    - Status: `Pending -> Pushed -> Delivered`; `Conflict` and `Failed` from Pending or Pushed.
      Pushed means that the commit is on the remote and the pull request is still to do.
      Delivered without pull request data is valid only for a host without an adapter (G5).
    - Created in the unit of work that finishes the run as Succeeded, by an in-process handler, when
      the project's link has agent push enabled (G2). The message `DeliverAgentRun(deliveryId,
      attempt)` goes out through IPostCommitMessages; a sweep republishes a stale Pending or Pushed
      delivery (lost message, Worker restart), as the agent-run sweep does.
    - The task still moves to Review when the run succeeds, as today; the delivery follows within
      seconds and its result shows on the task (DECISION: holding the task in Doing until the pull
      request exists would couple the board to an external service).
    - Not enabled, or no link: no delivery; the behaviour of today, with the downloadable patch.
    - The patch stays downloadable in every case.

G2  Permission to write, per project.
    - `RepositoryLink.AllowAgentPush` (bool, default false, also for every existing link). It needs
      a stored credential: enabling it without one is refused with a new error. Changing the
      repository URL or removing the credential turns it off.
    - Whoever can edit the repository link today can change it. The same token reads and writes; no
      second credential. Nothing verifies the token's permissions in advance (DECISION: the only
      honest check is a write); the first delivery reports a missing permission clearly.
    - The hand-over dialog says what will happen: "Changes will be pushed to <branch> and a pull
      request will be opened" or "Changes stay in TaskPilot as a patch".

G3  Branch rules (domain, checked at hand-over, at retry and again by the writer).
    - With agent push enabled, the working branch must differ from the link's default branch,
      compared exactly (new error, 400). Without it nothing changes.
    - The branch may already exist: the user chose it. When it is in the synced branch list, the
      dialog adds "The agent will add commits to this existing branch".
    - A task keeps its branch: a later run of the same task adds a new commit to it.
    - While the task has a Pending or Pushed delivery that is not stale, hand-over and run retry are
      refused (409, new error): a new run would start from a base that is about to change.
    - After a push the clone does not have the new commit yet. A delivery that pushed queues a sync
      with the internal trigger of ADR 0160. Hand-over and retry are refused (409, new error, "The
      repository is syncing the last agent commit") while that branch's last delivered commit is
      newer than the last successful sync; the UI shows the reason and the sync state. Without this
      rule a run would work on an old base and always end in Conflict.

G4  Commit and push (`IRepositoryWriter`, Worker only).
    - Input: project, link, base commit, branch, the validated edits, commit metadata. Output: the
      commit sha or a typed failure.
    - Build the tree from the object database: read the base files, apply the stored edits with the
      existing EditSet code, and check that the rendered diff equals the proposal's stored patch
      (otherwise Failed, nothing pushed: what the reviewer approved is what is delivered). Keep file
      modes; new files 100644. No checkout, no filters, no hooks, no submodules, no LFS.
    - The base commit is looked up in the current and the previous clone. In neither -> Failed with a
      reason that tells the user to run the agent again.
    - Exactly one commit per run, parent = base commit. Author and committer `TaskPilot Agent`
      with `Git__CommitEmail` (default `agent@taskpilot.invalid`). Dates = the proposal's
      `CreatedAt`, so that the sha is DETERMINISTIC: a retry after a crash computes the same
      commit, finds it at the remote head and continues with the pull request instead of pushing
      twice.
    - Message: `<TASK-KEY>: <task title>`, blank line, `Agent run: <id>` and `Model: <model>`. Title
      on one line, control characters removed, subject at most 72 characters.
    - Before pushing, read the remote head of the branch:
      * branch missing -> create it at the new commit;
      * head = base commit -> fast-forward;
      * head = the computed commit -> already pushed, continue;
      * anything else -> Conflict, nothing is pushed.
      The server's own old-value check covers a race; a rejected update is Conflict too.
    - Limits: `Git__PushTimeoutSeconds` (default 120), the existing size limits, two retries for
      network errors only.

G5  Pull request (`IPullRequestClient`, one adapter per host, chosen by the link's host).
    - github.com, gitlab.com, bitbucket.org. API base addresses are constants in code (section 2 of
      each vendor's official docs; read them, do not write the endpoints from memory). Any other
      allow-listed host: push only, Delivered without pull request, and the UI says so.
    - Find an OPEN pull request with this source branch and target = the default branch. Found ->
      reuse it (the new commit is already in it) and add one comment naming the new run. Not found
      -> create it. A closed or merged one is never reopened: create a new one.
    - TaskPilot never merges, approves, closes, assigns reviewers, labels or edits a pull request it
      did not create in this delivery.
    - Title = the commit subject. Body, built by code from a fixed template: link to the task
      (`App__PublicUrl`, omitted when not set), the plan, design notes when present, the validation
      line exactly as the proposal has it, model, tokens, reported cost if any, and the sentence
      "Created by the TaskPilot agent. Review it before merging."
    - Everything that comes from users or from the model is data: length caps, control characters
      removed, `@` mentions and issue-closing keywords neutralised, HTML comments and raw HTML
      escaped. No prompt, no repository context, no token, no internal host name in the body.
    - Authentication: the project token as each vendor documents for it (GitHub and Bitbucket
      Bearer; GitLab `PRIVATE-TOKEN` or Bearer). Document the permissions the user must grant:
      GitHub fine-grained token with Contents write and Pull requests write; GitLab `api` and
      `write_repository`; Bitbucket repository access token with `repository:write` and
      `pullrequest:write`. Say that a Bitbucket personal API token does not fit the current user
      name rule if that is what you find.
    - Failures: a failed pull request leaves the delivery in Pushed with a failure code; the retry
      only does the pull request. Rate limits respect Retry-After within the attempt's time.

G6  Network and secret safety.
    - Push goes through the pinned transport with every present defence: HTTPS only, allow-list,
      single resolution, blocked addresses refused, no proxy, no cross-host redirect, credentials
      only to the linked origin. Redirects are never followed for a receive-pack request.
    - Fetch and push use DIFFERENT session types. A fetch session still cannot push. A push session
      carries the one allowed ref and the expected old and new ids, and the transport itself parses
      the receive-pack commands and refuses anything else: another ref, a delete, a tag, more than
      one command. This is the last line of defence and has its own tests with a hostile caller.
    - The API client uses the same connector and address filter, the fixed base addresses, no
      redirects and a response size cap.
    - The token is unprotected only inside the writer and the API client, never logged, never in an
      exception text, a failure detail, the activity or an API response. Failure texts are fixed
      strings; a vendor's message goes to the Debug log only, with secrets removed.
    - CI files: with agent push enabled, an edit of `.github/**`, `.gitlab-ci.yml`,
      `.gitlab/**` or `bitbucket-pipelines.yml` (any case, any folder depth where the host reads
      them) is refused by the EditSet rules with a clear message, so that the implementer gets it as
      edit feedback; the writer checks again before pushing. Without agent push nothing changes.
      Remaining risk, to be documented in git.md and in the settings help text: the repository's own
      CI may run on the push and execute code that nobody has reviewed yet.

G7  API and activity.
    - Repository link: `allowAgentPush` in the responses and in the create / update requests.
    - Run response: `delivery` (null | status, branch, targetBranch, commitSha, pullRequestNumber,
      pullRequestUrl, failureCode, updatedAt). Board card: the pull request URL and delivery status
      of the task's last delivery, without an extra query per card.
    - New operation `RetryAgentRunDelivery` (POST agent-runs/{runId}/delivery/retry, 202,
      ProjectAccess) for Failed, or Pushed with a failure; Conflict answers 409: the way out is a
      new run. Failed keeps the same delivery, attempt + 1.
    - `ApproveAgentRunProposal` (501 since the design phase) is REMOVED from the contract and the
      code: approval now happens in the pull request. Net operation count unchanged; record it.
    - Activity types appended: `AgentChangesDelivered` (branch, short sha, pull request number and
      URL) and `AgentDeliveryFailed` (status and failure code). One entry per final state of an
      attempt.
    - `pullRequestUrl` is built or validated by the server: https and the link's own host only.
      Never store or return a URL that a response made up.
    - The one migration: delivery table with its CHECK constraints and indexes, `AllowAgentPush`,
      the widened activity type constraint; db/init regenerated with the documented command. Check
      an empty volume and an existing one with data.

G8  Web (code-only, ADR 0078; tokens only; no arbitrary values).
    - Project settings, Repository: switch "Allow agents to push" with the help text: what it does,
      which token permissions it needs on this host, and the CI warning. Disabled with the reason
      when there is no stored token.
    - Task detail, agent run panel and proposal: delivery line with status, branch, short commit and
      a link "Pull request #12" (new tab, `rel="noopener noreferrer"`); Conflict: "The branch changed
      while the agent was working. Run the agent again."; Failed: reason and "Retry delivery";
      Pushed with a failure: "Pushed. The pull request could not be created." and the same button.
      Polling uses the existing pattern and stops on a final state.
    - The `git apply` instructions are shown only when there is no pushed commit; the download stays.
    - Board card in Review: small pull request chip with the number, also a link.
    - Hand-over dialog texts of G2 and G3. Timeline lines for the two activity types.

G9  Tests (no new packages).
    - Domain.Tests: delivery states, creation rule, branch rules, AllowAgentPush rules, refusal of
      hand-over and retry while delivering or syncing, retry rules.
    - Writer tests against a local HTTPS Git server with receive-pack: new branch; existing branch;
      moved branch -> Conflict; race -> Conflict; crash after the push and before the save -> the
      retry does not create a second commit; deterministic sha; file modes and CRLF kept; delete
      and create; base only in the previous clone; base gone; diff mismatch -> nothing pushed;
      timeout; 401, 403, protected branch.
    - Transport tests with a hostile caller: fetch session asked to push, other ref, default branch,
      delete, tag, two commands, redirect, blocked address, oversized response.
    - Adapter tests with recorded-shape fake responses for the three hosts: create, reuse, closed
      one ignored, 401, 403, 404, 409/422, 429 with Retry-After, 5xx, malformed JSON, foreign URL in
      the response. Body builder tests: mentions, closing keywords, HTML, length, secrets.
    - A secret canary test: with a recognisable token, a full successful and a full failing delivery
      leave it in no log, row, message, response or exception.
    - E2E: compose override `docker-compose.e2e-delivery.yml` with a `git-host` service (HTTPS Git
      server with receive-pack plus fake GitHub, GitLab and Bitbucket endpoints, state inspectable
      by the tests). The address filter must let the Worker reach it, so add one test-only option,
      `Git__TestHosts` (exact host:port entries, their test CA and API base addresses). It is
      ignored unless the environment is Development AND refuses to start the host in any other
      environment, logs a warning at start, and is absent from .env.example. ADR 0166 records it
      and the reviewer attacks it.
      Specs `api-delivery.spec.ts` and `delivery-ui.spec.ts`: happy path to a pull request; second
      run on the same branch reuses it; conflict; missing permission, then retry; push done and pull
      request failing, then retry; Worker restart between push and pull request; push disabled ->
      patch as today; default branch refused; CI file refused; each host's adapter once.
    - Opt-in live test for Pablo, skipped by default: `TASKPILOT_GIT_LIVE_REPO` and
      `TASKPILOT_GIT_LIVE_TOKEN`; it delivers to a new branch of a repository he owns and prints the
      pull request URL. Document how to run it for each host. NOT RUN in this batch.
    - The whole existing suite stays green; assertions that change are listed with the reason.
    - Screenshots 1440x900 in docs/orchestration/git-delivery/screens/: settings with the switch,
      hand-over dialog, a delivered task with its pull request, a conflict, a card with the chip,
      the timeline.

G10 Docs. ADRs of section 3; 0009 marked superseded; 0108, 0110, 0126, 0132, 0133 amended and any
    other hit of a grep for "never written to Git", "read-only", "git apply", "applied by a human",
    "cannot push", "M14"; git.md (write path, sequence diagram, failure table, threat notes),
    pipeline.md, messaging.md (new queue), agent-run.md, activity.md, overview.md, schema.md,
    rule-coverage.md, coverage.md (requirement 14), running-locally.md (how to create each token,
    the switch, the live test, the CI warning), .env.example (`Git__PushTimeoutSeconds`,
    `Git__CommitEmail`, `App__PublicUrl`), components.md.

## Amendments of the lead

- **C1 (base).** PR #22 is merged: base = `main` @ 51fc462, tree identical to `feat/full-pipeline` @ 7643eef. ADRs 0164-0168 are free on every branch.
  The design doc named in the prompt (`docs/agent-git-delivery-design.md`) is not in the repository; section 2 is the only source.
- **C2 (spike).** Plan A: LibGit2Sharp commits on the depth-1 clone, in a temporary object store with the clone as alternate, and pushes through a receive-pack transport of its
  own (ADR 0165, `spike-report.md`). Plans B and C were not needed. Commit dates are converted to UTC, because the offset changes the id. A refused ref is only visible
  through `OnPushStatusError`; the writer then reads the head again: moved = Conflict, unmoved = `PushRejected`.
- **C3 (aggregate, G1).** `AgentDelivery` is an aggregate of its own: a run is final when it succeeds, and the delivery needs its own concurrency token. One row per run
  (unique index on the run). It raises `AgentDeliveryStatusChanged`.
- **C4 (frozen data, G4).** A task title can change between two attempts, and that would change the commit id. So the delivery stores the commit subject
  (`<TASK-KEY>: <title>`, cleaned and cut) when it is created; commit and pull request use the stored one. The commit id is also saved BEFORE the push, while the status is still
  Pending. A later attempt first compares the remote head with the saved id: equal means already pushed, even when the base is gone from both clones or
  `Git__CommitEmail` changed. The API returns `commitSha` only from Pushed on.
- **C5 (sync after push, G3).** The save that records Pushed also queues the sync, in the same unit of work. It coalesces only with a `Queued` sync, never with a `Syncing` one:
  that one may have fetched before the push. Marking a Syncing link Queued makes the domain drop its result (`SyncTransition.Stale`), and the new message syncs again.
  `PushedAt` is the time of that save, so "last pushed commit newer than `LastSyncedAt`" is exact. A lost race on the project row is retried.
- **C6 (pre-checks, G3).** Both apply only while the link has agent push enabled, to the link of the delivery.
  "Delivery in progress": Pending, or Pushed without a failure code, and not stale. "Syncing the last agent commit": some delivery of this link and this branch (any task) was
  pushed after `LastSyncedAt`; a run on another branch is not refused. Ways out, always at least one: the sync succeeds, "Sync now", switch agent push off,
  another repository. The error order goes after `Projects.RepositoryNotSynced`; the default-branch check is a 400 with the request checks of the hand-over, and in retry it uses
  the task's working branch, after `Projects.RepositoryNotSynced`.
- **C7 (attempts, G1).** `Attempt` starts at 1. A broker redelivery or a sweep after a crash starts the next attempt; after 3 automatic attempts in a row the delivery is Failed
  (`Interrupted`), or keeps Pushed with that failure code. A manual retry adds 1 and resets the automatic count. Stale = no change for longer than the longest attempt plus a
  margin, one value in the domain, derived from the options as `RepositorySyncTiming` does.
- **C8 (checked again when delivering).** The Worker loads project and link again: archived, no link, another link id, push off, no credential, branch = default branch -> Failed
  with the matching code, nothing pushed. An archived project gets no delivery when the run succeeds.
- **C9 (manual retry, G7).** `RetryAgentRunDelivery`: 404 -> `Projects.Archived` -> not retryable (none, in progress, Delivered, Conflict) -> push not enabled -> an active run on
  the task (`Agents.RunAlreadyActive`), because its base would move. A stale Pending or Pushed delivery may be retried.
- **C10 (pull request idempotency, G5).** Body and comment name the run id. When an open pull request is found, its body and its comments are searched for that id; found means a
  retry after a crash, so no second comment. Only a source branch of the same repository counts, never a fork.
- **C11 (CI files, G6).** Refused: a path with a segment `.github` or `.gitlab`, or whose file name is `.gitlab-ci.yml` or `bitbucket-pipelines.yml`, at any depth, any case. A
  superset of what the hosts read, on purpose. Applies to create, modify, delete.
- **C12 (failure codes).** Conflict: `BranchMoved`. Push: `PushNotAllowed`, `DefaultBranchRefused`, `CiFileRefused`, `BaseNotAvailable`, `PatchMismatch`, `AuthenticationFailed`,
  `PermissionDenied`, `RepositoryNotFound`, `HostNotAllowed`, `PushRejected` (protected branch, server rule), `RepositoryTooLarge`, `NetworkError`, `TimedOut`. Pull request:
  `PullRequestPermissionDenied`, `PullRequestRejected`, `RateLimited`, `PullRequestUnavailable`. Any: `Interrupted`, `Unexpected`. Texts are fixed strings in the domain;
  the web has its own texts by code.
- **C13 (locks).** The writer holds the per-link gate of the clone store while it reads the clone and pushes, so no sync swaps the folder under it.
- **C14 (split of G4).** `Infrastructure.Impl` does not reference `Domain.Impl`, so the writer cannot call `EditSet`. The domain does that half: `IDeliveryChangeBuilder` (port in
  `Domain.Contracts`, implementation in `Domain.Impl/Agents/Deliveries`) reads the base files through `IRepositoryFileReader`, applies the stored edits with `EditSet`, renders the
  diff, compares it with the stored patch byte for byte, checks the CI paths, and returns the net changes (path, kind, old text, new text) or a failure code. `IRepositoryWriter`
  gets those changes. It checks that the UTF-8 bytes of the old text equal the blob at the base (a byte order mark or an odd encoding must never be rewritten in silence:
  `PatchMismatch`), checks the CI paths again, and builds the tree.
- **C15 (known commit first).** `IRepositoryWriter` has a second operation that reads the remote head of one branch. When a delivery already has a commit id, the flow asks for the head
  before it builds anything: equal = Pushed, without needing the base.
- **C16 (sizes).** The answers of a receive-pack exchange get a limit of their own (16 MB), not the repository limit: they are buffered in memory.
- **C17 (after review cycle 1; replaces the older text where they differ).** C6: a new run also waits for the sync that follows a Conflict of the task's newest delivery. C8: the re-check also
  runs under the lock, directly before the send, and compares the repository URL stored on the delivery (D10) and the credential. C9: only the newest delivery of a task can be retried. G3: the default
  branch that the remote itself names is refused like the one of the link (D11). C11: the CI files of other well-known services are refused too (D12).
