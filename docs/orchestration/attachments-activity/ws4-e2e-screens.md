# WS4 - E2E and screenshots (agent: Claude Code)

Task 3.4 of TaskPilot. WS0-WS3 are integrated on `feat/attachments-activity` and the lead has started the compose stack from a
clean state (`docker compose down -v`, `docker compose up --build -d`, all services healthy; web on http://localhost:3000, Api on
http://localhost:8080; e2e login limit and refresh limit raised as in 3.3). You write the E2E coverage of A10 and the screenshots,
and you report product bugs instead of hiding them. Work in the worktree Orca gave you.

First read `docs/orchestration/attachments-activity/ws0-report.md` .. `ws3-report.md` (WS3's "UI for WS4" section gives the
selectors; WS3's activity sentence table and WS2's runtime status codes are binding), `docs/domain/activity.md`, ADRs 0079, 0085,
`web/playwright.config.ts`, `web/e2e/support.ts`, `global-setup.ts` and the existing specs (style, helpers, login fixture).

## You OWN (exclusive)

- `web/e2e/api-attachments-links.spec.ts`, `web/e2e/task-attachments-links.spec.ts` (new), `web/e2e/logic.spec.ts` (additions),
  `web/e2e/support.ts` (helpers: multipart upload, link, activity fetch, ETag read; additive), `web/e2e/screens.spec.ts` (only where
  the task detail / board legitimately changed, plus the new shots), `docs/orchestration/attachments-activity/screens/**`,
  ADR 0093, `docs/orchestration/attachments-activity/ws4-report.md`.

NOT yours: product code (`web/src/**`, `src/**`): bugs go in the report as findings with a failing test marked `test.fixme` and the
reason, never a product fix. `playwright.config.ts`, `next.config.ts`, compose, CI (requests).

## Running

You may run Playwright against the running stack (`npx playwright test` from `web/`, the project's config). Do NOT start, stop,
rebuild or `down` the compose stack (the lead owns it); if it is unhealthy, report NOT RUN. Screenshots of earlier tasks rewritten
by a full run are restored with `git restore` before you commit (as 3.2/3.3 did); only the 3.4 shots and legitimately changed ones
are committed.

## Work (A10)

1. **logic.spec.ts:** every activity sentence for the 15 types + unknown type + bad `data` (WS3's table), `formatBytes` edges.
2. **api-attachments-links.spec.ts:** upload -> list -> download bytes equal and headers right (Content-Disposition with
   `filename*=UTF-8''` for a non-ASCII name, nosniff, Content-Length, stored content type); 10 MiB + 1 byte -> 413
   `Tasks.AttachmentTooLarge`; exactly 10 MiB -> 201; empty file -> 400; missing part -> 400; a member without access -> 404 on all
   five operations; archived project -> 409 on upload and on link (archive and unarchive through the admin API, restore state);
   link same project ok (201 body with target key), other project 400 `Tasks.LinkTargetInvalid`, non-existent target the same 400
   body, self 400, duplicate 409, remove 204 then 404 `Tasks.LinkNotFound`; stale If-Match on RemoveLink -> 412, missing -> 428;
   GetTask shows `linkedFrom` on the target and the board card `linkCount`/`blockedByOpen` on both; every write of 3.1/3.4 produces
   the expected activity entry, newest first, in order: create, edit (title), move, promote with score (Backlog -> ToDo via MoveTask
   with score), assign, reassign, block, unblock, comment, edit comment, upload, link, unlink; activity `data` never contains the
   comment body, the description text or the block reason (use distinctive strings). The 413 through the Next proxy: if it does not
   arrive as 413 (C16), call the Api directly for that case and report it as a finding for the lead.
3. **task-attachments-links.spec.ts:** upload through the file input (progress or final row visible), the download starts with the
   right file name (`page.waitForEvent("download")`, `suggestedFilename()`), the client-side 10 MiB refusal message, link two tasks
   (Blocks) through the dialog with the keyboard only (open, type, arrows, Enter, select type, Add) and see both directions (source
   "Blocks TP-x", target "Blocked by TP-y"), the board shows the link indicator on both cards and "Blocked by 1" on the target,
   remove the link with the confirmation, the indicator and the tag disappear, the timeline shows the new lines in order.
4. **Screenshots 1440x900** to `docs/orchestration/attachments-activity/screens/`: `task-detail-links-attachments.png` (links in
   several groups, two attachments, a rich timeline), `link-dialog.png`, `board-link-indicators.png`, plus `upload-progress.png` or
   `attachments-drop.png` if cheap. Deterministic data (create it in the test), stable waits, no sleeps.
5. **Stability:** the whole suite (existing 99 + yours) green twice in a row; any flake fixed in the test, or reported.
6. **ADR 0093** (Accepted) or "0093 unused": E2E strategy for files (generated buffers, size edges, download assertions) and
   activity-order assertions. Do not edit `docs/adr/README.md`.

## Acceptance

Both full runs pass (counts and durations in the report), every product bug is a `test.fixme` with a finding in the report, the
screenshots are committed, earlier screenshots restored.

## Autonomy (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the user) is NOT available. Never ask him anything, never wait for a confirmation, never end with a question. Run your
  workstream to the end in one go. Do not use Orca `ask`: the lead will not answer design questions; decide. Never prompt for
  permission.
- Wherever a protocol says "stop and ask": decide, write `// DECISION:` in code and a DECISION line in your report (what, why,
  alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits, respected without asking: never push, never add remotes, never force anything, never rewrite history, never
  delete branches you did not create, never run `git clean`/`rm -rf` outside your own worktree, never touch Docker resources other
  than `docker compose config` (WS4 alone may run the compose stack as its brief says), never commit secrets, never add a NuGet or
  npm package (none is needed).
- If something cannot be done after reasonable effort, mark it NOT RUN / FAILED with the reason in your report and finish everything
  else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = `docs/orchestration/attachments-activity/contract.md` (A1-A11 verbatim + lead amendments C1-C16; the amendments win).
  Read it fully first. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never ask.
- Read before writing: `AGENTS.md`; `docs/architecture/README.md` and what your scope touches of what it indexes (especially
  `messaging.md`, `state-machines/task-status.md` "Cross-aggregate choreography" and gaps G1-G7); ADRs 0018, 0028, 0031, 0033, 0039,
  0052, 0067, 0070, 0072-0074, 0080-0085 (`docs/adr/`); `docs/domain/domain-model.md`, `rule-coverage.md`; `docs/db/schema.md`
  (ActivityEntries, Attachments, TaskLinks); `docs/api/conventions.md`, `docs/api/modules/tasks.yaml` (AddLink, RemoveLink,
  ListAttachments, UploadAttachment, DownloadAttachment, ListTaskActivity, TaskCard, ActivityEntry), `docs/api/coverage.md`; the
  DECISION lines of `docs/orchestration/kanban-backend/status.md`, `users-rbac/status.md`, `kanban-frontend/status.md`; the code
  your scope touches and the code it consumes.
- Smallest change; existing tests stay green (unit + the whole Playwright suite); read endpoints keep their output for unchanged data
  except the additive fields of A6/C9.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only (unless your
  brief grants an exception): `EfUnitOfWork.cs`, `TaskPilotDbContext.cs`, `Persistence/Conventions/*`, `*.csproj`,
  `Directory.*.props`, `packages.lock.json`, migrations, `db/init/*`, `Program.cs` and DI files, `docs/adr/README.md`,
  `docs/architecture/README.md`, `docs/api/**` after WS0 (later contract changes are requested; the lead edits, re-bundles and
  regenerates the fixture), `DemoDataSeeder.cs`, `web/package.json` + lockfile, `web/next.config.ts`, `web/playwright.config.ts`,
  `web/src/app/globals.css` `@theme` (token additions are requested with value and reason), `.github/workflows/ci.yml`.
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release`; from `web/` (run `npm ci` first if
  `node_modules` is missing) `npm run lint`, `npm run typecheck`, `npm run build`, plus a grep of the web files you touched for raw
  colours (`#[0-9a-fA-F]{3,8}`, `rgb(`, `hsl(`) and arbitrary Tailwind values (`-\[`) with zero hits.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill; no agent attribution, no
  `Co-Authored-By` trailer; use the configured git identity. Commit on your worktree's branch only, never push. Small, logical
  commits.
- Report: your final message AND `docs/orchestration/attachments-activity/ws<N>-report.md` (committed) with the sections Summary -
  Files - Decisions implemented (A-ids / C-ids) - Tests added - Verification (each command, result) - DECISION items - Requests for
  changes outside owned files. Name your branch and last commit in it. Then report completion to Orca (`worker_done`) as your
  dispatch preamble describes.
