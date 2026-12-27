# WS5 report: E2E, live test, CI, screenshots

## Summary

A delivery now runs end to end in a browser, the real API, Worker, broker, PostgreSQL and writer against a simulated Git host. All 28 delivery
cases pass with the adapter fixes of WS2 merged (3e19e6d, which contains b771594). Two defects were found on the way, both in the pull request
adapters, both fixed by WS2. The token is in no log, no table, no broker file and no clone. No push went to a real service, no credential of this
machine was used, and the live test was **not run**.

## Files

- `docker-compose.e2e-delivery.yml` (new): `git-host`, and the settings of api and worker for it.
- `web/e2e/fixtures/git-host/` (new): HTTPS Git server (`git http-backend`) and the fakes of the three APIs, in `node:22-bookworm`, nothing installed.
  The certificate authority is made at start and lives in a volume. One port, on 127.0.0.1, for the tests.
- `web/e2e/fixtures/llm-stub/` (changed): scenarios `pipeline-delivery`, `pipeline-hostile`, `pipeline-ci-file`.
- `web/e2e/delivery-support.ts`, `api-delivery.spec.ts`, `delivery-ui.spec.ts` (new).
- `web/e2e/api-repository.spec.ts`, `project-settings.spec.ts` (changed, see "What failed first").
- `src/TaskPilot.Api.Tests/Infrastructure/Git/Push/LiveGitDeliveryTests.cs` (new): the opt-in live test.
- `.github/workflows/ci.yml`, `docs/dev/running-locally.md` (changed). `docs/orchestration/git-delivery/screens/` (new, 7 pictures).

## Decisions implemented

G9: every E2E scenario, the live test, CI, screenshots. Checked end to end: G1 (switch off = patch), G2, G3 (one commit, retry), G4 (default branch and CI
files refused, no other ref changed), G5 (three adapters), G7, G8; C4, C5, C9, C10, C15.

## Tests added

`api-delivery.spec.ts` (22), results read from the Git server itself:
- `a succeeded run becomes one commit and a pull request`
- `<host>: a second run waits for the sync, adds a commit and reuses the pull request with one comment` (GitHub, GitLab, Bitbucket)
- `a host without an adapter gets the commit and no pull request`
- `closed pull requests and those of a fork are left alone and a new one is opened`
- `a branch that moved is a conflict: nothing is pushed, a retry is refused and a new run on the new commit delivers`
- `a branch that moves between the look at its head and the push is a conflict too`
- `a missing write permission is named, and the retry delivers once it is granted`
- `a failing pull request keeps the push, and the retry only does the pull request`
- `a Worker that dies between the push and the pull request ends with one of each`
- `a Worker that is <stopped before the host has the commit | killed before the host has the commit | killed after the host took the commit, before the
  answer> ends with one commit and one pull request` (3)
- `a host that does not answer in time is a failure with its own code, and the retry delivers`
- `agent push switched off during the push stops before the pull request; switched on again, the retry finishes`
- `without agent push the change stays a patch, CI files included, and the host sees no write`
- `the default branch is refused at the hand-over`
- `an edit of a CI file is refused with a clear reason and nothing is pushed`
- `text that a Git host acts on arrives without its effect`
- `the consumer dead-letters what it cannot read, ignores what is finished, and the sweep replaces a lost message`
- `the token is nowhere: logs, database, broker, clones` (each search also looks for a text that must be there, so an empty search cannot pass)

`delivery-ui.spec.ts` (6):
- `the switch needs a token, is saved with the link and is shown in the settings`
- `hand over in the dialog, follow the delivery to its pull request on task, timeline and board`
- `a conflict says what to do and offers no retry`
- `a refused push and a failed pull request name the reason, and Retry delivery finishes them`
- `without agent push the dialog says patch and the task shows no delivery`
- `the token is nowhere: logs, database, broker, clones`

`server.test.mjs` (2): `pipeline-delivery: the second run changes the greeting of the first`; `pipeline-hostile: the plan has text that a Git host acts on;
pipeline-ci-file edits a workflow`.

`LiveGitDeliveryTests` (1, opt-in): `PushesANewBranchAndOpensOnePullRequest`.

## ADRs

None, as the brief says.

## Verification

| Command | Result |
|---|---|
| Whole Playwright suite, push off, Minimal, in the three groups, then `smoke` | 407 passed, 41 skipped, 5 failed; 4 passed (`smoke`) |
| The two files of those 5 after the change below | 16 passed, 2 skipped |
| Full specs, push off, Full | 10 passed |
| Both delivery specs, Minimal, after the merge | **28 passed** (107 s) |
| Both delivery specs, Full, before the merge | 26 passed, 2 failed (the two defects) |
| Full after the merge: happy path, second run on each host, hostile text, token search | 6 passed |
| CI step rehearsed: recreate `git-host`, api, worker (15 s) and both specs | 122 s after the merge, 157 s at worst; under the 5 minutes |
| `dotnet build` / `dotnet format --verify-no-changes`, after the merge | 0 warnings, 0 errors / clean |
| `dotnet test`, after the merge | Domain 2695 passed; Api 1210 passed, 39 skipped (opt-in live tests, this one included) |
| `npm run lint`, `npm run typecheck`, `npm run build` | clean |
| `node --test` of the stub | 35 passed |
| `docker compose config` with and without the Full override | valid |

**Not run:** the live test; the CI workflow on GitHub (only its commands, locally, on Windows); the push-off suite and the whole Full delivery run again after
the merge, which changed only the pull request adapters and documents; the `LiveSql` tests.

### What failed first, and why

- Push-off suite, 5 cases: `allowAgentPush` in the repository response (G7) and the switch in the tab order of the form (G8). Intended changes; the
  assertions now expect them, with the switch off.
- **Defect (WS2, fixed):** Bitbucket answers 400 to `pagelen=100`, so every Bitbucket delivery ended Pushed with `PullRequestRejected`.
- **Defect (WS2, fixed):** `Resolves: #3`, a closing keyword with a colon, arrived in the body intact.
- My own mistakes: Git's first request carries no credential (now allowed as a 401); a hold on the host set after the sync had finished; an edit of the
  link while a sync ended (409 "Try again", documented behaviour); a stub plan that did not list the CI file, so the refusal had another reason.
- After the merge I changed two assertions for the new body format: texts are compared without the Markdown escapes, and an escaped `\<` is not HTML.

## DECISION items

- **Pictures show `github.com`.** The texts of the dialog and settings depend on the host name, so for the settings, dialog, task, timeline and board
  pictures the GET answers are rewritten from `github.e2e.test` to `github.com` in the browser. All assertions on deliveries run before that, on the
  real answers. The dialog sentence "and a pull request will be opened" and the GitHub permission text are only seen in that state. The conflict and push refused
  pictures are not rewritten.
- **An extra picture**, `task-push-refused.png`, because the reason and the retry button are in none of the others.
- **One fixed wait** of 4.5 s: that the page stops polling after the final state can only be seen by waiting.
- **CI runs the delivery specs in Minimal only.** Full was checked here; it would double the step.
- **The live test asks for its pull request twice**, to check the real list request of the host. That can add one comment. It has an optional third
  variable for a default branch other than `main`, and it does not clean up, so that the result can be looked at.
- **The specs stop and kill the Worker**, so they cannot run in parallel with others.

## Requests outside owned files

- **WS2 or WS3, small, found by reading, no test covers it:** `PullRequestClient` maps a 404 of the pull request API to `RepositoryNotFound`
  (`PullRequestClient.cs:375`). That code is not in `AgentDeliveryFailures.KeepsPushed`, which the port requires, so the flow records `Unexpected`. Hosts
  can answer 404 when a token may not see a private repository; the person then reads no useful reason. The push is kept and the retry works.
