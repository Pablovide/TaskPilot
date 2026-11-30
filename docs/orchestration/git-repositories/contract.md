# Contract: task 3.5b Git repository access (section 2 of the prompt, verbatim) + lead amendments

Every workstream implements this. G1-G13 are fixed: do not revisit them. C1-C14 are the lead's amendments from phase 1 (facts found
while grounding, gaps the prompt did not settle). Where a C item narrows a G item it says so and wins.

## G1-G13 (verbatim)

```
G1  Scope. Built: GetProjectRepository, LinkProjectRepository, UpdateProjectRepository,
    UnlinkProjectRepository (real), plus two new operations: `SyncProjectRepository`
    (POST projects/{projectId}/repository/sync, 202, ProjectAccess) and
    `ListProjectRepositoryBranches` (GET projects/{projectId}/repository/branches, 200,
    ProjectAccess); the sync message, consumer and clone store in the Worker; the
    IRepositoryContextProvider adapter; screen 06 (G11). Not built: SSH or git:// transport,
    submodules, Git LFS content, writes of any kind (commit, push, branch creation, tags), patch
    application (M14), pull requests (Won't), webhooks, scheduled polling (sync is on link/update,
    on demand, and on request by the agents before a run in 3.6/3.7), several repositories per
    project (Won't).
G2  URL policy (Pablo's decision: HTTPS + allow-list, SSRF-safe).
    - Accepted URLs: scheme `https` only (domain `RepositoryUrl` narrowed: `http`, `ssh`, `git`
      rejected with `Projects.RepositoryUrlSchemeNotAllowed`; update its unit tests and the
      contract), no user-info in the URL (credentials only through the credential field), no
      query or fragment, host in `Git__AllowedHosts` (comma-separated, case-insensitive exact host
      match, default `github.com,gitlab.com,bitbucket.org`) -> otherwise
      `Projects.RepositoryHostNotAllowed` (400). Host validation is an application rule with a
      port (`IRepositoryUrlPolicy`) so tests can configure it; the domain keeps only the
      syntactic rules.
    - Network check at clone/fetch time (Infrastructure, not only at link time, because DNS can
      change): resolve the host, refuse if ANY resolved address is loopback, private (RFC 1918),
      CGNAT 100.64/10, link-local, unique-local IPv6, multicast, unspecified or the Docker bridge
      ranges, and pin the connection to the checked address if the transport allows it (otherwise
      record the DNS-rebinding residual risk in the ADR). Redirects are not followed to another
      host. Failure -> sync status `Failed` with the sanitized reason "Host not allowed".
    - `Git__AllowedHosts` is configuration only (admins of the installation), documented in
      .env.example and running-locally.md; no API to change it.
G3  Credentials. Optional personal access token, write-only, protected with the existing
    ISecretProtector before it reaches the domain, never returned (`hasCredentials` only), never
    logged, never placed in a URL, an exception message, the clone's config or a process argument;
    passed to LibGit2Sharp through its credentials callback (username `x-access-token` or the
    contract's username field if it exists; DECISION per host documented). Close the requested
    domain gap: `Project.UpdateRepositoryLink` gains a "keep the stored credential" option
    (contract: omitting `credentials` keeps it; an explicit `null`/empty clears it; update the
    DECISION text in projects.yaml), with unit tests. Unlink discards the credential and deletes
    the local clone (G5).
G4  Sync flow.
    - Link, Update (when URL, branch or credential changed) and SyncProjectRepository publish a
      `SyncRepository { projectId, linkId, requestedAt }` integration message AFTER the unit of
      work commits (messaging.md rule: never inside SaveChangesAsync), on a new queue
      `repository-sync` with its own DLQ in the existing exchange topology (prefetch 1, manual
      ack, same retry/DLQ conventions as agent runs). SyncProjectRepository answers 202 with the
      current RepositoryLink status (Location = GetProjectRepository); a sync already queued or
      running is not queued twice (idempotency by link id + state, DECISION), and the endpoint is
      rate limited per project (e.g. 6 per minute, 429).
    - Sync state persisted on RepositoryLink (domain + migration): `SyncStatus` (NeverSynced,
      Queued, Syncing, Succeeded, Failed), `LastSyncedAt` (existing, set on success),
      `LastSyncError` (sanitized, max 500 chars, one of a fixed set of messages: host not
      allowed, authentication failed, repository not found, default branch not found, timeout,
      repository too large, network error), `HeadCommit` (sha of the default branch after the last
      success) and `RepositorySizeBytes`. Domain commands `MarkSyncQueued`, `MarkSyncStarted`,
      `RecordSyncSucceeded(head, size, now)` (replaces RecordSync), `RecordSyncFailed(reason,
      now)`, all guarded by the link id so a message for an old link (after unlink/relink) is a
      no-op. Events optional (no activity entries: project events are not task events, 3.4 A1).
    - Worker consumer: load project + link, check the link id, mark Syncing, clone or fetch
      (G5), mark Succeeded/Failed, ack. Business failures are recorded and acked (no redelivery
      storm); infrastructure exceptions follow the existing retry -> DLQ policy.
G5  Clone store (Worker only; the Api never runs Git).
    - Root `Git__ClonesRoot` (named volume `repos`, mounted only in the worker, owned by the
      non-root user; Development: a temp folder), one directory per link: `<projectId>/<linkId>`
      (no user-supplied path segment). A bare mirror-like clone of the remote branches
      (`+refs/heads/*:refs/remotes/origin/*`), no working tree, no checkout, no hooks executed,
      `core.hooksPath` unset, no submodule recursion, no LFS filters.
    - Shallow fetch with depth 1 per branch if LibGit2Sharp's version supports it (verify;
      otherwise full fetch and record the DECISION), timeout `Git__SyncTimeoutSeconds` (default
      300), max size `Git__MaxRepositorySizeMB` (default 500): measured after fetch, over the
      limit -> delete the clone, status Failed "repository too large".
    - Concurrency: one sync per link at a time (a per-link lock file or in-process semaphore keyed
      by link id; prefetch 1 already serialises one worker instance; document multi-instance as a
      limitation). Unlink or URL change -> the next sync (or the unlink handler in the Worker via a
      `DeleteRepositoryClone` message, architect's call) removes the old directory.
    - The clone is read through LibGit2Sharp object database APIs only (tree walk, blob read);
      never `checkout`, never run anything from the repository.
G6  Branches. ListProjectRepositoryBranches reads the remote branches from the local clone (name,
    head sha, last commit date, isDefault), sorted default first then by last commit date; 409
    `Projects.RepositoryNotSynced` when there is no successful sync yet. The 3.3 reassign dialog's
    branch field gets a datalist from this endpoint when the project has a synced repository
    (suggestion only: the task's working branch may still name a branch that does not exist yet,
    because the domain treats it as a name, DECISION kept).
G7  Repository context (`IRepositoryContextProvider`, provider-neutral port; adjust it).
    - Request becomes `(ProjectId projectId, string? branch, string query, int tokenBudget,
      IReadOnlyList<string>? pathHints)` (replace `repositoryPath`; the port must not expose
      paths of the clone store). Branch null -> default branch; a branch not present in the clone
      -> `Projects.BranchNotFound`; no successful sync -> `Projects.RepositoryNotSynced`. Result
      gains structure while keeping `Context` and `TokensUsed`: `Commit` (sha used), `Files`
      (path, tokens, truncated flag) and `Omitted` (count of files skipped by the budget).
    - Content, in this order, until the budget is spent: (1) header (repository host/name,
      branch, commit sha); (2) a compact file tree (directories collapsed beyond depth 4 and
      beyond 200 entries, with counts); (3) README (first README.* at the root, truncated); (4)
      the most relevant files for the query: score = path/name keyword matches (query split into
      lowercase terms, identifiers split on camelCase/snake_case) + content matches for the
      top-N path candidates + `pathHints` boost, ties by shorter path; each file prefixed by its
      path, truncated at a per-file cap (e.g. 25% of the remaining budget) with an explicit
      "[truncated]" marker. Deterministic for the same commit and request (tests rely on it).
    - Exclusions: binary files (NUL byte in the first 8 KB or known binary extensions), files
      over 1 MB, vendored/generated folders (node_modules, bin, obj, dist, build, .git, vendor,
      *.min.*, lock files), and secret-looking files (.env*, *.pem, *.key, *.pfx, id_rsa*,
      appsettings.*.json with "Secrets"/"Password" keys is not parsed: just exclude
      appsettings.Production*.json and *.secrets.*) — list in one place with unit tests.
    - Token counting via a provider-neutral `ITokenEstimator` (characters / 4, rounded up; the
      same estimator 3.5a used for missing usage if it exists; reuse it), never exceeding the
      budget.
    - Prompt-injection hygiene: repository text is data. The context is wrapped in clear
      delimiters per file (e.g. `<file path="...">...</file>`) with characters that could close
      the delimiter escaped; no instruction text is added here (prompts are 3.6's job). Record in
      the ADR that the read-only design limits the effect of injected content (report section 1.3).
G8  API rules. ProjectAccess through the project access guard for all six operations (members and
    administrators, R4); inaccessible project -> 404 (ADR 0033); Link on an archived project
    allowed (P-09, existing contract); Sync on an archived project -> `Projects.Archived` 409
    (DECISION: an archived project does not need fresh context). Responses per contract with the
    new fields (syncStatus, lastSyncError, headCommit, repositorySizeBytes). No ETags (projects
    declare none).
G9  Contract and errors. All changes in docs/api (projects.yaml paths and schemas, conventions
    error table), re-bundled, lint 0/0, the Api.Tests JSON fixture regenerated, authorization
    parity green with the two new operations guard-covered, runtime-vs-contract parity with no
    differences (operation count grows from 64 to 66: update the parity scripts and coverage.md
    accordingly), a unit test per new error, `501` removed from the four existing operations.
    coverage.md implementation status updated and the "Domain changes requested" list pruned
    (keep-credential option). ADR 0009 consequences amended ("task 3.5" -> the M14 Could item).
G10 Docker and configuration. Named volume `repos` mounted in the worker only; worker Dockerfile
    gives the non-root user ownership of the mount point; LibGit2Sharp native binaries work on
    the aspnet:10.0 Debian image (verify in the container: clone a public repository in the
    health or a startup self-check log line is enough; if the native library fails to load,
    install the missing system library in the runtime stage and record it). New keys in
    .env.example with safe defaults: `Git__AllowedHosts`, `Git__ClonesRoot`,
    `Git__SyncTimeoutSeconds`, `Git__MaxRepositorySizeMB`. running-locally.md: how to link a
    repository, how to add a host to the allow-list, how to wipe the clones volume, why
    self-hosted Git on localhost is refused by design.
G11 Web: screen 06 Project settings (Figma `2:485`; code-only primitives of ADR 0078 where Figma
    has no component).
    - Route `/projects/[projectId]/settings` inside the shell; the board header "Settings" button
      is enabled and links to it; the Sidebar "Project settings" entry points to the current
      project's settings (hidden when no project is selected; the old `/settings` placeholder
      redirects to /projects).
    - Sections in Figma order. Repository (full): empty state with "Link repository" form (URL,
      default branch, optional access token as a password field with a show/hide toggle and the
      note "Stored encrypted, never shown again"); linked state: URL, default branch,
      "Token stored" badge, sync status Badge (NeverSynced / Queued / Syncing / Succeeded /
      Failed with the sanitized message), last synced relative time, head commit short sha,
      size, branch list (from G6), actions "Sync now", "Edit" (same form; leaving the token empty
      keeps it, a "Remove token" checkbox clears it), "Unlink" with confirmation. While Queued or
      Syncing, poll GetProjectRepository every 3 s until a terminal status (TanStack Query
      refetchInterval), stop on unmount. Client-side URL pre-check (https, host shown) with the
      server as the authority.
    - Members and access (read-only): teams with access (ListProjectAccess) and members
      (ListProjectMembers) with Avatars; for administrators a link "Manage in Admin" to the 3.2
      Projects tab instead of duplicating grant/revoke here (DECISION).
    - The AI section of 06 is not built (the provider is installation-wide, managed in Admin, 3.5a);
      show nothing or a one-line pointer to Admin for administrators, per Figma space (DECISION).
    - Tokens only, no raw colours or arbitrary values, a11y as 2.7 D7, live region for sync
      status changes.
G12 Tests (no other new packages).
    - Domain.Tests: RepositoryUrl https-only, keep/clear credential, sync state transitions and
      stale-link no-ops.
    - Domain.Impl unit tests: repository services (every error branch, credential protected
      before the domain, message published after commit, idempotent sync request, archived),
      URL policy with a configurable host list.
    - Infrastructure tests WITHOUT network: create local repositories with LibGit2Sharp in temp
      folders (several branches, a README, nested folders, a binary, a .env, a large file,
      node_modules) and test the clone store and the context provider through an internal seam
      that accepts a local path (the seam is internal + InternalsVisibleTo the test project, never
      reachable from the API); assert determinism, budget never exceeded, exclusions, delimiter
      escaping, truncation markers, branch selection, `Omitted` count, size limit, stale link id.
      Address filter: unit tests for every blocked range (IPv4 and IPv6) with a fake resolver.
    - Opt-in live tests (trait `LiveGit`, skipped unless `TASKPILOT_LIVE_GIT=1`): clone
      https://github.com/octocat/Hello-World (or another tiny public repository; record which)
      and build a context.
    - API E2E (web/e2e/api-repository.spec.ts, compose stack, outbound network needed; NOT RUN
      with a reason if absent): link the public test repository -> 201 with NeverSynced/Queued ->
      poll until Succeeded -> branches list contains the default branch -> Sync now -> 202 ->
      Succeeded again; http:// -> 400; host not in the allow-list -> 400; https://localhost or
      an internal name added to the allow-list via a test-only env in compose -> Failed "Host not
      allowed" (proves the address filter); member without access -> 404 on all six; second link
      -> 409; update keeping the token -> hasCredentials stays true, clear -> false; unlink -> 204
      and branches -> 404/409; the response never contains a token.
    - UI E2E (web/e2e/project-settings.spec.ts): link through the UI, watch the status reach
      Succeeded, edit, sync, unlink; board Settings button navigates to the page; members list
      visible; screenshots 1440x900 (empty, syncing, succeeded with branches, failed) to
      docs/orchestration/git-repositories/screens/.
    - The whole existing suite stays green (with and without profile `ai`).
G13 Packages: NuGet `LibGit2Sharp` (latest stable compatible with .NET 10, central package
    management, Infrastructure.Impl only; its native binaries package comes transitively), added
    by the lead in phase 1. Nothing else. A dependency-convention test asserts no Domain project
    references LibGit2Sharp.
```

## Lead amendments (phase 1)

- **C1 ADR numbers.** 0102 is taken (3.5a, AI provider E2E strategy). Every range shifts by one: WS0 0103-0105, WS1 0106, WS2
  0107-0108, WS3 0109, WS4 0110, WS5 0111, WS6 0112. Write only the numbers you need inside your range; the lead indexes them in
  `docs/adr/README.md`.
- **C2 Package facts (G13).** `LibGit2Sharp` 0.32.0 (latest stable; native binaries 2.0.324 transitively; libgit2 built with
  Threads, Https, Ssh, NSec) is referenced by Infrastructure.Impl only; the lead added it and the lock files. Proven on the host
  (Windows x64) and in `mcr.microsoft.com/dotnet/sdk:10.0` (Ubuntu 24.04, the same OS family as `aspnet:10.0`): the native library
  loads and an anonymous HTTPS fetch of https://github.com/octocat/Hello-World into a bare repository with the G5 refspec works
  (branches `master`, `octocat-patch-1`, `test`).
- **C3 Shallow fetch (G5).** `FetchOptions.Depth` exists in 0.32.0, but `Commands.Fetch` with `Depth = 1` into a bare repository
  fetched the full history in the probe (3 commits on `master`, no `shallow` file, `Info.IsShallow` false) on Windows and Linux.
  WS2 verifies once more (for example `Repository.Clone` with `IsBare` and `FetchOptions.Depth`) and otherwise uses a full fetch
  and records the DECISION in its ADR; the size limit (G5) is the guard either way.
- **C4 Runtime image (G10).** `mcr.microsoft.com/dotnet/aspnet:10.0` is Ubuntu 24.04 ("noble"), not Debian as the prompt says.
  Requirements are unchanged; WS4 writes "Ubuntu" in the docs and verifies in the real worker image.
- **C5 Windows deletes.** libgit2 writes pack files read-only. Deleting a clone directory must clear the read-only attribute of
  every file first (otherwise `UnauthorizedAccessException` on Windows hosts and in tests). Use one helper.
- **C6 `ITokenEstimator` (G7).** No estimator type exists: 3.5a estimates inline in `MeaiLlmClient` (characters / 4, rounded
  down). WS0 adds the port `ITokenEstimator` in `Domain.Contracts/Agents/Llm/` (`int Estimate(string text)`, characters / 4 rounded
  up, 0 for empty) with its implementation in Domain.Contracts too (pure, no dependency) and registers nothing (stateless, WS3
  registers it with the context provider). `MeaiLlmClient` is NOT changed (3.5a behaviour, out of scope).
- **C7 Branch list without Git in the Api (G5 vs G6).** The `repos` volume is mounted only in the Worker and the Api never runs Git,
  so the Api cannot read the clone. The branch list is a snapshot taken by the Worker at the end of each successful sync and stored
  with the link: `RecordSyncSucceeded(linkId, head, size, branches, now)` where branches is a list of (name, head sha, last commit
  date) capped at 500 (sorted by last commit date desc before the cap; DECISION in ADR). Persisted in a new table
  `RepositoryBranches` (FK to RepositoryLinks, cascade delete, unique (RepositoryLinkId, Name)), replaced on every success.
  ListProjectRepositoryBranches reads that snapshot (409 `Projects.RepositoryNotSynced` when the link never succeeded); `isDefault`
  is computed against the link's default branch. A failed sync keeps the previous snapshot and head.
- **C8 Ports (WS0 defines, provider-neutral, no paths, no LibGit2Sharp types).** In `Domain.Contracts`:
  - `IRepositoryUrlPolicy` (`Result EnsureAllowed(RepositoryUrl url)`; `Projects.RepositoryHostNotAllowed`).
  - `IRepositoryCloneStore` (Worker side): `SyncAsync(RepositorySyncTarget, CancellationToken)` -> `Result<RepositorySyncOutcome>`
    where the target is (ProjectId, RepositoryLinkId, RepositoryUrl, BranchName defaultBranch, EncryptedSecret? credential) and
    the outcome is (head sha, size bytes, branch snapshot); failures are typed with the G4 fixed reasons (an enum
    `RepositorySyncFailure` + the exact sanitized message strings in one constants class); `DeleteAsync(ProjectId,
    RepositoryLinkId, CancellationToken)`. The store unprotects the credential itself, only inside the credentials callback.
  - `IRepositorySyncDispatcher` (publish `SyncRepository` and `DeleteRepositoryClone`; G5 "architect's call": WS0 decides one queue
    with a message type header or one message carrying an intent; record it).
  - `IRepositoryContextProvider` / `RepositoryContextRequest` / `RepositoryContextResult` reshaped per G7 (still in
    `Domain.Contracts/Agents/Llm/` unless WS0 records a better home).
  - Infrastructure-internal seam for WS2/WS3 (in `Infrastructure.Impl/Git/`, `internal`): `IRepositoryCloneLocator`
    (`bool TryGetClonePath(ProjectId, RepositoryLinkId, out string path)`), implemented by WS2, consumed by WS3; and the
    `GitOptions` class bound from section `Git` (AllowedHosts, ClonesRoot, SyncTimeoutSeconds, MaxRepositorySizeMB) with defaults
    and validation. WS0 creates both files; WS2 and WS3 do not edit them (requests go to the lead).
- **C9 Who owns the sync handler.** The Worker has no test project, so the Worker class stays a thin RabbitMQ adapter and the
  application logic (load project, check link id, MarkSyncStarted, call `IRepositoryCloneStore`, record success/failure, save) is a
  Domain.Impl service `RepositorySyncHandler` owned by WS2 and unit-tested in Domain.Tests with fakes. The handler also handles
  `DeleteRepositoryClone`. The Worker re-checks `IRepositoryUrlPolicy` at sync time (the allow-list may have changed since the link):
  refused -> Failed "Host not allowed".
- **C10 Rate limit (G4).** WS1 adds the per-project limiter policy for SyncProjectRepository itself (6 per minute, partition by
  project id, 429 with `Retry-After` like the existing policies), in the limiter file, and nothing else there.
- **C11 Infrastructure tests (G12).** There is no infrastructure test project: tests of Infrastructure.Impl live in
  `src/TaskPilot.Api.Tests/Infrastructure/` (as the 3.5a Ollama and AES-GCM tests do). The lead added
  `InternalsVisibleTo TaskPilot.Api.Tests` to Infrastructure.Impl.
- **C12 Repository URL identity.** Updating the URL keeps the link id (if the domain keeps it) but the clone must not mix remotes:
  the clone store compares the stored remote URL with the target URL and recreates the directory on mismatch. Unlink publishes
  `DeleteRepositoryClone`; the next successful sync also removes sibling directories under `<projectId>/` that are not the current
  link (covers a lost delete message).
- **C13 Test hosts (G12 API E2E).** The "Host not allowed" E2E case needs an internal host in the allow-list. WS6 adds an opt-in
  compose override (`docker-compose.e2e-git.yml`, not loaded by default) that appends an internal name (for example `sqlserver`
  or `localhost`) to `Git__AllowedHosts` for api and worker; the spec case runs only when `E2E_GIT_FILTER=1` and is skipped with a
  reason otherwise. The default allow-list is never widened.
- **C14 Baseline numbers** are in status.md; Playwright with profile `ai` is taken from the 3.5a phase 7 run on the same code
  (main @ 185bcc9 differs from it only by a CI workflow commit), not rerun in phase 1.
