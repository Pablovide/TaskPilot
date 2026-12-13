# ADR 0112 - Git repository E2E strategy

- Status: Accepted
- Date: 2026-11-30
- Implements: G12 and C13 of task 3.5b (`docs/orchestration/git-repositories/contract.md`)
- Relates to: [0079](0079-e2e-login-fixture-and-login-rate-limit-setting.md) (shared logins), [0085](0085-board-e2e-strategy.md) (data isolation), [0093](0093-attachments-links-activity-e2e-strategy.md) (`test.fixme` for product bugs), [0102](0102-ai-provider-e2e-strategy.md), [0108](0108-repository-network-safety.md), [0111](0111-web-project-settings-and-repository-ui.md)

## Context

Only a running stack proves the whole path: Api, `repository-sync` queue, Worker, LibGit2Sharp in the worker image, the pinned
https transport and the settings page that polls. A real sync needs outbound network and a real remote. The address filter can
only be reached with an internal name on the host allow-list, and the default allow-list must never be widened. The sync limiter
allows 6 requests per minute per project, and a sync of a tiny repository ends in about a second.

## Decision

- **Real remote, no credentials.** `https://github.com/octocat/Hello-World` (default branch `master`). A repository that does not
  exist there gives the deterministic failure `Authentication failed.` (GitHub answers 401). Tokens are made up per run
  (`ghp_E2eFake...`); the API spec searches every response body and header for it, the UI spec every API response, the final
  page and web storage. Rejected: a Git server in compose, which the address filter refuses by design.
- **Network probe from the test host.** The cases that sync skip with the reason when the test host cannot reach the public
  repository. A Worker without network on a host with network fails the run. Rejected: skipping when the sync ends as
  `Network error.`, which would hide a broken transport behind a skip. Cases that need no sync result (400, 401, 404, 409, 429,
  archived, navigation, members, client checks) always run.
- **Address filter opt-in (C13).** `docker-compose.e2e-git.yml`, passed only with `-f`, appends `localhost` and `sqlserver` to
  `Git__AllowedHosts` of api and worker. The two cases run with `E2E_GIT_FILTER=1`; with the variable and without the override
  they fail at the link (400).
- **A project per test.** Each test creates a throwaway project (archived afterwards), so links and limiter windows never
  collide between tests, retries or runs.
- **429 in every run.** Seven immediate sync requests on a project without a link: each counts, none queues work, no waiting.
- **Syncing screenshot.** The page's own `GetProjectRepository` polls are rewritten to `Syncing` while the picture and its
  assertions are taken, then released; the link, the sync and the later polls are real. Rejected: pausing the worker container
  (the suite only talks to the web origin) and racing a one-second sync. The other three pictures are unmodified.
- **Screenshots** are 1440x900 with the Repository section scrolled to the top of the shell as far as the page allows
  (`SCREENSHOT_DIR` overrides the folder).

## Consequences

- To run the filter cases: add `-f docker-compose.yml -f docker-compose.e2e-git.yml` to `docker compose up -d --wait api worker`,
  run with `E2E_GIT_FILTER=1`, then start api and worker again without the override. Recreating them needs the same
  environment (secrets, raised rate limits) as the first start.
- The suite depends on github.com and on that repository keeping its three branches (`master`, `octocat-patch-1`, `test`).
- The filter cases prove the refusal for a loopback and a private address. The other blocked ranges, DNS pinning and redirects
  stay with the Infrastructure tests (ADR 0108).
- Test projects, teams and links accumulate (archived) until the volumes are wiped; clones of linked test projects stay on the
  `repos` volume.

## Amendment (2026-12-13, PostgreSQL)

The compose service `sqlserver` is now `postgres`, so that is the private name the override allow-lists and the spec expects to be
refused ([ADR 0156](0156-postgresql-tests-and-live-sql-verification.md)).
