# Full agent pipeline (9b): contract

Section 2 of Pablo's prompt, verbatim, then the lead's amendments C1-C14. Where they differ, the amendment wins.

## 2. Fixed decisions (contract for all workstreams; do not revisit)

F0  Minimal does not change.
    - Pablo is evaluating the Minimal profile while this batch runs, so its behaviour must stay
      comparable: for a Minimal run the rendered prompts (system and user messages), the template
      ids (`planner.v1`, `implementer.v2`, `reviewer.v1`), the output token limits, the budget
      weights, the stage order and the proposal text are byte-identical before and after.
    - Prove it: BEFORE any production change, WS0 commits golden files of the complete rendered
      Minimal prompts (planner, implementer, implementer after a bounce, reviewer) and a test
      `MinimalPromptsAreUnchanged` that compares them. It passes on the base code and at the end.
    - Do not edit an existing template file. A stage that needs other text in Full gets a new
      version file, chosen by profile.
    - Default stays `Minimal` in code, compose and .env.example. Full is chosen with
      `Agents__Pipeline__Profile=Full` on Api and Worker. No per-run or per-project choice in this
      batch (DECISION: configuration is enough to evaluate both; a selector needs a column).
    - A run keeps the profile it was queued with (`RunLimits.Profile`). Runs queued as Minimal
      still finish as Minimal after the configuration changes to Full, and the other way round: the
      handler reads the run's profile, never the option.

F1  Sequence (domain rules already exist; keep them, add tests only where a path is untested).
    Planner -> Architect -> Implementer -> Reviewer -> Tester -> proposal.
    - Reviewer Pass -> Tester. Reviewer Bounce with Design or Pattern -> Architect, then again
      Implementer and Reviewer. Reviewer Bounce with only Other, or with no finding -> Implementer.
    - Tester Bounce -> Implementer (its own counter, `MaxTestCycles` 3), then Reviewer and Tester
      again. Tester Blocked -> Escalated Blocked.
    - `ReviewCycles` counts the whole run and is not reset by a tester bounce. `MaxStageExecutions`
      stays 20 and may end a run before both loops are used up (DECISION: the global cap is there
      for exactly that; raising it was rejected because it raises the worst-case cost).
    - TestLoopLimit follows the same task choreography as ReviewLoopLimit (task flagged blocked by
      the agent, retry allowed). Verify it; add the missing mapping and test if it is not covered.
      Add the fixed text to the handler's `EscalationReason`, equal to the domain's.

F2  Architect stage.
    - Input sections, all untrusted: task, instruction, plan, files (current content of
      FilesToChange at the base commit, same rendering as the implementer), repository-context with
      the same path hints, memory. After a Design/Pattern bounce also: `previous-design` (its last
      notes), `diff` (the rejected change) and `review-feedback`.
    - Output `ArchitectOutput(DesignNotes)`, 1-6000 characters after trimming. The record and its
      golden schema do not change. No outcome field: a valid answer is Pass. The architect cannot
      bounce, block or ask for context.
    - Template `architect.v1`: decide how to implement the plan inside this code base: where each
      piece goes, which existing patterns and names to follow, interfaces or signatures, edge
      cases, what NOT to touch. No code listings longer than a few lines. It works within the
      plan's files to change: it cannot add files to the list (DECISION: the edit rules validate
      against the planner's list; letting the architect extend it changes the planner contract).
      When the plan needs a file that is not listed, it says so in the notes.
    - Same rules as the other templates: data-only sentence about section content, untrusted
      section names listed, one JSON object, one invented example.

F3  Implementer and reviewer in Full.
    - Implementer template `implementer.v3` = v2 plus: follow the design notes; when the design
      notes and the plan differ, the plan wins on WHAT and the notes on HOW; use the previous diff
      and the feedback after a bounce. New sections in Full: `design`; after any bounce
      `previous-diff` (its last rejected diff; edits are still written against the base commit, not
      on top of that diff: say it explicitly) and `review-feedback` or `test-feedback`.
    - Reviewer template `reviewer.v2` = v1 plus: judge the diff against the design notes; classify
      precisely, because the finding kind decides who works next (design -> the approach or the
      notes are wrong; pattern -> it breaks a convention of the code base; other -> a local
      mistake the implementer can fix). New section `design`; after a tester bounce also
      `test-feedback`, so that it checks that the reported problem is fixed.
    - The planner is the same in both profiles (`planner.v1`).

F4  Tester stage: static validation only.
    - Input: task, instruction, plan, design, diff, changed-files (new content around the edits),
      implementer-notes, repository-context, memory.
    - Output `TesterOutput(Outcome, TestSummary)`, record and golden schema unchanged. Bounds:
      TestSummary 1-3000 after trimming. Outcome pass, bounce or blocked.
    - Template `tester.v1`: derive from the task the behaviours that must hold; trace each one
      through the changed code; look for unhandled inputs, broken callers, missing or wrong tests
      in the diff; `bounce` only for a concrete defect, naming the file, the input and the wrong
      result; `pass` lists what was checked and what could not be checked without running. It must
      NEVER say or suggest that tests, a build or any command were run.
    - Not a second code review: style, naming and architecture belong to the reviewer.
    - Honesty is enforced in code, not only in the prompt. `ChangeProposal.TestSummary` in Full =
      a fixed first line `Static validation by the tester agent. No test was executed.` + blank
      line + the tester's summary. The UI shows that fixed line as it is. In Minimal the text stays
      `TestsNotExecuted`.
    - On a bounce the summary is the implementer's `test-feedback` section.

F5  Handler, resume, budgets.
    - `PipelineRunHandler` stays one handler with the profile as data; split the stages into
      collaborators only if it keeps the file readable (architect's call, DECISION).
    - Feedback state: which stage bounced last and its output. It reaches the Architect
      (Design/Pattern) AND the Implementer that follows it. It is cleared when the implementer's
      new edits are recorded, except the tester feedback the next reviewer needs (F3).
    - Resume (`LoadRecorded`): rebuild the plan, last design notes, last edits, pending feedback
      and next stage for every point of the Full sequence, from the recorded stages only. A stage
      already recorded never runs again. A Full run whose stages cannot be read ends as today
      (Failed, generic reason).
    - Proposal: `DesignNotes` = the last architect output in Full, empty in Minimal.
    - Budget weights by profile. Minimal 30/50/20 unchanged. Full: planner 20, architect 15,
      implementer 40, reviewer 15, tester 10; the divisor is the sum of the stages still expected
      from the current one (after an architect bounce: 80; after a tester bounce: 65).
    - Options (Api and Worker, compose, .env.example): `Agents__Pipeline__ArchitectMaxOutputTokens`
      1500 and `Agents__Pipeline__TesterMaxOutputTokens` 1024, validated like the others. The
      implementer timeout is unchanged; the new stages use the provider's request timeout.
    - Remove the Full refusal: `Validate()` accepts it, `FullProfileNotAvailable` is deleted, and
      the tests that asserted the refusal now assert the acceptance (list them in the report).
    - Run timeout: `Agents__RunTimeoutSeconds` stays 900 by default. Document that Full on a
      CPU-only Ollama needs more (recommend 1500; never above 1700, because the broker closes an
      unacknowledged message at 30 minutes) and more tokens per run. Do not change defaults by
      profile (DECISION).
    - Logs, prompts and outputs: same rules as today (Information without content; content only
      through `IAgentRunLog.Detail`).

F6  Contract, activity, memory.
    - agents.yaml: `ChangeProposal` gains `designNotes` (string, empty in Minimal); the run's stage
      detail gains `architect` (`designNotes`) and `tester` (`outcome`, `testSummary`) next to the
      existing planner / implementer / reviewer details; descriptions and one Full example. No new
      operation: still 69. Re-bundle, lint 0/0, regenerate the Api.Tests fixture, parity green.
    - `AgentStageCompleted` already covers the new stages; check its data shape and the timeline
      text for Architect and Tester, and for a run finished with test loops.
    - The end-of-run summary (deterministic, no model call) includes the design notes and the
      tester's summary, shortened by its existing limits, in Full only.
    - Update pipeline.md (sequence, inputs per stage, outputs, budgets, failure table, one prompt
      example per new stage generated from the real builder), agent-run.md, ai-layer.md if it lists
      templates, rule-coverage.md, running-locally.md (how to enable Full, cost and time notes),
      .env.example and coverage.md (9b implemented).

F7  Web.
    - Stage chips come from the run's `profile`: five stages for Full, three for Minimal or an
      unknown/null profile. A Full run at 1280 px shows five chips without horizontal page scroll
      (wrap or shrink with tokens only).
    - Labels: board chip "Designing" (Architect) and "Testing" (Tester); panel "Test n/3" from
      `testCycles` and `limits.maxTestCycles`, beside the existing "Review n/3". A stage sent back
      by a later one reads "bounced", as today; the reviewer chip after a tester bounce is pending,
      not done.
    - Stage details: design notes and tester summary as plain text (never rendered as HTML or
      Markdown), same expandable pattern as the others.
    - Proposal view: a "Design notes" block when not empty, and "Validation" with the fixed
      static-validation line clearly visible.
    - Escalation text for TestLoopLimit; the retry button works as for ReviewLoopLimit.
    - Code-only (ADR 0078), tokens only, no arbitrary values, keyboard and aria as the existing
      panel. components.md updated.

A1  The two activity types left BLOCKED by done-sync (Pablo's go-ahead, 27/12/2026).
    - `ActivityType.Unassigned = 21` and `RepositorySyncRequested = 22`, appended.
    - ONE migration, `ActivityTypesUnassignedAndSync`, that only replaces `CK_ActivityEntries_Type`
      to allow 0..22; snapshot and db/init/010-schema.sql regenerated with the documented command,
      never by hand. Check both paths: an empty volume, and an EXISTING volume created before this
      branch (data kept, constraint replaced, second start a no-op).
    - `Unassigned`: written by an in-process handler of the existing `TaskUnassigned` event, with
      who was unassigned and the reason. Text: "Unassigned Ada (moved to ToDo)". Not written on the
      missing-context escalation, which keeps the hand-back.
    - `RepositorySyncRequested`: written on the task whose move to Done triggered the sync, with
      `coalesced: true|false`, as S1 of the done-sync prompt says; nothing without a repository
      link or with an archived project.
    - activity.md, the API enum, web/src/lib/activity.ts, tests, and the timeline screenshot. Mark
      the BLOCKED entry of docs/orchestration/done-sync-unassign/status.md as resolved by this
      batch, with the ADR number.

F8  Tests (no new packages).
    - Domain.Tests: every transition of the Full sequence, including Design+Other together,
      a bounce with no finding, a tester bounce after a reviewer bounce, both loop limits, and the
      stage cap reached with loops left.
    - Handler tests with the existing harness: happy path; design bounce (the architect receives
      the feedback, the previous notes and the diff; the implementer receives the new notes);
      other bounce skips the architect; tester bounce -> implementer with test-feedback -> reviewer
      -> tester; tester blocked; TestLoopLimit; invalid architect and tester outputs retried and
      then escalated; token budget exhausted at the tester; cancellation between stages; resume
      after EACH recorded stage and in the middle of each loop; a Minimal run finishing under a
      Full configuration and the reverse; the proposal carries the design notes and the fixed
      static line even when the model claims that it ran the tests.
    - Budget tests per profile and stage; options tests; validator tests; prompt tests: no
      untrusted text outside a delimited section, an injection attempt in the design notes or the
      tester summary stays data in the next prompt, `MinimalPromptsAreUnchanged` (F0).
    - Stubs: the llm-stub and the fake Claude CLI detect the new stages by schema property
      (`designNotes` = architect; `testSummary` = tester; check it before the reviewer rule) and
      get the scenarios `[stub:pipeline-full-pass]`, `[stub:pipeline-full-design]` (one Design
      bounce), `[stub:pipeline-full-test-bounce]` (one tester bounce) and
      `[stub:pipeline-full-test-loop]` (ends TestLoopLimit). Existing scenarios behave the same.
      Node tests updated.
    - E2E: a compose override `docker-compose.e2e-full.yml` that only sets the profile to Full on
      api and worker, and `web/e2e/api-pipeline-full.spec.ts` + `pipeline-full-ui.spec.ts`, skipped
      unless `E2E_PIPELINE_FULL=1`: the four scenarios, a Worker restart in the middle of a Full
      run, the five chips, the design notes and the static line in the proposal, `git apply --check`
      of the downloaded patch as the Minimal spec does it. API E2E for A1 (both entries, coalesced,
      none on the escalation).
    - CI: a step in the existing e2e job that restarts api and worker with the override and runs
      the two Full specs, if it adds less than about 5 minutes; otherwise document the command and
      record the reason.
    - `pipeline-live.spec.ts` takes the profile from the run it observes and writes it, with the
      five stages, in its JSON, so that Minimal and Full results can be compared.
    - Screenshots 1440x900 in docs/orchestration/full-pipeline/screens/: a Full run in progress, a
      tester bounce, the proposal with design notes and static line, the timeline with both A1
      lines, and the panel at 1280 wide.

## Lead amendments (from the real repository state)

- **C1 (A1 is done).** Pablo asked for the timeline entries separately, and PR #21 built A1 before this batch: `Unassigned = 21`,
  `RepositorySyncRequested = 22`, migration `20261227160048_ActivityTypeUnassignedAndSyncRequested`, ADR 0161, web texts, tests and
  screenshot. Its names and texts stay ("unassigned Ada (moved to ToDo)": the timeline puts the actor before it). So this batch makes
  **NO migration at all** and nobody touches `ActivityType`, migrations, the snapshot or `db/init/*`. The lead verifies A1 in phases 6
  and 7 (F8 lists its checks).
- **C2 (ADR numbers).** 0161 is taken. WS0 writes 0162 (Full enabled), WS1 writes 0163 (architect, tester, routing, static line).
- **C3 (section names).** Fixed for prompts, stubs and tests: `design`, `previous-design`, `previous-diff`, `test-feedback`, next to the
  existing `task`, `instruction`, `plan`, `files`, `diff`, `changed-files`, `implementer-notes`, `review-feedback`,
  `repository-context`, `memory`. The architect after a bounce gets the rejected change as `diff` (F2), the implementer as
  `previous-diff` (F3).
- **C4 (pending feedback, exact rule).** Work on the recorded stages only, so that a fresh and a resumed run agree:
  * implementer / architect feedback = the last Reviewer or Tester stage, when it is a Bounce and no Implementer stage is recorded after
    it. An Architect stage recorded after it does not clear it.
  * reviewer `test-feedback` = the last Tester stage, when it is a Bounce and exactly one Implementer stage and no Reviewer stage is
    recorded after it. After that review it is gone: the next tester judges the whole change again.
  * `previous-diff` / `diff` for a feedback stage = the last recorded edits rendered again against the base commit. A resumed run
    must render it too; it is not in memory then.
- **C5 (Full resume checks).** In Full the implementer, reviewer, tester and the proposal need readable design notes; the tester and the
  proposal need readable edits. Anything missing ends as Failed with the generic reason (F5).
- **C6 (static line).** `ChangeProposal.StaticValidationOnly` in Domain.Contracts holds the fixed line of F4. The same line stands before the
  tester's text wherever the product shows or stores it for people: the proposal, the run summary in task memory, and the stage
  detail in the UI (as a fixed label of the UI there). No word filter on model text: it would be guesswork.
- **C7 (budget API).** `PipelineStageBudget.Weight/RemainingWeight/CallBudget` take the run's `PipelineProfile`. Full suffix sums: 100, 80,
  65, 25, 10. A stage the profile does not have throws, as today.
- **C8 (contract and DTOs).** WS0 owns the OpenAPI change, the DTOs and `AgentMappings` for `designNotes`, `architect` and `tester`, so the
  parity tests stay green in one step. `BoardActiveRun` does not change: the board chip needs only `nextStage`.
- **C9 (goldens).** The golden files hold, for each Minimal call: template id, max output tokens, timeout, temperature, system message and
  user message. Fixed task, clock and repository text. LF line ends whatever the checkout does.
- **C10 (what a prompt must not cost).** New required sections in Full (`design`, `previous-design`, `previous-diff`, feedback) never shrink,
  like plan and diff. Optional ones keep today's shrink order.
- **C11 (untrusted output).** Design notes and tester summaries are model output: untrusted sections in every prompt, plain text in the UI,
  never in a log except through `IAgentRunLog.Detail`, never in a run reason.
- **C12 (stubs).** Stage detection by schema property: `designNotes` -> architect; `testSummary` -> tester, tested before the reviewer rule. The
  marker is read from the task and instruction as today. `[stub:pipeline-full-design]`: first review bounces with `design`, the next
  passes. `[stub:pipeline-full-test-bounce]`: first test bounces, the next passes. A bounce count comes from the prompt's own sections
  (feedback present or not) or from the mechanism the stub already uses, never from hidden state that a Worker restart loses.
- **C13 (one stack).** One compose stack, `taskpilot`, from the lead's checkout. Only WS5 uses it, as its brief says.
- **C14 (public repository).** The repository is public: no secret, no e-mail address, no personal path in any committed file.
