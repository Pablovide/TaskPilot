# Cross-review 1 - full agent pipeline (9b)

Reviewed: `c7a7948..5f635f9`, read-only. Findings: **0 blocker, 1 major, 2 minor, 3 notes**.

## Verdicts

| Letter | Verdict | Main evidence |
|---|---|---|
| (a) F0 | Pass | Golden test green on `c7a7948` and here; no other Minimal change found |
| (b) Feedback and resume | Pass | 150 random Full runs, 1522 resumes: same prompts, same ending, no stage twice |
| (c) Honesty | Pass, one note (R1-04) | The fixed line or label stands before the tester's text in every product view and in task memory |
| (d) Untrusted content | Pass | Closing-tag injection stays escaped in every prompt; UI renders text |
| (e) Endings | Pass on termination; **R1-01** on what the stages are given | Every run probed ended terminal with a fixed reason |
| (f) A1 | Pass | Persistence and `db/init` diff is 0 bytes |
| (g) Tests, CI, documents | Two test gaps (R1-02), one wrong sentence (in R1-01) | Mutations below |

## Findings

### R1-01 - major - Full cuts the task, the instruction and the plan without a sign, even when the whole prompt fits

`PipelineRunHandler.cs:232-234` (architect), `282-284` (implementer), `411-413` (reviewer, tester).

These sections get the stage's *share* of the remaining budget as their own token budget. `PromptBuilder` cuts a section to that budget
before it looks at the total. The new Full sections use `Required(...)` and are never cut; these three are not. The architect's share is
15 / 80 minus 1500 output tokens, so its section budget is 1 token once about 8000 tokens remain.

Verified with throwaway tests through the real executor, builder and templates:

- **Seeded budget (50 000), plan of about 5800 characters, three design bounces, 3500 tokens per call: the run ends Succeeded.** The last
  architect had 15 000 tokens left and a complete prompt of about 2980 plus 1500 output, so everything fitted. Its plan was still cut,
  and the lost end is the `Files to change` list that `architect.v1` tells it to stay within.
- Same run at 3800 per call: architect (12 000 left) and implementer (8200 left) both get a cut plan.
- Same run at 4500 per call: the last architect (5000 left) gets an empty task, instruction and plan, and its call is still paid for.
- Budget 8000, small task: the first architect gets nothing of the three and the run ends Succeeded. Minimal at 8000 gets all of them.
- Budget 6000: planner, architect and implementer get nothing of the three and the run ends **Succeeded with a proposal**. Minimal at
  6000 gets all of them.

This contradicts C10 ("never shrink, like plan and diff"), `pipeline.md:94-95` ("never shrunk") and `running-locally.md:73` ("A budget
that is too small ends the run"). The code pattern is older than this batch and Minimal has it too (at 5000 its planner gets an empty
task), but the smaller Full shares make it reachable with the seeded budget.

Smallest fix: in Full only, build `task`, `instruction` and `plan` with `Required(...)` in the architect, implementer, reviewer and tester.
The helper's guard then shrinks the optional sections and escalates `TokenBudget` if the rest does not fit. The planner's `task` and
`instruction` need the same, in Full only. Minimal must stay as it is (F0). Add a test with a long plan and a late architect.

### R1-02 - minor - Budget share and output caps of the Full stages are not proved at handler level

`FullPipelineRunHandlerTests.cs:99`. Each of these mutations of the handler left all 2543 Domain tests green:

- the architect uses `PlannerMaxOutputTokens` (both defaults are 1500);
- the tester uses `ReviewerMaxOutputTokens` (both defaults are 1024);
- planner, implementer and reviewer of a Full run use the **Minimal** weights.

The code is right today. Scenario: a later edit makes `Agents__Pipeline__TesterMaxOutputTokens` do nothing and CI stays green.
Smallest fix: run the happy path once with five different caps, and assert `Repository.Requests` token budgets for a Full run, as the golden
test does for Minimal.

### R1-03 - minor - A Full run summary can lose its last lines

`TaskSummaryComposer.cs:126`. The body is cut at 4000 characters from the end. Full adds up to about 1300 characters (`Design`,
`Validation`, `Test loops`) before the escalation, missing-context, token, model, commit and branch lines. With every text at its limit,
about 900 characters remain for `Files`, so roughly 14 changed files with ordinary paths push the final lines out. Minimal has room for
about 2200. Scenario: a large TestLoopLimit run whose task memory does not say why it ended (the headline still names the kind).

Verified by reading and arithmetic, not by a run. `FullRunSummaryIncludesDesignNotesAndStaticValidation` only checks the length and the two
long texts. Smallest fix: in Full, write the escalation, missing-context and failure lines before `Design`, or use a lower limit for the
two new texts.

### R1-04 - note - The tester's *outcome* appears without the static hint

`web/src/lib/activity.ts:249` gives "completed the tester stage (passed)"; `web/src/lib/api/pipeline.ts:136` gives "passed · Test 1/3". The
collapsed stage row says "Tester · passed". None claims that a test ran and F7 fixes the labels, so this is not a defect. A reader who
never opens the stage or the proposal gets no hint. Optional: "completed the tester stage (static validation passed)".

### R1-05 - note - A design bounce after a tester bounce drops the tester's report

By C4, in `Tester bounce -> Implementer -> Reviewer bounce (design) -> Architect` the architect gets only the reviewer's text. The next
implementer and reviewer do not get the tester's report either. If the reviewer does not repeat the problem, only the next tester can
find it again, at the price of another loop. The code does what C4 says; the random runs confirm it. No change asked.

### R1-06 - note - Two paths have no committed test

No committed handler or resume test has a design bounce **after** a tester bounce (`LoopScript` has the opposite order), and none reaches
`StageLimit` through the handler (only the domain test does). My random runs covered both and found no defect. Adding one such script to
the resume theory would keep that.

## What was checked

**(a)** Temporary worktree at `c7a7948` with only the five golden files and `MinimalPromptGoldenTests.cs`: 1 passed. Here the full Domain
suite passes (2543), including it. Goldens and test are unchanged since `66b2e21`; `planner.v1`, `implementer.v2` and `reviewer.v1` have no
diff; `PipelineRunHandlerTests` was not edited and passes. Read against the base: weights, defaults, resume rules, feedback, file reads,
proposal, run summary and activity data are the same for Minimal. The API adds null `architect` and `tester` members and an empty
`designNotes`. Old and new `describePipelineStages` compared over 349 056 generated Minimal, null and missing-profile runs: 0 differences.

**(b)** Throwaway test, fixed seed: random walks of the sequence with all finding combinations. An oracle written apart from
`PipelineProgress` checked the design, diff and feedback sections of every prompt, then each run was resumed at every cut point. User
messages, stages, ending, patch and test summary matched. Endings: 110 Succeeded, 28 ReviewLoopLimit, 7 TestLoopLimit, 5 StageLimit.
Repository order is by `At` in every query that loads stages. A retry is a new run: new counters, configured profile, no old stages; the old
tester text reaches it only through task memory, after the static line. Cancellation between stages: existing test and code read.

**(c)** Followed `TestSummary` and the tester outcome through the proposal, API, UI, run summary, memory provider, timeline, logs and docs. The
API stage detail has the raw text by contract (C8) and its schema description says that no test was executed.

**(d)** `PromptBuilder` escapes `&`, `<` and `>` in every untrusted section, and all sections of the handler are untrusted. The committed
injection tests use a closing `</section>` tag in design notes and test summary and check later prompts. Web: no HTML or Markdown
rendering of the new texts. Model text goes to the log only through `Detail`; run reasons are fixed texts.

**(e)** Read: the helper maps invalid output, timeout, provider and budget errors the same way for every stage. Run: a 60 kB file with a budget
of 12 000 ends `Escalated TokenBudget` at the architect, before the call.

**(f)** `git diff c7a7948 -- src/TaskPilot.Infrastructure.Impl/Persistence db/init` is empty. The migration only drops and adds
`CK_ActivityEntries_Type` (0..22). `Unassigned` comes only from `TaskUnassigned`, which `ClearAssignee` raises; the missing-context path
reassigns instead, and both `ChoreographyTests` and `api-done-sync-unassign.spec.ts:217` assert that there is no entry.

**(g)** Six mutations: the one of C10 and the one of the static line were caught; the three of R1-02 were not; the last ("exactly one" to "at least
one" implementer) is equivalent, because two implementers never run without a review between them. CI steps read: same images, same
rate limits, both specs opted in. No package or project file changed.

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet test` Domain.Tests | 2543 passed |
| `dotnet test` Api.Tests | 934 passed, 32 skipped (opt-in) |
| `node --test` of both stub test files | 55 passed |
| `tsc --noEmit`, `npm run lint` | exit 0 each |
| `logic.spec.ts` with a config without the global setup | 154 passed |

## Not checked

- The compose stack, the E2E specs, the CI workflow and the screenshots: read or listed only, not run or opened.
- Real models, the 32 opt-in tests, `dotnet format`, `npm run build`, the OpenAPI lint and a fresh bundle.
- Provider errors and timeouts inside the architect and tester calls: read, not run.
- How PostgreSQL reacts to a NUL character in design notes or a test summary (the plan has the same exposure today).
- The migration on an existing volume.

All throwaway tests, the temporary worktree and `web/node_modules` were removed.

# Cycle 2

Reviewed: `git diff acb3eb7..HEAD -- src docs/adr docs/architecture` after merging `feat/full-pipeline` (e7b6823). New findings:
**0 blocker, 0 major, 0 minor, 0 notes**. R1-01, R1-02, R1-03 and R1-06 are fixed; R1-04 and R1-05 were accepted by the lead.

| Point | Verdict |
|---|---|
| 1. R1-01 | Fixed |
| 2. Minimal unchanged | Pass |
| 3. R1-02, R1-03, R1-06 | Fixed |
| 4. Random resume check | Pass |
| 5. Anything the fixes broke | Nothing found |

**1. R1-01.** Same scenarios through the real executor, builder and templates. In every prompt sent, task, instruction, plan, design and
implementer notes were compared with their complete text.

| Scenario | Result | Required sections cut |
|---|---|---|
| 50 000, three design bounces, 3500 per call | Succeeded, 14 stages | none |
| 50 000, 3800 per call | Escalated TokenBudget after 13 stages, no proposal | none |
| 50 000, 4500 per call | Escalated TokenBudget after 11 stages, no proposal | none |
| 8000, short task | Succeeded, 5 stages | none |
| 6000, short task | Succeeded, 5 stages | none |
| 5000 and 4000, short task (extra) | Escalated TokenBudget after 2 stages, no proposal | none |

8000 and 6000 succeed because the complete prompts of that small task fit; the defect was the cut, not the ending.

**2. Minimal.** One throwaway test ran on `c7a7948` and here: 492 Minimal runs (budgets 4000 to 60 000, three input sizes, 0, 1, 3 and 4
bounces) and 12 run summaries, one of them cut at 4000 characters. Prompts, output caps, timeouts, provider budgets, endings, proposals and
summaries gave byte-identical output. 80 of the runs end `TokenBudget`, so the range includes budgets where sections are cut. Goldens
pass and were not edited.

**3. Tests.** The three mutations of R1-02 each fail `FullStagesUseTheirOwnOutputCapsAndBudgetShares`. Two more: cutting the plan again in Full
fails `FullLateArchitectStillReceivesTheWholeTaskInstructionAndPlan`; never cutting in Minimal fails `MinimalSectionBudgetsAreUnchanged`.
R1-03: the ending and the run facts now come before the long texts, and `FullRunSummaryKeepsTheReasonWithManyFiles` checks it with 30 long
paths and a body cut at 4000. R1-06: the resume theory has the design bounce after a tester bounce, and
`FullStageCapEscalatesStageLimitThroughTheHandler` reaches `StageLimit` through the handler.

**4. Resume.** Rewritten with long random texts, and a second pass with random budgets from 4000 to 60 000. Every run was resumed at every cut
point before its last stage; prompts, stages, ending and proposal matched the uninterrupted run, and no required section was cut.

| Pass | Runs | Resumes | Endings |
|---|---|---|---|
| Large budget | 150 | 1470 | 116 Succeeded, 23 ReviewLoopLimit, 7 TestLoopLimit, 4 StageLimit |
| Random small budgets | 150 | 884 | 50 Succeeded, 95 TokenBudget, 4 ReviewLoopLimit, 1 TestLoopLimit |

**5. Regressions.** Read the whole diff. A required section that does not fit now ends the run before the call, as ADR 0163 and `pipeline.md`
say. The headline is still the first line of the summary, which the memory provider needs. The static line still stands before the
tester's text. The documents match the code.

`dotnet test` of Domain.Tests, Release: 2560 passed, 0 failed. As the brief asks, nothing else was run: no Api tests, web checks, E2E or
compose. The throwaway tests and the temporary worktree were removed.
