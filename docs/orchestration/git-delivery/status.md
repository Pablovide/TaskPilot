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
| 6 | Cross-review, two reviewers, max 2 cycles | cycle 1 done on 0f948b9 (security: 0 blocker, 2 major, 3 minor, 3 note; correctness: 0 blocker, 1 major, 6 minor, 4 note); fixes merged (8c8fd64: Domain 2753, Api 1273 passed, 19 skipped); cycle 2 (last) done: security 0 blocker/major/minor, 3 notes; correctness 0 blocker/major, 2 minor, 3 notes; repeated E2E run interrupted by a usage limit |
| 7 | Verification + final summary | |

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

## Resume here

1. WS5 (ctx_b95e4a8c2b63, task_82c35de9dfb3) hit its usage limit in the repeated E2E run; Orca continues it at 2026-12-28T02:00Z. It has uncommitted changes in its worktree and works on 8c8fd64: tell it to
   merge `feat/git-delivery` again (texts and two small fixes since then). CB-15, the manual sync in the conflict test, is part of its task.
2. Integrate WS5, then phase 7: backend and web commands, whole suite with the e2e override, delivery specs, upgrade check on a volume of the base branch, `down -v` of our own projects only
   (keep `taskpilot_taskpilot-ollama-data`), final summary in this file. The branch stays unmerged and unpushed.

