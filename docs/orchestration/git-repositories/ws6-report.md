# WS6 report - E2E (API + UI) and screenshots

Agent: Claude Code. Branch `Pablovide/feat-git-repositories-ws6`, from `feat/git-repositories` at 06888c9. Not pushed. Stack: the
lead's running compose project `taskpilot` (`feat/git-repositories`, fresh volumes at the start of the phase).

## Summary

The repository API and screen 06 work end to end on the compose stack, including a real sync of
https://github.com/octocat/Hello-World and the Worker's address filter. 18 tests were added (12 API, 6 UI): 17 run and pass
(15 by default, 2 more with the C13 override), 1 is a `test.fixme` for a real bug.

**Finding F1 (security, medium, not fixed): the sync rate limit can be spent by callers without access.**
- Where: `src/TaskPilot.Api/Auth/AuthServiceCollectionExtensions.cs:89-91` partitions `RepositorySync` by `projectId` only, and
  the limiter runs before authorization (`app.UseRateLimiter()` at `:128-129`, `app.UseAuthorization()` after it, `Program.cs:94-96`).
- Repro: on one project, 3 `POST .../repository/sync` without a token (401 each), then 3 as the outsider (404 each), then one as
  a member: 429 `Http.TooManyRequests` instead of the normal answer. Run and confirmed before the test was marked `fixme`.
- Effect: anyone who can reach the Api and knows a project id can keep "Sync now" blocked for its members with 6 requests per
  minute. No data is exposed, and link / update still queue their own syncs. The anonymous case needs no account.
- Test: `api-repository.spec.ts`, `test.fixme("F1: refused callers do not spend a project's sync quota")`.
- Possible fix (not tried): count only after the access check (limit in the service or after authorization), or partition by
  caller and project and keep anonymous requests out of the project's partition. C10 ("partition by project id") needs a note.

**Observation O1 (existing test, not 3.5b): `board.spec.ts:183` "reordering inside a column persists after a reload" is flaky.**
It failed once in three full runs (the order after the reload was the old one) and then passed 8 of 8 with `--repeat-each=8`
and in the next full run. From reading it: `:195` waits until the PATCH is *sent*, not answered, and `:199` reloads. Suggested:
wait for the PATCH response before the reload. Not edited (not mine).

**Observation O2 (from reading, not reproduced):** `ProjectRepositoryService.UnlinkAsync` publishes `DeleteRepositoryClone`
after the commit without the guard that Link / Update / Sync have, so with the broker down the caller would get an error for an
unlink that has happened. C12's sibling cleanup only runs on a later successful sync of the same project.

## Files

| Area | Files |
|---|---|
| Specs | new `web/e2e/api-repository.spec.ts`, `web/e2e/project-settings.spec.ts`; `web/e2e/support.ts` (additions only) |
| Compose | new `docker-compose.e2e-git.yml` (opt-in) |
| Screens | new `docs/orchestration/git-repositories/screens/settings-repository-{empty,syncing,succeeded,failed}.png` |
| Docs | ADR 0112, this report |

## Decisions implemented (G/C ids)

G12 (API E2E and UI E2E, whole suite without profile `ai`), C13 (override and `E2E_GIT_FILTER`), C1 (ADR 0112). The specs also
exercise G2, G3, G4, G6, G8, G11 and C7 on the real stack.

## Tests added

- API (12): link 201 with Location -> Succeeded -> 3 branches, `master` default first -> Sync now 202 -> Succeeded with a newer
  `lastSyncedAt` -> unlink 204, then get / branches / sync / delete 404 `Projects.RepositoryNotLinked`; token kept when omitted,
  cleared by `null` and by `""`, never in a response body or header, link shape has no credential property; missing repository
  -> `Authentication failed.`, branches 409, retry; missing default branch; 12 refused addresses (scheme, user info, query,
  fragment, host, trailing dot, IP literals) with codes and `errors.url`, link and update; outsider 404 on all six with and
  without a link, anonymous 401; second link 409; archived: link allowed, sync 409; 429 with `Retry-After` per project; filter:
  `localhost` and `sqlserver` -> `Host not allowed.` (opt-in); F1 (`fixme`).
- UI (6): board Settings button, Sidebar entry (hidden without a project, active on the page, keyboard), `/settings` redirect;
  teams and members read-only, Admin link for administrators only, opens the Projects tab; no access -> "Project not found";
  client and server URL errors with focus and `aria-invalid`; lifecycle by keyboard (link, show / hide token, Syncing,
  Succeeded, live region, branches, Escape returns focus, edit keeps the token and omits it, Remove token sends `null`, Sync
  now keeps focus, unlink cancel and confirm, focus on the heading, token in no API response, page or web storage); failed sync
  with its reason and a retry.

## Verification

All Playwright runs: from `web/` against http://localhost:3000, `E2E_MEMBER_PASSWORD` set, one worker, no retries, profile `ai`
not running. The stack had `RateLimiting__Login__PermitLimit=200` and `RateLimiting__Refresh__PermitLimit=600`.

| Command or check | Result |
|---|---|
| Full suite, override applied, `E2E_GIT_FILTER=1` | 202 passed, 20 skipped (19 AI, F1), 0 failed, 2.1 min |
| Full suite, default stack, first run | 199 passed, 22 skipped, **1 failed** (O1), 2.1 min |
| `board.spec.ts -g "reordering inside a column" --repeat-each=8` | 8 passed |
| Full suite, default stack, second run | **200 passed, 22 skipped** (19 AI, 2 filter, F1), 0 failed, 2.0 min |
| Fake token (`ghp_E2eFake`) in `docker logs` | 0 lines: api, worker, web, rabbitmq after the override run and again at the end (sqlserver at the end) |
| Stack put back to the default | api and worker recreated without the override: allow-list `github.com,gitlab.com,bitbucket.org`, limits 200 / 600 as before |
| `web/`: `npm ci`, `npm run lint`, `npm run typecheck`, `npm run build` | passed |
| Raw-colour / arbitrary-value grep (new specs and added lines of `support.ts`) | 0 matches |
| `src/`: `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `src/`: `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `src/`: `dotnet test TaskPilot.slnx -c Release` | Domain 1667 passed; Api 685 passed, 13 live skipped; 0 failed |
| Playwright with profile `ai` | NOT RUN: the lead runs it in phase 7 |
| The "no outbound network" skip | NOT RUN: the network was available, so nothing skipped for it |

While writing the UI spec, one run hung for 8 minutes: the spec focused "Sync now" before the Edit dialog had closed. The spec
now waits for the dialog and asserts the focus before the key press.

Full runs rewrite the screenshots of earlier orchestrations (finding L2 in status.md); those files were restored with
`git checkout --` and are not part of the commit. The four screenshots of this task come from the last full run.

## DECISION items

| What | Why | Rejected |
|---|---|---|
| Network skip decided by a probe from the test host | a broken Worker transport must fail, not skip | skipping on `Network error.` |
| 429 case runs always, on a project without a link | seven quick calls, no waiting, no queued work | leaving it to the Api HTTP tests |
| Filter cases use `localhost` and `sqlserver` | one loopback and one private (compose network) address | one name only |
| "Syncing" screenshot with the page's polls rewritten to Syncing | a one-second sync cannot be photographed reliably | pausing the worker; racing it |
| F1 is `test.fixme`, app code untouched | not owned by WS6 (ADR 0093) | fixing the limiter here |

## Requests for changes outside owned files

1. **Lead / WS1 - F1:** fix the sync limiter, then change `test.fixme` to `test`.
2. **Lead - `docs/adr/README.md`:** index 0112.
3. **Lead - `docs/dev/running-locally.md`** (E2E section): the repository specs need outbound access to github.com; for the filter
   cases run `docker compose -f docker-compose.yml -f docker-compose.e2e-git.yml up -d --wait api worker`, set
   `E2E_GIT_FILTER=1`, and afterwards `docker compose -f docker-compose.yml up -d --wait api worker`; screenshots go to
   `docs/orchestration/git-repositories/screens/`.
4. **Owner of `board.spec.ts` (lead):** O1.
5. **Lead / WS1, optional:** O2.
6. **Lead, optional - `.github/workflows/ci.yml`:** the new specs run in the existing e2e job when it has outbound network; the
   filter cases stay skipped unless a job loads the override and sets `E2E_GIT_FILTER=1`.
