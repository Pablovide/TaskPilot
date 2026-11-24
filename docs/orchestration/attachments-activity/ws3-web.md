# WS3 - Web: links, attachments, activity timeline, card indicators (agent: Claude Code, Figma MCP if callable)

Task 3.4 of TaskPilot. WS0 is merged into `feat/attachments-activity`: the contract (`docs/api/modules/tasks.yaml`, bundled in
`docs/api/dist/`) declares every new field (TaskLink `targetKey/targetTitle/targetStatus`, `Task.linkedFrom`, TaskCard
`linkCount/blockedByOpen`, ActivityType 10-14) and `docs/domain/activity.md` fixes the activity `data` JSON per type. The backend
operations are implemented in parallel by WS2 (not in your tree yet): you build against the contract, you cannot run the API.
WS1 writes the activity handlers in parallel. The lead rebases you on WS1 + WS2 before integrating. Work in the worktree Orca gave you.

First read `docs/orchestration/attachments-activity/ws0-report.md` ("API for WS1/WS2/WS3"), `docs/domain/activity.md`, ADRs
0080, 0082, 0084, `docs/ui-design-system.md`, `docs/design/components.md`, and the existing task detail page and components.

## You OWN (exclusive)

- `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx` (the MetaPanel links/attachments blocks and the Activity
  section move into components), `web/src/components/task/**` (new: `LinksSection`, `LinkTaskDialog`, `AttachmentsSection`,
  `ActivityTimeline`, ...), `web/src/lib/activity.ts` (new, pure), `web/src/lib/api/**` (types for the new fields, `addLink`,
  `removeLink` (If-Match from the task ETag), `listAttachments`, `uploadAttachment` with progress via XHR (bearer token + the 401
  refresh behaviour of `client.ts`, decide how), `downloadAttachment` as a blob through the shared request wrapper, hooks, query
  keys, invalidation), `web/src/components/ui/TaskCard.tsx` and `web/src/components/board/BoardCard.tsx` (footer indicator only),
  `web/src/components/ui/icons.tsx` (a link / paperclip / upload icon if missing), `web/src/components/common/**` additions only if
  a primitive is missing, `web/src/app/dev/components/page.tsx` (showcase additions, optional), `docs/design/components.md` rows,
  ADR 0092, `docs/orchestration/attachments-activity/ws3-report.md`.

NOT yours: `web/e2e/**` (WS4), `src/**`, `docs/api/**`, `web/package.json`, `next.config.ts`, `globals.css @theme` (request tokens).

## Work

1. **Types and API (C9, C15).** Add the contract fields to `types.ts` with schema names; `ActivityType` union gains the 5 values but
   parsing must tolerate unknown strings. Request functions with the operationId in a trailing comment, contract paths and bodies
   exactly. Query keys from the existing factory (`taskKeys` etc.): attachments list, activity. Hooks: `useAddLink`, `useRemoveLink`,
   `useAttachments`, `useUploadAttachment` (progress state), `useDownloadAttachment` (or a plain async function). Every link/upload
   mutation invalidates task detail, board and activity; check EVERY existing 3.3 write hook in `taskMutations.ts` and make sure it
   invalidates the task's activity query (A7 last bullet), list which ones you changed.
2. **lib/activity.ts (A7).** One pure module: `describeActivity(entry) -> { sentence, commentId?, ... }` building the A7 sentences
   from `data` for all 15 types ("created TP-12", "moved from ToDo to Doing" (+ "set score 5 and moved to ToDo" when `score`),
   "assigned this to Ada", "reassigned from X to Y", "flagged this as blocked", "cleared the block", "commented" (+ scroll target),
   "edited a comment", "edited the title" / "the description" / "the title and the description", "uploaded design.pdf (240 KB)",
   "linked TP-3 (blocks)", "removed the link to TP-3 (blocks)", agent types generic for now), a generic line for unknown types and
   for unparsable or wrong-version `data` (never throws), `formatBytes` (B, KB, MB with one decimal rule: decide and document),
   relative time helper if none exists. Paste the cases you self-checked (scratch Node/tsx script outside the repo) in the report so
   WS4 turns them into `e2e/logic.spec.ts` tests.
3. **Links section (A7).** In the meta panel: groups "Blocks", "Depends on", "Relates to" (outgoing, `links`) and "Blocked by",
   "Depended on by", "Related from"? (incoming, `linkedFrom`; decide the incoming RelatesTo label and record it), each entry key +
   title + status Badge linking to the task page, a remove button per outgoing link with a small ConfirmDialog. "+ Link task"
   enabled: dialog with a search over the same project's board data (key or title, the current task and already-linked same-type
   targets excluded, keyboard operable listbox per WAI-ARIA: arrows, Enter, Escape), link-type Select (Relates to default), Add;
   server errors via `toProblemView` / `describeWriteError` inside the dialog. Incoming links cannot be removed from the target page
   (removal is on the source: state it in the UI copy or hide the button; record the DECISION).
4. **Attachments section (A7).** List oldest first: file name, `formatBytes`, uploader, date; download button per file (blob ->
   object URL -> temporary `<a download>` click -> revoke; the file name from Content-Disposition or the list); "+ Upload": hidden
   file input behind a button, plus drag-a-file-onto-the-section with plain HTML drag events (visible drop state, tokens only);
   client check `size > 10485760` -> the same message as the server's `Tasks.AttachmentTooLarge` title/detail (read it from
   conventions.md / tasks.yaml), empty file refused client-side too; progress bar (role="progressbar", aria-valuenow) during
   upload; success and failure announced through the StatusMessage live region.
5. **Activity timeline (A7).** Replace the current Activity list: Avatar per actor (agent violet as always), sentence from
   `lib/activity.ts`, relative time with the absolute time in `title` (and a `<time dateTime>`), newest first, token-usage chip when
   `tokenUsage` is present; a comment entry links to `#comment-<id>` if the comments section exposes such ids (add the id there if
   it is yours, otherwise just the text). Keep the existing loading / error / empty states and the section heading the E2E suite
   uses (C13 of 3.3: do not rename texts/roles the existing specs use without saying so).
6. **Board card (A8).** TaskCard footer: link icon + count when `linkCount > 0` (with an accessible label "n links"), "Blocked by n"
   text tag via the existing Badge when `blockedByOpen > 0`; colour never the only carrier; the card height grows only when shown.
   Figma 8:292/15:293 has no slot (C1: not verifiable): DECISION + components.md row "code-only addition".
7. **ADR 0092** (Accepted): web attachments, links and timeline (blob download with bearer, XHR upload with progress, single
   activity parsing module, invalidation rules). Do not edit `docs/adr/README.md`.

## Acceptance

Lint, typecheck, build pass; zero raw colours / arbitrary values in touched files; existing pages unchanged otherwise; the report
contains a **UI for WS4** section: every new accessible name, role, heading, button text, dialog title and live-region message
(WS4 writes selectors from it), the activity sentence table with the self-checked cases, and the list of write hooks whose
invalidation you changed.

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
