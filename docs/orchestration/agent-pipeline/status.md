# Agent pipeline orchestration status (tasks 3.7 + 3.8)

Lead: Claude Code on `feat/agent-pipeline`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below. Contract: `contract.md` (P1-P12 verbatim + lead amendments C1-C30). Shared worker
rules: `shared-rules.md` (section 0 + shared rules of the prompt, part of every brief).

## Environment

| Item | State |
|---|---|
| Base | `feat/agent-pipeline` from `main` @ 63281a0 (3.6 merged ed43b47 + `ci(e2e)` commit) (C1) |
| Baseline backend | `dotnet build TaskPilot.slnx -c Release` 0 warnings 0 errors; `dotnet format --verify-no-changes` clean; `dotnet test` 2006 Domain + 760 Api passed, 14 skipped (live/opt-in) |
| Baseline web | `lint`, `typecheck`, `build` pass |
| Baseline Playwright | not rerun in phase 1 (P2): 3.6 phase 7 on the same code: e2e override 238 passed / 23 skipped / 0 failed; `--profile ai` 256 / 5 / 0 |
| Operations | 60 of 66 implemented (coverage.md); 3.7/3.8 add `DownloadAgentRunProposalPatch` (67) |
| Orca CLI | 1.4.261 |
| Docker | 20.10.22 (Docker Desktop started by the lead in phase 1) |
| Ollama | image `ollama/ollama:0.40.18`; volume `taskpilot_taskpilot-ollama-data` holds `qwen2.5:0.5b` and `qwen2.5:3b` |
| Toolchain | .NET SDK 10.0.301, codex-cli 0.161.0 |
| Codex | probe OK: codex-cli 0.161.0, approval `never`, sandbox `danger-full-access`, .NET 10.0.301, Release build 0/0, commit aa74266 on its scratch branch with the configured identity, no attribution (P3) |
| Figma MCP | checked by WS4 |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS0 Foundation | Claude Code | Claude-only in the prompt; critical path |
| WS1 Memory + hand-over | Claude Code | Claude-only |
| WS2 Pipeline | Claude Code | Claude-only |
| WS3 Infrastructure + API | Codex | "Claude Code or Codex", probe passed; tests and ADR listed by name (C28) |
| WS4 Web | Claude Code | Claude-only (Figma MCP) |
| WS5a LLM stub | Codex | "Claude Code or Codex" for the stub; tests listed by name (C28) |
| WS5b E2E specs | Claude Code | Claude-only |
| review | Claude Code | prompt: Claude Code reviewer with Figma MCP |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, Codex probe, Ollama models, contract, status, briefs) | done |
| 2 | Dispatch WS0; integrate; migrations; db/init; checks | done: WS0 merged 8097634; migration `AgentPipeline` + options binding 363b275 (M1) |
| 3 | Dispatch WS1-WS4 + WS5a; integrate WS2, WS1, WS3, WS5a, WS4 | done: WS2 0a46b54, WS1 8346a9a, WS3, WS5a, WS4 merged; config + docs (M3, M4) |
| 4 | Lead changes (ADR index, coverage, parity, overview, greps) | done (M5, M6) |
| 5 | Dispatch WS5b against the e2e stack; integrate | DONE: WS5b merged (be755e6), defects D1-D4 fixed (8bca7d6); whole suite 264 passed / 23 skipped / 0 failed; Domain 2211 + Api 794 (14 skipped) |
| 6 | Cross-review (max 2 cycles, both used) | review 1: 2 high, 7 low (review1.md, ee7ab47); fixed R1-01/02/03/06/07 (61c9d1a), accepted R1-04/05/08/09; whole suite 264/23/0. Review 2 (review2.md, c6391e2): all fixes confirmed, R1-02 live 6/6, 3 new low |
| 7 | Verification + final summary | done (see Final summary) |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| codex-probe | Codex | task_ccb4293c8839 | ctx_853042cf6e85 | `~/orca/workspaces/TaskPilot/pipeline-codex-probe` (removed after the probe; run_abd04012c1e4) |
| 0 | Claude Code | task_ddb65c731a6b | ctx_2a47758c36fc | `~/orca/workspaces/TaskPilot/feat-agent-pipeline-ws0` (from 146021b) |
| 1 | Claude Code | task_43886ea9043d | ctx_bb1d0cf49b5b | `~/orca/workspaces/TaskPilot/feat-agent-pipeline-ws1` (from 992bc5f) |
| 2 | Claude Code | task_6a1008d12e76 | ctx_0146f7891c1d | `~/orca/workspaces/TaskPilot/feat-agent-pipeline-ws2` (from 992bc5f) |
| 3 | Codex | task_6a0cfcc010a6 | ctx_1df8f72eb4b3 | `~/orca/workspaces/TaskPilot/feat-agent-pipeline-ws3` (from 992bc5f) |
| 3 (send-back) | Codex | task_8241e6ba0495 | ctx_a735421421f3 | same worktree (follow-up of ctx_1df8f72eb4b3) |
| 4 | Claude Code | task_fdf25dfaba67 | ctx_9680d22bd4a9 | `~/orca/workspaces/TaskPilot/feat-agent-pipeline-ws4` (from 992bc5f) |
| 5b | Claude Code | task_7d65a62e7ded | ctx_c8bccee5574e | `~/orca/workspaces/TaskPilot/feat-agent-pipeline-ws5b` (from ee09f95; e2e stack running) |
| 5b (retry) | Claude Code | task_7d65a62e7ded | ctx_5467eef87bce | same worktree (retry of ctx_c8bccee5574e, which hit the session limit after 46a247d and sat idle; stopped) |
| 5a | Codex | task_2dd6069f6441 | ctx_ed50da170ee7 | `~/orca/workspaces/TaskPilot/feat-agent-pipeline-ws5a` (from 992bc5f) |

## DECISION lines (lead)

- DECISION P1 (base): `main` holds 3.6 (ed43b47) plus one CI commit (63281a0); the branch starts there (C1).
- DECISION P2 (Playwright baseline): not rerun in phase 1. `main` equals the 3.6 phase-7 code plus a CI-only commit; the full
  suite runs in phases 5 and 7 anyway. Rejected: a double full run now (time, host memory).
- DECISION P3 (Codex probe): passed (Environment). Its worktree is removed with `orca worktree rm`; its branch (one probe commit,
  not merged) is kept: deleting it needs `-D` and section 0 forbids forcing.
- DECISION P4 (agents): WS3 and WS5a to Codex (C28); the rest Claude Code as the prompt fixes.
- Contract amendments C1-C30: see contract.md (review loop count, profile shape, missing context as a stage outcome, no double
  usage, stage fields and event, RecordStageAsync, resume, stage records, base commit, file reader port, cross-module hand-over
  port, pre-check order, activity, summary writer as an in-process handler, P5 handler details, memory provider, options, fixed
  reasons, contract shapes, patch name, stage budgets, start checks, fixture repository, stub echo, board chip, web data, agents,
  out of scope, errors).
- DECISION M1 (phase 2): WS0 merged (8097634; Domain 2083 + Api 760 passed, 14 skipped; redocly 0/0, bundle without diff;
  ADRs 0123-0126). Its 16 DECISIONs accepted; notable: test names without underscores (CA1707 is an error), schema names stay
  kebab (`planner-output`) and the stub detects the stage by schema properties (Ollama sends only the schema body; WS5a brief
  updated), every schema property required with nullable unions, `AssignTaskResult.Run` is the aggregate, `NotSupportedStageRecorder`
  throws until WS2 replaces it. Lead: migration `AgentPipeline` (the scaffolder's data-loss warning is `TaskSummaries.Body`
  nvarchar(max) -> nvarchar(4000), matching the domain cap; file-scoped namespace applied by `dotnet format`), db/init regenerated
  idempotent (BOM/CRLF stripped), `PipelineOptions` bound from `Agents:Pipeline` and validated at Api and Worker startup (Full
  refused with the C18 text), ADR index rows 0123-0126. Build 0 warnings, format clean, tests green.
- Finding W1 (WS3, Codex, first pass a7092ec): only the file reader and ADR 0132; proposal, patch download, summaries, run fields,
  board fields and all named tests missing; the worker itself reported `failed`. Same Codex pattern as 3.5b and 3.6. Sent back
  (follow-up ctx_a735421421f3) with an ordered checklist and "finish the rest even if one item cannot be done".
- WS5a (Codex) done: 6e1ec1e, every named stub test present (lead-checked by name), `node --test` 23/23 green, compose override valid, ADR 0134 (stub part). Waits for the integration order (after WS2, WS1, WS3).
- WS4 (Claude Code) done: c1e9308, e1de6a8; lint/typecheck/build green, colour grep 0; Figma MCP read 2:445 and 2:257
  (deviations in ws4-report.md); ADR 0133. Its test requests (pure helpers, smoke.spec Reassign, ActivityTypes 19) were added to the
  WS5b brief. Waits for the integration order (last).
- DECISION M2 (WS2 integration, 0a46b54): WS2 (Claude Code; 4fa6461, a53349f, 476fb75) merged without conflict; all 37 named tests present (lead-checked by name), ADRs 0129-0131 (index rows added). Domain 2136 + Api 760 passed. The Worker's handler resolution needs WS1's `ITaskMemoryProvider` and WS3's `IRepositoryFileReader` registrations: the Worker host is not started before WS1 and WS3 are in. Its stub request (planner lists every edited file) matches WS5a's scripts.
- DECISION M3 (WS1 + WS3 integration): WS1 (Claude Code; 92979cf, 48d206c, ee4fad1; all 51 named tests present, ADRs 0127-0128)
  merged 8346a9a. Conflicts: `ITaskMemoryProvider` add/add (WS1's version with `BudgetFor` kept; WS2's test fake gained it),
  ai-layer.md (WS2's "Pipeline handler"/"RecordStageAsync" and WS1's "Memory section" both kept), a duplicate `Agents.Memory`
  convention allowance (CA2244) removed. WS3 second pass (Codex; 1928379, 6e8d1fb, 361b90f; all 25 named tests present, ADR 0132)
  merged: domain DI conflict (both registrations kept), convention allowances (memory namespace: union of WS1's and WS3's,
  unused constants removed). Worker wiring checked: memory provider (AddDomain), file reader (AddAgentWorker), pipeline handler
  (AddPipelineAgent), templates embedded from the same assembly. Build 0 warnings, format clean (line endings of two lead-edited
  files normalised), Domain 2209 + Api 794 passed, 14 skipped.
- DECISION M4 (WS5a + WS4 integration, config): both merged without conflict; web lint/typecheck/build green on the integrated
  branch, stub 23/23. ADR index rows 0127-0134. `Agents__Pipeline__*` and `Agents__Memory__Share` defaults in compose (Worker; the
  Api gets `Agents__Pipeline__Profile`), commented in `.env.example`, a paragraph in running-locally.md. No seed task for the live
  smoke: the live spec creates its own task through the API, as 3.6's analyst-live spec did (rejected: a DemoDataSeeder change
  that every environment would carry). WS4's optional asks (wider dialog size, "Patch ready" card chip) not done: no contract or
  component change for polish within the time box (P10 does not require them).
- DECISION M5 (operation count): 64 of 67 implemented, not the 65 the prompt expected. The four 501 operations that became real are
  GetAgentRunProposal, DownloadAgentRunProposalPatch, ListTaskSummaries, AddTaskSummary; AssignTask was already counted (only its
  agent branch was 501). Still 501: ApproveAgentRunProposal (M14), ListTaskCheckpoints / AddTaskCheckpoint (8b).
- DECISION M6 (phase 4): coverage.md status and requested-changes rows (ProposalNotFound, G4, G7, AssignTask 202 closed);
  overview.md (pipeline paragraph, hand-over + pipeline sequence replacing the "target flow", module map ports); architecture
  index row for agents/pipeline.md. Parity: runtime-vs-contract and authorization parity green at 67 in Api.Tests. Greps: no
  Microsoft.Extensions.AI / OllamaSharp / LibGit2Sharp in the Domain projects; `Process.Start` only in the P12 test that runs
  `git apply --check` when git exists (EditSetTests); no Git write API (Commands.Checkout/Commit/Stage/Push/Fetch,
  Network.Push, Index, ObjectDatabase.Create) in src/; Information/Warning logs of the pipeline, choreography, hand-over and
  memory code carry event names, run ids, codes and counts only.
- WS5b first attempt (ctx_c8bccee5574e) hit the Claude session limit after committing 46a247d; the resume `send` was not delivered to the errored chat (idle 3 h). Stopped with `worker-stop` and retried on the same task and worktree (ctx_5467eef87bce) with a resume note.
- DECISION D1 (WS5b): the LLM stub sent PascalCase enums (`Modify`, `Pass`, finding `Correctness`) that the schema validator rejects. Fixed in the stub (camelCase schema names, finding `other`) plus a stub test tying the values to the schema; the validator stays exact. Rejected: relaxing the validator to case-insensitive (Ollama models are constrained by the same schema, so the stub was wrong).
- DECISION D2 (WS5b): the hand-over dialog stayed open because `agentTarget` read the live assignee, which unmounted AgentForm before its onSuccess. Fixed like the earlier mode bug: whether the task was agent-assigned is fixed when the dialog opens. Rejected: moving onClose to the hook (would close other callers' dialogs).
- DECISION D3 (WS5b): CancelAgentRun (no If-Match) answered 412 when it raced the Worker's Start/heartbeat write. CancelAsync now re-reads and re-applies up to 3 times on PreconditionFailed (unit tests CancelRetriesAfterAConcurrentWorkerWrite, CancelGivesUpAfterThreeConflicts). Rejected: a raw SQL update bypassing the aggregate.
- DECISION D4 (lead, found once D1 was fixed): GetAgentRun listed stages in storage order (Reviewer first). The repository includes `Stages.OrderBy(At)`. Rejected: sorting in the API mapper only (the handler's resume reads `Stages[^1]` too).
- The UI spec expected the Reviewer chip to read "done"; the WS4 helper shows "passed · Review n/3" by design, so the spec was corrected.
- Review 1 triage (lead):
  - FIXED R1-01 (high): the three templates say section entities stand for raw characters; `EditSet` retries an escaped `search` decoded (replacement decoded too) only when the raw search is absent, so a file that really contains `&lt;` keeps its literal match. Tests ModifyRawSearchWithGenericsAndAndAndReplaced, ModifyEscapedSearchCopiedFromThePromptIsDecoded, ModifyLiteralEntityInFileIsNotDecoded. Rejected: unescaped files section (it is the delimiter defence).
  - FIXED R1-02 (high): `TaskItemRepository` includes Reassignments/Summaries/Comments ordered by time, and the hand-back, run summary and memory provider order by `At` themselves. Tests HandBackGoesToTheLatestDelegatorWhateverTheLoadOrder, MemoryLatestHandoverByTimeNotListPosition (they reverse the list as a fresh load may).
  - FIXED R1-03 (low): docs name 400 `Validation.Failed` with `errors.body` / `errors.outcome` (request validation answers before the domain codes); Api tests assert the code.
  - ACCEPTED R1-04 (low): entries with equal `OccurredAt` already tie-break on Id, so paging is stable; the visual order of two same-instant entries is not a contract.
  - ACCEPTED R1-05 (low): "Teammate" appears only for a non-member (the admin in the screenshot); members resolve to names. Display names in the reassignment read model are a follow-up.
  - FIXED R1-06 (low): the card row wraps, the chip moves below the full assignee name.
  - FIXED R1-07 (low): the run panel shows "Review n/3" only once the Reviewer ran or is next.
  - ACCEPTED R1-08 (low): the budget holds (escalates TokenBudget, never overruns); a files budget in the planner prompt is 9b work.
  - ACCEPTED R1-09 (low): repository-file injection stays covered by the named unit tests; the fixture repository cannot be made hostile.
- Review 2 triage (lead), last cycle:
  - FIXED R2-01 (low): the docs say a missing `outcome` fails JSON binding under `errors.body` (the message names `outcome`), as the API answers.
  - ACCEPTED R2-02 (low): an escaped `replace`/`content` with a raw-matching search is written literally. The templates now forbid escaped output and the reviewer template points at `&amp;lt;` in a diff; guessing intent would corrupt files that really contain entities.
  - ACCEPTED R2-03 (low): the ordered includes are covered by the reversed-list unit tests and the live R1-02 rerun (6/6); a SQL-backed repository test is follow-up work.
  - Review 2 created a stray task TP-70 in the seeded project; phase 7 starts from `docker compose down -v`, which removes it.

## Final summary (tasks 3.7 + 3.8)

Branch `feat/agent-pipeline` (50 commits over `main` @ ed43b47, never pushed). Requirement 8a (task memory, human<->agent
reassignment) and 9a (minimal pipeline) are delivered as one flow: a member hands a ToDo/Doing task to the AI Agent with an
instruction, a working branch and a context note (202 + run); the Worker runs Planner -> Implementer -> Reviewer (review loop
N = 3) over the task, its memory and the repository at a recorded base commit; the task moves ToDo -> Doing -> Review on its own;
the result is a validated change proposal (plan, structured edits, unified diff, `.patch` download) and a per-run summary in the
task memory. Missing context sends the task back to Backlog and its delegator; other escalations flag it blocked with the agent
kept. Agent -> human is refused (409 `Tasks.AgentRunActive`) while a run is active. Nothing writes to Git (ADR 0009).

| Check | Result |
| --- | --- |
| Build (Release) | 0 warnings, 0 errors |
| Domain tests | 2216 passed (baseline 2006) |
| Api tests | 794 passed, 14 skipped (baseline 760) |
| `dotnet format --verify-no-changes` | clean |
| redocly lint / bundle | valid; bundle and JSON fixture re-bundled after the AddTaskSummary error docs, then stable |
| Implemented operations | 64 of 67 (still 501: ApproveAgentRunProposal, ListTaskCheckpoints, AddTaskCheckpoint) |
| Web lint / typecheck / `next build` | clean |
| LLM stub `node --test` | 24 passed |
| Playwright, e2e override, fresh DB | 263 passed, 23 skipped, 1 failed then passed on rerun (flaky focus check in `project-settings.spec.ts:212`, 3.5b, unrelated); baseline 238/23 |
| Playwright, e2e override + `--profile ai`, fresh DB | 264 passed, 24 skipped (the opt-in live spec), 0 failed |
| Cross-review | 2 cycles: review 1 2 high + 7 low (5 fixed, 4 accepted), review 2 confirmed every fix, 3 new low (1 fixed, 2 accepted) |

**Live smoke** (`--profile ai`, Ollama `qwen2.5:3b` on CPU, one run, `E2E_PIPELINE_LIVE=1`, `web/e2e/pipeline-live.spec.ts`;
G6 data, not a gate): sample task "Change the README greeting" on octocat/Hello-World -> Succeeded, stages Planner:Pass,
Implementer:Pass, Reviewer:Pass, 0 review loops, 6681 tokens, 1 attempt, 63.8 s end to end; the edits passed the validator and the
7-line patch touches only README; task moved to Review with the agent assigned, not blocked.

Defects found and fixed by the lead during integration: D1 stub enum casing, D2 hand-over dialog stayed open, D3 cancellation
412 on a race with the Worker, D4 stage order (and R1-02, the same class for reassignments, summaries and comments).

Not done / follow-ups: Figma MCP comparison of `8:292` (components) NOT RUN in review 1; `Agents.ProviderNotConfigured` and
repository-file injection not probed live (unit-tested); a SQL-backed load-order test (R2-03); display names in the reassignment
read model (R1-05); a files budget hint for the planner (R1-08). Out of scope by decision: Approve (M14), checkpoints (8b),
architect/tester (9b), test execution (M13).

Housekeeping: worker branches `Pablovide/feat-agent-pipeline-ws*` and `-review1/2` kept; their worktrees are left for Orca.
Stack torn down. DECISION (lead, phase 7): the teardown used `--profile ai down -v`, which also removed the Ollama model volume
(the prompt asked for a plain `down -v`, which keeps it). `qwen2.5:3b` and `qwen2.5:0.5b` were pulled again and the `ollama`
container removed, so the machine ends with the models present and no containers running.
