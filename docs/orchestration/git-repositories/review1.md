# Review 1: task 3.5b Git repository access

**Summary: 13 findings: 2 high, 5 medium, 6 low.** No SSRF bypass and no token leak into a response or log was found. Fix
R1-01 and R1-02 before the task is closed.

Reviewed: branch at `4028faa` (diff `185bcc9..HEAD`), running compose stack `taskpilot` (lead checkout at `ee434b9`, without
profile `ai`, default allow-list). Read-only on product code. Probe scripts live outside the repository.

## Findings

Paths are relative to `src/` unless they start with `docs/` or `web/`.

| Id | Sev | Finding |
|---|---|---|
| R1-01 | high | One branch with an out-of-range commit date breaks every sync of the repository |
| R1-02 | high | A link can stay `Queued` or `Syncing` for ever, and "Sync now" cannot recover it |
| R1-03 | med | A kept token follows a URL change to another host |
| R1-04 | med | A non-string `credentials` value silently deletes the stored token |
| R1-05 | med | Concurrent requests queue duplicate syncs; link writes have no concurrency check |
| R1-06 | med | The Sync rate limit is bypassed by changing the letter case of `projectId` |
| R1-07 | med | `git.md` and ADR 0110 describe security behaviour that the code does not have |
| R1-08 | low | Common credential files enter the repository context |
| R1-09 | low | Any port is accepted on an allowed host |
| R1-10 | low | Contract and docs gaps: error table, 409s, messaging topology |
| R1-11 | low | The publisher channel is visible before the topology is declared (code reading) |
| R1-12 | low | Allowed sync timeouts exceed the broker's consumer timeout; the consumer does not resubscribe |
| R1-13 | low | "Sync now" is a primary button; Figma has a secondary one |

### R1-01 (high): out-of-range commit date

- **Evidence.** `TaskPilot.Infrastructure.Impl/Git/RepositoryCloneStore.cs:306` reads `tip.Committer.When` for every branch.
  Linking `https://gitlab.com/gitlab-org/gitlab-test.git` (`master`, with and without `.git`) ends `Failed`, `Network error.`.
  Worker log: `Repository message failed (ArgumentOutOfRangeException), attempt 1..3`, then `Dead-lettering SyncRepository`.
  Its branch `spooky-stuff` has the committer date `9223372036854775 +0000`. A local bare fixture with one such branch,
  passed to `ReadSnapshot`, throws `ArgumentOutOfRangeException` at `DateTimeOffset.FromUnixTimeSeconds` from
  `LibGit2Sharp.Signature..ctor`. Other gitlab.com repositories sync (`pages/plain-html`, `main`).
- **Impact.** Anyone who can push one branch to a linked repository stops all later syncs of it. The user sees a wrong reason,
  each attempt downloads the repository again (3 times), and each request adds a dead letter.
- **Fix.** Read the signature in a `try` that catches `ArgumentOutOfRangeException` (also check an out-of-range time zone offset)
  and store `DateTimeOffset.UnixEpoch` for that branch, so a bad default branch still syncs. Add a clone store test with a commit
  object written with such a date.

### R1-02 (high): link stuck in `Queued` / `Syncing`

- **Evidence.** `TaskPilot.Domain.Impl/Projects/Repositories/ProjectRepositoryService.cs:151` rethrows cancellation without the
  compensation, and the publish uses the request token, which is cancelled when the client disconnects. The commit has already
  happened. `:132` then answers every Sync with the current state while it is `Queued` or `Syncing`.
  Reproduced: `PUT .../repository` (switching the branch), connection reset after a random 3-45 ms; attempt 41 of the loop left
  the link `Queued`. Still `Queued` 60 s later; `POST .../sync` returned 202 `Queued`; still `Queued` 10 s after that.
  The probe link was then unlinked.
- **Same state, other causes** (code reading): the API process stops between commit and publish; the compensating save at
  `:154-158` fails; `RecordAbandonedAsync` in the Worker fails because the database is what failed (stays `Syncing`, the code
  comment says so). ADR 0104 says "the application service must say how such a link recovers"; ADR 0106 covers only a
  dispatcher exception. The lead's requirement in `status.md` (M1) was that a publish failure must not leave a link `Queued`.
- **Impact.** No sweep exists. The UI polls every 3 s without end and "Sync now" is disabled. Only a change of URL, branch or
  token, or an unlink, gets out.
- **Fix.** (1) After the commit, publish and compensate with `CancellationToken.None` bounded by a short own timeout.
  (2) Persist `SyncRequestedAt` / `SyncStartedAt` and let `SyncAsync` queue again when the state is older than
  `SyncTimeoutSeconds` plus a margin (and enable the button then), or add a startup and periodic sweep as for agent runs.
  Add tests for cancellation during the publish and for a stale `Syncing` link.

### R1-03 (med): kept token follows the new host

- **Evidence.** `TaskPilot.Domain.Contracts/Projects/Projects/RepositoryLink.cs:60` applies `Keep` whatever the URL is.
  Probe: link on `github.com` with a fake token, then `PUT` with `url=https://bitbucket.org/atlassian_tutorial/helloworld.git`
  and no `credentials`: 200, `hasCredentials: true`. The transport sends that token to the new host on its first 401.
  (That public repository sent no challenge, so the probe did not transmit it.)
- **Impact.** Any user with project access can send a token that someone else stored, and that they cannot read, to another
  allow-listed host or port. With the default list that is a third-party provider. With a self-hosted entry that a member
  controls, the member obtains the token. G3 asks for "keep on omission", and ADR 0111 accepts this with a UI warning only;
  API clients get none.
- **Fix.** When the authority (IDN host and port) changes and `credentials` is omitted, drop the stored token (or answer 400 and
  require `credentials` explicitly). Keep it for path-only changes. Record the narrowing of G3 as a DECISION and update
  `projects.yaml`, ADR 0103, the form hint and the tests.

### R1-04 (med): non-string `credentials` clears the token

- **Evidence.** `TaskPilot.Api/Controllers/Projects/ProjectRepositoryController.cs:109` maps every other JSON kind to
  `Clear`; `:102` maps it to "no token" on Link; `RepositoryCredentialLengthAttribute` accepts any non-string.
  Probe: store a token, then `PUT` with `credentials` = `123`, `true`, `{"a":1}`, `["x"]`: all 200, `hasCredentials: false`.
  The contract type is `["string","null"]`. Also, `"   "` is ignored by Link but stored as a token by Update
  (`PUT` returned `hasCredentials: true`).
- **Fix.** In the validation attribute accept only `Undefined`, `Null` and `String`, so the rest is 400 `Validation.Failed`.
  Treat a whitespace-only value the same way in both operations. Add HTTP tests.

### R1-05 (med): concurrent requests

- **Evidence.** `RepositoryLinks` has no concurrency token and a change to it does not bump the project's `rowversion`
  (ADR 0103 says so). The check at `ProjectRepositoryService.cs:132` is check-then-act. Probe: 6 parallel
  `POST .../sync` on a `Succeeded` link, three times, all 202; the API published 1, 3 and 5 sync messages for those requests
  (log count minus the one of the Link), and the Worker ran every one. G4: "a sync already queued or running is not queued
  twice". 5 parallel `PUT` all returned 200 (last write wins). 5 parallel `POST` link: one 201, two 409
  `Projects.RepositoryAlreadyLinked`, two 409 `Concurrency.Conflict`, with EF `fail:` entries for the duplicate key.
- **Also** (code reading): the Worker's window between `ReloadAsync` and `SaveChangesAsync` in `RepositorySyncHandler` can
  write a success over a URL that was changed in between.
- **Fix.** Add a `rowversion` to `RepositoryLinks` (or make `MarkSyncQueued` a conditional update on the current status). In
  `SyncAsync`, on a lost save reload and return the current state with 202 without publishing. In the Worker treat the conflict
  as stale or retry. Add a test with two contexts.

### R1-06 (med): rate limit partition uses the raw route value

- **Evidence.** `TaskPilot.Api/Auth/AuthServiceCollectionExtensions.cs:95` builds the key from
  `RouteValues["projectId"]` as typed. Probe, one caller, one project, 8 calls per spelling: lower case
  `202 x6, 429 x2`; upper case `202 x6, 429 x2`; mixed case `202 x6, 429 x2` (`Retry-After: 60`). 19 sync messages were
  published for that project (1 of them by the Link). The number of spellings is practically unlimited.
- **Fix.** Parse with `Guid.TryParse` and use `ToString("D")` in the key (one shared bucket for an unparsable value). Add a test
  that sends the id in upper case after the limit.

### R1-07 (med): docs contradict the code

- `docs/architecture/git.md:46` and `docs/adr/0110-git-clone-runtime-and-security.md:24-25,40-42` say the transport does **not**
  pin the checked address and that DNS rebinding remains a risk. `PinnedConnector` resolves once, checks and connects to those
  addresses; ADR 0108 says so. The two ADRs contradict each other.
- `git.md:53-54` and ADR 0110 (line 33 onwards) say the image build verifies the native library and its shared dependencies.
  `TaskPilot.Worker/Dockerfile` has no such step. What exists is the startup self-check (`GitSelfCheck`), seen in the worker
  log: `Git library loaded: LibGit2Sharp 0.32.0+libgit2-5853918...`.
- `git.md:35,42` and ADR 0110 say "mirror-like" clone with fetch, and a token "passed only through the credentials callback".
  The code makes a fresh depth-1 bare clone and swaps it in (ADR 0107), and the project's own transport puts the token in the
  `Authorization` header.
- **Fix.** Correct both files to match ADR 0107 and 0108; remove the residual-risk and build-check statements.

### R1-08 (low): credential files in the context

- **Evidence.** `Git/Context/RepositoryExclusions.cs:32-38`. A local bare fixture passed to `RepositoryContextBuilder` with
  budget 32000 included the content of `.aws/credentials`, `.docker/config.json`, `.pgpass`, `kubeconfig`, `credentials.json`,
  `service-account.json`, `client_secret.json` and `secrets.toml`. `.env`, `prod.env`, `id_rsa`, `key.pem`,
  `appsettings.Production.json`, `app.secrets.json`, `secrets.json`, `.npmrc` and `node_modules/` were excluded.
  (`appsettings.Development.json` is included, as G7 implies.) G7's literal list is met, but the code's own DECISION says
  excluding too much only costs context, and this text goes to a model provider.
- **Fix.** Add those names (`secrets.*`, `credentials`, `credentials.json`, `client_secret*.json`, `service-account*.json`,
  `kubeconfig`, `.pgpass`; folders `.aws`, `.docker`, `.kube`, `.ssh`, `.gnupg`) with tests.

### R1-09 (low): ports

- **Evidence.** `Git/RepositoryUrlPolicy.cs:15` compares the host only. `https://github.com:22/...` and `:8080` answer 201 and
  the Worker connects (`Failed`, `Network error.`). The address filter still applies, so only allowed public hosts are reachable.
- **Fix.** Refuse a non-default port with `Projects.RepositoryHostNotAllowed` unless the allow-list names `host:port`, or record
  a DECISION that any port is accepted.

### R1-10 (low): contract and docs gaps

- `docs/api/conventions.md` gained the new repository codes but still lacks `Projects.RepositoryNotLinked` and
  `Projects.RepositoryAlreadyLinked`, which these operations return (missing on `main` too).
- `projects.yaml`: `UpdateProjectRepository` and `UnlinkProjectRepository` declare no 409, but `SaveAsync` can return
  `Concurrency.Conflict`; Link's 409 names only `RepositoryAlreadyLinked`, and the probe also got `Concurrency.Conflict`.
  Resolve together with R1-05.
- `docs/architecture/messaging.md` does not name the dead-letter exchange `taskpilot.agents.dlx`, and its topology diagram
  shows only `agent-runs`.

### R1-11 (low): channel published before declarations (not reproduced)

- **Evidence.** `Messaging/RabbitMqConnection.cs:30` assigns the field `channel` and declares exchanges, queues and bindings
  afterwards; the fast path at `:15` returns it as soon as `IsOpen`. A publish running at the same time on a new broker can be
  `mandatory`-returned, and the link is then recorded `Failed`. A failed declaration also leaves the half-set-up channel in
  place. The pattern predates 3.5b; this task added five declarations after the point of exposure.
- **Fix.** Declare on a local variable and assign the field when all declarations succeed; dispose it on failure.

### R1-12 (low): consumer timeout

- **Evidence.** `Git/GitOptions.cs:18` accepts `SyncTimeoutSeconds` up to 3600. ADR 0107 notes that RabbitMQ closes a channel
  after 30 minutes without an ack and that this consumer does not reopen it (`RepositorySyncConsumer` waits on
  `Task.Delay(Infinite)` after `BasicConsumeAsync`). The health check does not cover it, and `running-locally.md` and
  `.env.example` do not warn.
- **Fix.** Cap the option well below 1800 s, or resubscribe when the channel shuts down.

### R1-13 (low): Figma `2:485`

- **Evidence.** Figma MCP, node `2:485`: "Sync now" is `Button/Secondary`. `web/src/components/settings/LinkedRepository.tsx`
  (button at lines 133-141) renders the default primary variant; confirmed in the 1440x900 screenshot. ADR 0111 does not record
  it.
- **Fix.** Use `variant="secondary"` or record the DECISION.
- Other differences are recorded or follow from the contract (no tab strip or right column, read-only members without email
  and role, linked state as a details list instead of two inputs).

## Checklist results

| Area | Result |
|---|---|
| a. Contract and ADRs | The six operations, statuses and error codes behave as in `projects.yaml` apart from R1-04 and R1-10. Gaps against G/C items: G4 idempotency (R1-05), G4 limit (R1-06). Content order, ranking, budget and determinism (G7) match ADR 0109 (code, 276 Git and repository tests, local probe). No other unrecorded deviation found |
| b. SSRF | All spellings refused at the API (log below). Code: every resolved address must pass, the checked list is the one connected to, `SocketsHttpHandler` runs TLS over that stream with the request host name, no proxy or automatic redirect, IPv6 fails closed, mapped IPv4 judged as IPv4. Same-host redirect works live (gitlab.com without `.git`). Other-host redirect: offline tests only (`ARedirectAwayFromTheOriginIsNotFollowed`), pass |
| b. Token | No occurrence of the fake token in any response body (including 400s and malformed JSON), none in `api`, `worker`, `web` logs (plain), none of its Basic form or `Authorization: Basic` in `api`, `worker`. Clone `config` holds only URL and refspec. Not checked live: an `Authorization` header on the wire (offline test `AChallengeIsAnsweredWithTheTokenInTheHeaderOnly` passes). Exception: R1-03 |
| b. Clone store | Paths are two formatted GUIDs; bare, no working tree, no `hooks` folder in the inspected clone, shallow file present. Size cut-off during download, timeout, per-link gate and safe delete: code plus offline tests (pass). Live size or timeout limit: NOT RUN (needs a configuration change to the stack) |
| b. Context | `</file>`, `<file`, `< / FILE >`, zero-width form, `</tree>`, `<repository` escaped; budgets 1..3000: never exceeded; sampled repeats identical. Exclusions: R1-08 |
| b. F1 limiter | Authentication runs before the limiter, so the caller part of the key works. Project part: R1-06 |
| c. Messaging | Link, Update, Sync and Unlink publish after the commit. `repository-sync` is durable with DLX `taskpilot.agents.dlx` and key `repository-sync`; DLQ bound; 1 consumer. Own consumer channel. Retry then `AbandonAsync` then reject (seen live through R1-01). Stale guard present. Gaps: R1-02, R1-05, R1-11, R1-12. `repository-sync.dlq` holds 2 messages from the R1-01 probe |
| d. Provider neutrality | Only `Infrastructure.Impl.csproj` references LibGit2Sharp; Domain lock files have no entry (Api, Api.Tests and Worker lock files have the transitive one); no LibGit2Sharp in sources outside Infrastructure and tests; no `Process.Start` / `ProcessStartInfo`; ports carry no path or library type |
| e. UI | Figma MCP signed in, node `2:485` compared (R1-13). Keyboard walk, focus rings, dialog focus and return, live region, polling, sidebar, redirects, datalist: pass. Raw colours only as tokens in `globals.css`; no arbitrary Tailwind values in `.tsx`; the 3 inline `style` uses are dynamic geometry outside screen 06 |
| f. Docs vs code | `.env.example` and compose match `GitOptions` defaults; volume `repos` is mounted in the worker only and owned by `app`; `coverage.md` 52 of 66 matches 14 remaining `NotImplementedYet()`; ADR index rows 0103-0112 present, 0036 marked superseded. Gaps: R1-07, R1-10 |

NOT RUN: multi-address failover when the first address is unreachable (no way to induce it; `bitbucket.org`, with 3 IPv4 and
3 IPv6 records on the host, synced); live DNS rebinding and a host resolving to a private address with an allow-listed name
(needs the e2e override; covered by `HostAddressFilterTests` and WS6's opt-in run); a real private repository (no real token);
the full Playwright suite (not part of this review).

## Probe log

All API calls on `http://localhost:8080/api/v1` as the administrator unless noted. Test projects are named `Review1 ...`.

### URL policy: `POST /projects/{id}/repository`

| URL | Response |
|---|---|
| `http://`, `ssh://`, `git://github.com/...`, `git@github.com:...`, `file:///etc/passwd` | 400 `Projects.RepositoryUrlSchemeNotAllowed` |
| `https://user:pw@github.com/...`, `https://@github.com/...`, `https://github.com@127.0.0.1/o/r` | 400 `Projects.RepositoryUrlInvalid` |
| `...?x=1`, `...#f` | 400 `Projects.RepositoryUrlInvalid` |
| `https:github.com/o/r`, `https:///github.com/o/r` | 400 `Projects.RepositoryUrlInvalid` |
| `https://evil.example\@github.com/o/r`, `https://github.com\@evil.example/o/r`, `https://github.com%2F@evil.example/o/r` | 400 `Projects.RepositoryUrlInvalid` |
| `localhost`, `127.0.0.1`, `10.0.0.1`, `[::1]`, `169.254.169.254`, `[::ffff:127.0.0.1]`, `2130706433`, `0177.0.0.1`, `0x7f.1`, `sqlserver`, `127.0.0.1.nip.io` | 400 `Projects.RepositoryHostNotAllowed` |
| `github.com.` (trailing dot), Cyrillic homograph of github.com, `xn--gthub-n4a.com`, `github.com.evil.example` | 400 `Projects.RepositoryHostNotAllowed` |
| `https://GITHUB.COM/...` | 201, stored lower case, `Succeeded` |
| full-width `github`, ideographic full stop before `com` | 201, `Succeeded` (both normalise to `github.com` by IDN) |
| leading and trailing spaces | 201, `Succeeded` |
| `https://github.com:22/...`, `:8080` | 201, `Failed` `Network error.` (R1-09) |
| path of 2100 characters | 400 `Validation.Failed` |
| path of 600 non-ASCII characters | 201, `Failed` `Network error.` |

### Sync outcomes

| Repository, branch | Result |
|---|---|
| `github.com/octocat/Hello-World(.git)`, `master` | 201, `Succeeded`; branches 200, 3 items, default first |
| `bitbucket.org/atlassian_tutorial/helloworld.git`, `master` | `Succeeded`; branches 200, 1 item |
| `gitlab.com/pages/plain-html(.git)`, `main` | `Succeeded` (the URL without `.git` goes through a same-host 301) |
| `gitlab.com/pages/plain-html.git` and `gitlab-examples/ssh-private-key.git`, `master` | `Failed` `Default branch not found.` |
| `gitlab.com/gitlab-org/gitlab-test(.git)`, `master` | `Failed` `Network error.` (R1-01); branches 409 `Projects.RepositoryNotSynced` |
| `Hello-World`, `nope-branch` | `Failed` `Default branch not found.` |
| `github.com/octocat/hello%20world%25x` | `Failed` `Repository not found.`; reload 200 |
| missing repository, no token | `Failed` `Authentication failed.` (GitHub answers 401) |
| missing repository, fake token | `Failed` `Authentication failed.`, `hasCredentials: true` |

### Authorization and state

| Probe | Result |
|---|---|
| Six operations as a member without access (`ada`, new project) | 404 `Projects.NotFound` each |
| Six operations anonymous | 401 each |
| Six operations on a missing project id | 404 `Projects.NotFound` each |
| Second link | 409 `Projects.RepositoryAlreadyLinked` |
| Sync on an archived project | 409 `Projects.Archived` |
| Link on an archived project, then unlink | 201, 204 |
| After unlink: branches, get, sync (archived) | 404, 404 `Projects.RepositoryNotLinked`, 409 `Projects.Archived` |
| `PUT` errors with a fake token in the body: `http://`, bad branch, token too long, malformed JSON | 400 `RepositoryUrlSchemeNotAllowed`, `Common.BranchNameInvalid`, `Validation.Failed`, `Validation.Failed` |
| `PUT` keeping the token, same host / other host | 200 `hasCredentials: true` / 200 `true` (R1-03) |
| Non-string and whitespace `credentials` | 200 (R1-04) |
| Rate limit and concurrency | see R1-05, R1-06 |
| Client abort loop on `PUT` | stuck at attempt 41 (R1-02); then unlink 204 |

### Read-only stack inspection

- `docker compose ps`: api, worker, web, sqlserver, rabbitmq healthy.
- `ls -laR` of one clone: `HEAD`, `config`, `shallow`, `info`, `objects`, `refs`, `FETCH_HEAD`, `description`; owner `app`.
  `config`: `bare = true`, `origin` URL and the branch refspec. `/var/lib/taskpilot` in `api` holds only `attachments`.
- `rabbitmqctl list_queues` / `list_bindings` / `list_exchanges`: as in row c above.

### UI (Playwright script outside the repository, Chromium 1440x900, admin)

| Check | Result |
|---|---|
| Sidebar "Project settings" on `/projects` / on a project | hidden / shown |
| `/settings`; `/admin?tab=projects` | redirects to `/projects`; Projects tab selected |
| Board "Settings" button | opens `/projects/{id}/settings` |
| Tab order, empty state | Manage in Admin, URL, branch, token, Show token, Link; visible focus |
| `http://` + Enter | client message, focus on URL |
| Link by keyboard | focus moves to the Repository heading; `POST`, then `GET` and branches 3.0 s later; no link `GET` in the 10 s after `Succeeded` |
| Live region | "Repository sync queued.", "Repository sync succeeded." |
| Tab order, linked state | Sync now, Edit, Unlink, branch list (focusable) |
| Edit and Unlink dialogs | initial focus on URL / Cancel; Escape returns focus to the opener |
| Sync now by keyboard | focus stays on the button |
| Polling with the response forced to `Syncing` | 3 requests in 9.5 s; 0 repository requests in 10 s after leaving the page |
| Reassign dialog on a human-assigned task | datalist `master`, `octocat-patch-1`, `test`; field keeps the suggested name |
| 1024x768 | no horizontal scroll |
| Console | one 401 and one 404 resource message (consistent with session boot and the unlinked empty state) |

### Local checks

- `dotnet test src/TaskPilot.Api.Tests -c Release --filter "FullyQualifiedName~Infrastructure.Git|FullyQualifiedName~Repository"`:
  276 passed, 3 skipped (LiveGit), 0 failed.
- `dotnet test src/TaskPilot.Domain.Tests -c Release --filter "FullyQualifiedName~Repository"`: 163 passed, 0 failed.
- Context and snapshot probe: a throwaway .NET file-based app outside the repository, referencing `Infrastructure.Impl` and
  calling the internal builder and `ReadSnapshot` by reflection, on local bare fixtures.
