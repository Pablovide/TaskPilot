# Agents deliver to Git: status

Lead: Claude Code. Contract: `contract.md`. Rules: `shared-rules.md`. Resume: `/orchestration <phase>`. Orca run: `run_d3b4f6f377a9`.

## Ground (27/12/2026)

| Fact | Value |
|---|---|
| Base | `feat/git-delivery` from `main` @ 51fc462 (PR #22, `feat/full-pipeline`, merged) |
| ADR numbers | last on every branch: 0163; this batch: 0164-0168 |
| Operations | 69 |
| Migrations | 2 (`InitialPostgres`, `ActivityTypeUnassignedAndSyncRequested`); this batch adds one |
| Baseline backend | Domain 2560 passed; Api 948 passed, 18 skipped (live PostgreSQL tests on); build 0 warnings; format clean |
| Baseline Playwright (Minimal) | 377 passed, 41 skipped, 0 failed; Full specs 10 passed |
| Baseline source | run on 7643eef the same day; its tree is identical to `main` @ 51fc462, so it was not repeated. CI of PR #22 green as well |
| Host | Windows 11, Docker Desktop, .NET SDK 10, Orca 1.4.324; 46 GB free on C: (worktrees), 69 GB on E: |
| Codex | codex-cli 0.161.0; one-turn probe answered |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS-S Spike | Claude Code | fixed by the prompt |
| WS0 Foundation | Claude Code | fixed by the prompt |
| WS1 Writer | Claude Code | fixed by the prompt |
| WS2 Pull requests | Codex | probe passed; Claude Code if it hits its quota |
| WS3 Delivery flow | Claude Code | fixed by the prompt |
| WS4 Web | Claude Code | fixed by the prompt |
| WS5 E2E | Claude Code | fixed by the prompt |
| review security, review correctness | Claude Code | two read-only reviewers |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground | done |
| 2 | Spike; plan fixed; WS0; integrate; migration on an empty and an existing volume | done: plan A; WS0 merged; Domain 2658, Api 978 passed, 18 skipped (live PostgreSQL on); schema script twice on an empty database and on the schema of 51fc462 |
| 3 | WS1-WS4; integrate | done: WS1 to WS4 merged, build and tests after each. After WS4: Domain 2695, Api 1230 passed, 18 skipped (live PostgreSQL on, with the adapter fixes), web lint, types, build, 193 logic tests |
| 4 | Lead: ADR index, docs greps, parity, both profiles | done: ADR index and amended ADRs, G10 grep, 69 operations, both profiles deliver (`MinimalAndFullRunsBothDeliver`, WS5 with Full) |
| 5 | WS5: suite with push off, delivery specs | done (runs of WS5): push off 407 passed, 41 skipped, 5 failed (intended contract changes, corrected, then 16 passed), smoke 4, Full 10; delivery specs 28 passed |
| 6 | Cross-review, two reviewers, max 2 cycles | cycle 1 done on 0f948b9 (security: 0 blocker, 2 major, 3 minor, 3 note; correctness: 0 blocker, 1 major, 6 minor, 4 note); fixes merged (8c8fd64: Domain 2753, Api 1273 passed, 19 skipped); cycle 2 (last) done: security 0 blocker/major/minor, 3 notes; correctness 0 blocker/major, 2 minor, 3 notes; repeated E2E run green (merged 4dc97a7) |
| 7 | Verification + final summary | done, see the final summary |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| S | Claude Code | task_e05dc8410448 | ctx_e6c77454d7fe | git-delivery-spike (done) |
| 0 | Claude Code | task_23e11d4bf56a | ctx_039305f6e0bc | git-delivery-ws0 (done) |
| 1 | Claude Code | task_3ffd48b8d85f | ctx_b67d3e130df7 | git-delivery-ws1 (done) |
| 2 | Codex | task_768500d4b750 | ctx_583ec8af13af | git-delivery-ws2 (merged; follow-up ctx_484acb76c69d fixed the findings, merged b771594) |
| 3 | Claude Code | task_06795773f3b0 | ctx_a1e47f8b1778 | git-delivery-ws3 (done) |
| 4 | Claude Code | task_76186ed7c1dc | ctx_6aeb96d272f2 | git-delivery-ws4 (done) |
| 5 | Claude Code | task_01de0c85ad92 | ctx_0f0185ad4617 | git-delivery-ws5 (done, merged 93e588b) |
| 6a security | Claude Code | task_1d4b122ad524 | ctx_2b6cb8178fbf | git-delivery-review-security |
| 6b correctness | Claude Code | task_139822df9cf2 | ctx_0d493df5770a | git-delivery-review-correctness |
| 6 fixes | WS1 / WS3 / WS4 workers | task_caa2d25b331c / task_9948cfbcbbfe / task_8f517b3f3e43 | ctx_89af999ee0e9 / ctx_f0db20b8b9bf / ctx_43f730530762 (web and flow done, merged; after the flow merge: Domain 2710, Api 1248 passed, 19 skipped) | their own worktrees |
| 6 cycle 2 | WS5 / security / correctness workers | task_82c35de9dfb3 / task_c8712801df3d / task_5c7711bb43de | ctx_b95e4a8c2b63 / ctx_47e4350a880b / ctx_2857ffc352f1 | their own worktrees |

## DECISION lines (lead)

- DECISION D1 (baseline): not run again; same tree as the one verified today. Rejected: 20 minutes for an identical result.
- DECISION D2 (contract): C3 to C13 settle what section 2 leaves open and WS1-WS4 build in parallel: own aggregate, frozen subject and saved commit id, sync after push, scope and
  ways out of the pre-checks, attempts, failure codes, pull request idempotency, CI paths. Reasons in `contract.md`.
- DECISION D3 (spike): plan A, on evidence from `git http-backend` over HTTPS on Windows and Linux. A push to a real host stays unproved until Pablo's live test.
- DECISION D4 (WS0 outside its files): the push timeout in `GitOptions.cs` and one DI line are accepted; the staleness rule needs them in the Api and the Worker.
- DECISION D5 (WS4 request): `pushedAt` and `stale` are not added to the API; the server's 409 covers what the page can only estimate. Rejected: two more fields outside G7.
- DECISION D6 (WS1): push timeout 1 to 600 s for a push with its retries. The stale limit counts two operations (read head, push) instead of three tries. The web's fixed 45 minutes must become
  50, above the longest limit the options allow (48).
- DECISION D7 (lead review of WS2): merged, and sent back with findings A to H: cleaning steps that undo each other, GitLab quick actions in the plan text, run id not searched in the body, address
  compared case-sensitively, deleted forks, 403 rate limits, connect timeouts, Bitbucket page size. WS5 starts meanwhile, since it depends on the vendors' documented shapes, not on this code.
- DECISION D8: a commit subject gets a space inside `@name`, `#1`, `!1`, `GH-1` and `://`, because a host acts on them in a commit message too ("fixes #12" closes the issue on merge).
- DECISION D9 (found by WS5): a 404 of the pull request API counts as a missing permission, since the push to the same repository has just worked. Rejected: a new code for it.
- DECISION D10 (CB-5, SA-1): the delivery stores the repository URL and is never retried against another one. After a rename the way out is a new run or a pull request by hand.
  Rejected: looking at the remote head (cannot tell a person's commits from another repository).
- DECISION D11 (SA-2, beyond G3): the default branch that the remote itself names is refused too. The sync reads it; until the first sync only the name of the link is known.
- DECISION D12 (SA-6, beyond C11): well-known files of other CI services are refused as well.
- Review, fixed by the lead: SA-7 (API adapters only for the default port), SA-8 first part, CB-7 (PostgreSQL tests in CI), CB-9. Accepted: CB-8 (one constant query more), CB-10 (one Worker only,
  documented), CB-11 (shows only while no Worker runs). SA-6 rest (CODEOWNERS, .gitmodules, build scripts): documented in git.md.
- DECISION D13 (CB-3, rest): an edit of a symbolic link, or a new path below a file nobody edits, is refused by the writer only, after the review. The file state does not show links; the delivery fails with a visible reason.
- DECISION D14 (SA-5): after a closing keyword, a word such as "UTF-8" is broken as well ("Fix UTF- 8"), because it has the form of an issue key. A list of exceptions was rejected: it would never be complete.
- Cycle 2: CB-12, CB-13, SB-1, SB-2 fixed by the lead with tests (Domain 2754, Api 1275 passed, 19 skipped). Accepted: SB-3 (a token removed while a repeated attempt waits is sent once more, to its own
  address, only to read the head), CB-16 (the page does not know the default branch of the remote; the server refuses). CB-14: databases made from an earlier state of this branch must be recreated.

## Final summary (28/12/2026)

Agents now deliver to Git. When a pipeline run succeeds and the project allows it, TaskPilot makes one commit from the validated edits, pushes it to the task's
branch and opens or reuses a pull request. The agent still gets no tools and runs nothing. With the switch off, which is the default, everything is as before.

### What changed, and how it was verified

| Id | Result | Verified by |
|---|---|---|
| G0 | **Plan A** works: LibGit2Sharp 0.32.0 commits on the depth-1 clone and pushes through a receive-pack transport of our own. Plans B (full fetch) and C (REST commits) were not needed, so there is no evidence that they would fail | spike tests against `git http-backend` over HTTPS, on Windows and Linux: new branch, second commit, refused non-fast-forward |
| G1 | `AgentDelivery`, an aggregate of its own: Pending, Pushed, Delivered, Conflict, Failed. A delivery problem never changes the run | domain tests, PostgreSQL tests, E2E with a Worker restart between push and pull request |
| G2 | `AllowAgentPush` per link, off by default; needs a stored token; a new URL or a removed token turns it off | domain, API and UI tests; upgrade check: off for all 28 existing links |
| G3 | The default branch is refused, also the one that the remote itself names; a new run waits for the delivery and for the sync after it | domain tests, E2E, security review |
| G4 | One commit per run, same id on a retry; the diff must equal the reviewed patch; a moved branch is a Conflict | writer tests against a local Git server, crash tests, E2E |
| G5 | GitHub, GitLab and Bitbucket adapters; other hosts get the push only | adapter and body tests, one E2E per host, **all simulated** |
| G6 | A push session allows one ref and one command; pinned connection; token never in logs or answers; CI files refused | hostile-caller tests, canary test, token search after each delivery E2E, security review by attack |
| G7 | `delivery` in the run and on the board card, `RetryAgentRunDelivery` in, `ApproveAgentRunProposal` out (69 operations as before), two activity types, one migration | parity tests, redocly, upgrade check below |
| G8 | Switch in the settings, dialog texts, delivery line, retry, pull request chip, timeline | logic specs, UI E2E, screenshots in `screens/` |
| G9 | Simulated Git host for the E2E, `Git__TestHosts` refused outside Development, live test for Pablo | below; the live test is **NOT RUN** |
| G10 | ADRs, architecture, domain, schema, running-locally, `.env.example` | grep of the G10 phrases: no contradiction left |

### Checks on the final code (4dc97a7; later commits change one test and this file)

| Check | Before | After |
|---|---|---|
| Domain tests | 2560 | 2754 passed |
| Api tests, live PostgreSQL on | 948 passed, 18 skipped | 1275 passed, 19 skipped (the new one is the live test) |
| Playwright, push off, Minimal, empty volumes | 377 passed, 41 skipped | 418 passed, 74 skipped, 1 failed: a race in an old test, fixed, then 9 of 9 passed (33 of the skipped are the delivery specs, run apart) |
| Playwright Full specs | 10 passed | 10 passed |
| Playwright delivery specs | - | 33 passed with Minimal, 33 passed with Full, both on the upgraded volumes |

Build 0 warnings, format, web lint, typecheck and build clean; 196 logic tests outside the stack as well.

**Upgrade, on compose volumes of the base branch.** The stack of 51fc462 was filled by its own specs (23 runs, 49 tasks, 28 repository links, 440 activity entries). After the
start of the new version on the same volumes every one of the 22 tables had the same rows, compared by hash without the two new columns; the delivery table was empty.
The delivery specs then ran on that data.

**One interrupted run.** In the first attempt of the whole suite Docker Desktop ended in the middle, at about 10:50; every failure was a refused connection. Its logs show
no crash and no reason. Docker was started again and the whole suite was repeated from empty volumes; the table has that second run.

**One failed test.** `api-repository.spec.ts`, "token: omitted keeps it...", got a 409: it changed the link twice while the Worker wrote to it. The code of that path is the one
of `main`: one save, and a 409 when another writer was first; nothing is lost. The test now waits for the sync. Only that spec was run again, because only that test changed.

**Not run:** the live test; any push or pull request to a real host; the CI workflow (nothing was pushed), which has a new delivery step and a PostgreSQL service.

### Verified only against simulated services

All three hosts. The Git side is the real `git http-backend`; the pull request APIs are fakes written from the vendors' documentation. A real host can still differ in
token rights, answers, rate limits and push rules. For Bitbucket the documentation contradicts itself on Bearer for personal API tokens: use a repository access token.

### First real delivery on GitHub (steps for Pablo)

1. Make a small private repository for this, with one commit on `main` and no CI.
2. GitHub, Settings, Developer settings, Fine-grained tokens: only that repository, **Contents: Read and write** and **Pull requests: Read and write**, short expiry.
3. Live test first (Git Bash). It pushes a branch `taskpilot-live/...` and prints the pull request; it does not clean up:

   ```bash
   cd src
   read -rs TASKPILOT_GIT_LIVE_TOKEN && export TASKPILOT_GIT_LIVE_TOKEN
   export TASKPILOT_GIT_LIVE_REPO=https://github.com/<owner>/<repository>
   dotnet test TaskPilot.slnx -c Release --filter Category=LiveGitDelivery --logger "console;verbosity=detailed"
   unset TASKPILOT_GIT_LIVE_TOKEN TASKPILOT_GIT_LIVE_REPO
   ```

4. Then the application: put `POSTGRES_PASSWORD` in `.env` (the present file has none) and optionally `App__PublicUrl`; `docker compose up --build -d --wait`.
5. Project settings, Repository: link the URL with the token, save, wait for the sync, then switch on **Allow agents to push**.
6. Hand a small task to the agent. The dialog must name the branch and the pull request. After the run the task is in Review with the pull request chip.
7. Review and merge on GitHub, then move the task to Done yourself. Close the test pull request, delete its branch, revoke the token.

GitLab and Bitbucket: same steps, token rights in `docs/dev/running-locally.md`.

### ADRs

- Written: 0164 (agents deliver to Git), 0165 (push from the shallow clone), 0166 (push safety and test hosts), 0167 (pull request adapters), 0168 (delivery lifecycle and recovery).
- Superseded: 0009. Amended: 0045, 0107, 0108, 0109, 0110, 0126, 0127, 0129, 0130, 0132, 0133, 0141, 0146, 0160.

DECISION lines: D1 to D14 above, C1 to C17 in `contract.md`, and those of each worker in its report.

### Known limits

- **CI:** the CI of the linked repository can run on the push, before anybody has reviewed the change. The CI file rule covers known file names, not build scripts that a CI calls.
- One token per project reads and writes; its rights are only known at the first delivery.
- TaskPilot does not notice a merge or a closed pull request. Pablo moves the task to Done.
- Hosts other than the three get the push without a pull request.
- After a lost answer of the host the page says that the commit is not confirmed; it cannot say more.
- A person who pushes on top between a crash and the next attempt gets a Conflict. The way out is a new run.
- A change of the repository link at the moment the Worker writes to it answers 409; try again. As in `main`.
- One Worker only: the lock on a clone is per process.
- A database made from an earlier state of this branch must be recreated (the migration was regenerated in the review). `main` upgrades normally.
- "UTF-8" after a closing keyword becomes "UTF- 8" in a commit subject (D14).

### Impact on the TFG report

- Scope section: agents no longer stop at a patch; commit, push and pull request are in scope. Merging and running code stay out.
- Objective G4 and Table 2, row 14: implemented, verified against simulated services; say so until the live test has run.
- Ethics: a person approves in the pull request; nothing reaches the default branch by itself; one token with write access; unreviewed code can reach a CI.
- Tools table: no new package. `git http-backend` in the tests only.
- Risks: write access to repositories, the CI on push, a changed vendor API.
- 2.3.3: the delivery after the pipeline. 2.4: what of the model's text reaches a commit and a pull request, and its cleaning. 2.5: push transport, address filter, token
  handling, `Git__TestHosts`. 2.6: delivery states, idempotent retry, recovery. 2.10: simulated host, crash points, upgrade check, two reviews and their findings.
- Tables 12 and 14: the test counts above; review findings (cycle 1: 3 major, 9 minor; cycle 2: 2 minor; all fixed or accepted with a reason).
- Architecture figure: Worker to the Git host (push) and to the pull request API. ER and domain figures: `AgentDeliveries`, `AllowAgentPush`, `RemoteDefaultBranch`.
- Appendix A: `RetryAgentRunDelivery` replaces `ApproveAgentRunProposal`; 69 operations. Appendix B: token steps for each host and the switch.
- Counts: last ADR 0168, 3 migrations, 69 operations.

### Merge order

Only `feat/git-delivery` into `main`. It holds every worker and review branch (`Pablovide/git-delivery-*`), and its base is `main` @ 51fc462. It is **not merged and not
pushed**; that is for Pablo. The worker worktrees and branches are left in place. Our test stacks and their volumes are removed; the Ollama models and older volumes are kept.
