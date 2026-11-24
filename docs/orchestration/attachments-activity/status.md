# Attachments and activity orchestration status (task 3.4)

Lead: Claude Code on `feat/attachments-activity`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below. Contract: `contract.md` (A1-A11 verbatim + lead amendments C1-C16).

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build TaskPilot.slnx -c Release` 0 warnings; `dotnet format --verify-no-changes` clean; `dotnet test` 1220 Domain + 147 Api = 1367 passed; web `lint` / `typecheck` / `build` pass; implemented operations 38/64; Playwright 99/99 (58.7 s) on a clean compose stack from the phase-1 tree (login 200 / refresh 600, `E2E_MEMBER_PASSWORD` from `.env`); earlier screenshots restored with `git restore` |
| Orca CLI | 1.4.261, runtime reachable |
| Docker | CLI 20.10.22; daemon was stopped, started by the lead (as 3.1 L4 / 3.3); server 20.10.22 |
| Toolchain | .NET SDK 10.0.301, Node v26.0.0 |
| Figma MCP | NOT RUN: only `authenticate` / `complete_authentication` exposed (no session); signing in needs Pablo's browser (C1) |
| Base | `feat/attachments-activity` from `main` @ 3a4b23e |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, contract, status, 5 briefs) | done |
| 2 | Dispatch WS0; integrate; migration for ActivityType 10-14 (C6); checks | done: WS0 merged 52b25c3; migration `ActivityTypeAppend` + 010-schema.sql (M8) |
| 3 | Dispatch WS1 + WS2 + WS3 in parallel; integrate WS1, WS2, WS3 (rebased) | done: WS1 312c59c, WS2 6d685ab, WS3 9ddc65a (M9, M10, M12) |
| 4 | Lead changes (ADR index, coverage.md, parity 64/64, overview.md) | done: e9dc7d6; parity 64/64 no differences (M14) |
| 5 | Dispatch WS4 against the clean compose stack; integrate | done: 3 bugs from the lead probe (M13) + 1 from WS4 (M15) fixed; WS4 c645fa9, 170/170 twice (M16) |
| 6 | Cross-review (max 2 cycles) | cycle 1 done (15 findings: 0 high, 2 med, 12 low, 1 info; 8 fixed, 7 accepted); no cycle 2 (M17) |
| 7 | Verification + final summary | done, see Final summary |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_215ed575b615 | ctx_a6565848aba2 | `~/orca/workspaces/TaskPilot/feat-attachments-activity-ws0` (run_abd04012c1e4) |
| 1 | Claude Code | task_a0bcf3ce4aa9 | ctx_768aea91158e | `~/orca/workspaces/TaskPilot/feat-attachments-activity-ws1` |
| 2 | Claude Code | task_c54570b2773c | ctx_5d07059fa8a2 | `~/orca/workspaces/TaskPilot/feat-attachments-activity-ws2` |
| 3 | Claude Code | task_a30dfedfc5d3 | ctx_31ea819fe837 | `~/orca/workspaces/TaskPilot/feat-attachments-activity-ws3` |
| 3 follow-up | Claude Code | task_b53daa915bf6 | ctx_6d6ced2dabfc | same worktree |
| 4 | Claude Code | task_99a1efadc0ba | ctx_b020db78647a | `~/orca/workspaces/TaskPilot/feat-attachments-activity-ws4` (from c7dc097, lead notes appended to the brief at dispatch) |
| review1 | Claude Code (read-only) | task_e8efe4303282 | ctx_67cb03a11a90 | `~/orca/workspaces/TaskPilot/feat-attachments-activity-review1` |

## DECISION lines (lead)

- DECISION M1 (C1): Figma MCP not signed in -> every Figma step NOT RUN; 2:257 has no PNG export, so the task detail sections follow
  the 2.7/3.3 screens, the design-system docs and A7's copy. Rejected: starting the OAuth flow (needs Pablo).
- DECISION M2 (C6): the ActivityType check constraint lists 0-9, so A11's "schema should not change" is false: the lead writes one
  migration (CK only) in phase 2 and regenerates `db/init/010-schema.sql`. `ActivityEntries.Data` is `nvarchar(max)`: fits A4.
- DECISION M3 (C2, C3): the actor parameters and the pre-generated attachment id are domain signature changes owned by WS0, which
  also updates the callers (TaskCommands, the seeder's `Assign` line) so later workstreams build on a green tree.
- DECISION M4 (C4): `IDomainEventHandler.HandleAsync` returns `Task<Result>` so "business failure logged and ignored" is observable
  by the dispatcher; there is no implementation yet. Rejected: handlers logging their own failures (no single place, not testable).
- DECISION M5: WS2 may add its service registrations to `DomainServiceCollectionExtensions.cs` and its upload limits to the Api
  `Program.cs` / options in phase 3 (lead-only files otherwise): it is the only phase-3 workstream that needs DI lines (WS1's handlers
  are found by WS0's assembly scan), so there is no conflict, and it keeps WS2's runtime testable. Rejected: lead applying DI lines
  after the fact (WS2's own Api tests would run against an unwired service).
- DECISION M6 (N7 of 3.3): Orca `worker-start` has no permission flag; briefs forbid prompting and `ask`; every worker gets a new
  top-level worktree based on `feat/attachments-activity`, as in 3.2/3.3.
- DECISION M7: ADR ranges unchanged (0085 last taken): WS0 0086-0088, WS1 0089, WS2 0090-0091, WS3 0092, WS4 0093.
- DECISION M8: WS0 integrated (52b25c3, no conflicts). Accepted all its DECISIONs D1-D14, notably: storage throws
  `AttachmentSizeLimitExceededException` past `maxBytes` (WS2 maps it to 413); no root path in code/appsettings, compose sets
  `/var/lib/taskpilot/attachments`, otherwise `<temp>/taskpilot-attachments`; identical EditComment/EditDetails text -> success, no
  event, EditedAt not set; activity `data` stores a display-name snapshot (`name`) for human references (A4 "short label") and never
  the block reason; handler order = ordinal full type name; every new contract field REQUIRED. Lead migration
  `20261123172616_ActivityTypeAppend` (CK only, 0..14, generated by `dotnet ef` with the design-time factory and formatted with
  `dotnet format`); `db/init/010-schema.sql` regenerated idempotent (BOM/CRLF stripped to match the file), applied twice to the
  running database without error, constraint read back 0..14; `schema.md` row updated. Checks after merge: build 0 warnings, format
  clean, 1263 Domain + 187 Api pass, web lint/typecheck/build pass, `docker compose config` passes.
- WS3 finished first; merge held until WS1 and WS2 are in (order WS1, WS2, WS3). Its DECISIONs accepted ("Related from" for
  incoming RelatesTo, no remove on incoming links, XHR upload with its own 401 refresh + one retry, binary `formatBytes`, UTC dates,
  "Blocked by n" in the warning tone, upload messages only through the live region). Open point: the Attachment DTO has no uploader
  display name (A5 wants one); settled with WS2's report.
- DECISION M9: WS1 integrated (312c59c). Accepted D1-D6, including the four-line `DependencyConventionTests` change WS1 needed outside
  its files (`Domain.Tasks.Activity` reads Projects and Identity ports for the task key and display names; rejected: carrying them in
  the events). Its tie finding (same `OccurredAt` -> random Guid order) is real only for multi-event units of work: the lead gave the
  seeder distinct, increasing step times (two hours per task, one minute per step, all in the past). Not done from the request:
  seeded comments/links/edits (they would change seeded counts and screenshots the existing suite asserts; WS4 creates its own rich
  data). Rejected for now: a sequence column for the tie-break (schema change for a case no single command produces).
- DECISION M10: WS2 integrated (6d685ab, no conflicts). Accepted D1-D15: streaming `MultipartReader` (no IFormFile), `[UploadSizeLimit]`
  filter reading the single configured limit, per-part reader limit off so the byte-exact storage cap decides 413 and a malformed or
  truncated body is 400 (to be probed in phase 5/6 with declared and chunked oversized bodies), the content-missing Warning logged in
  the controller (Domain.Impl has no logging package), download through the guard / list through the visibility filter, append-only
  retry re-uses the stored file and every final failure deletes it, `ITaskReadStore` default interface members, the cross-project or
  missing target as one `Tasks.LinkTargetInvalid`, undefined `linkType` -> 400 `Validation.Failed`, `ProjectAccessCoverageTests`
  updated outside its list (it pins the covered set). Request applied: contract `Attachment.uploaderDisplayName` (required), lint
  valid, bundle + JSON fixture regenerated (84b4815). Checks: build 0 warnings, format clean, 1354 Domain + 224 Api pass.
- WS3 sent a follow-up (dispatch ctx_6d6ced2dabfc): merge `feat/attachments-activity` into its branch (no rebase: the safety rules
  forbid rewriting history; same effect for integration), use `uploaderDisplayName`, re-check its types against the runtime DTOs.
- DECISION M11: implemented operations are 43/64, not the prompt's expected 44: 38 after 3.2 + 5 in 3.4 (`ListTaskActivity` was already
  counted in 2.7); 21 actions still return `NotImplementedYet()` (AI provider 3, agent runs 6, refinement 4, task memory 4, repository
  link 4). coverage.md, ADR index rows 0086-0091 and overview.md (handlers in the same commit, attachment flow) updated.
- DECISION M12: WS3 follow-up merged its branch with `feat/attachments-activity` (no conflicts), uses the required
  `uploaderDisplayName`, all field names checked against the runtime DTOs; integrated 9ddc65a. Web lint/typecheck/build pass, colour /
  arbitrary-value grep 0 hits. Accepted: TaskCard `linkCount`/`blockedByOpen` optional in the web type until WS4's logic fixtures
  include them (to tighten after WS4).
- DECISION M13: phase-5 live probe on the clean stack (Python script, admin token; through the Api and through the Next proxy) found
  three product bugs the unit tests could not see; the lead fixed them (owner workers finished; small and local, as 3.3 N10):
  1. Every real upload answered 400 `Tasks.AttachmentInvalid`: MVC's form value providers read the whole multipart body during model
     binding, so WS2's `MultipartReader` found no `file` part (WS2's harness calls the action directly, skipping binding). Fix:
     `UploadSizeLimitAttribute` (a resource filter, runs before binding) removes the Form/FormFile/JQueryForm value-provider factories;
     regression test added (0f1b596).
  2. Seeded tasks had no `TaskCreated` entry (WS1 D3) and seeded humans would lose their display name: the handlers run before
     SaveChanges and `ProjectRepository`/`UserRepository.GetByIdAsync` only queried SQL. Fix: both return an aggregate that is Added in
     the current unit of work from the change tracker first; the seeder adds each project before its tasks (3971889). Rejected: two
     SaveChanges in the seeder (breaks its all-or-nothing idempotency gate).
  3. A 10 MiB upload through the Next proxy answered a plain 500 (C16): Next 16.4.6 buffers proxied bodies and cuts them at
     `experimental.proxyClientMaxBodySize` = 10 MiB, below a 10 MiB file + framing. Fix: 10 MiB + 128 KiB in `next.config.ts`, above
     the Api's request limit (10 MiB + 64 KiB), so the Api always decides (a8bee65).
  After the fixes, through the proxy: 12 B and exactly 10 MiB -> 201, download bytes equal, `Content-Disposition: attachment;
  filename="r_sum_.txt"; filename*=UTF-8''r%C3%A9sum%C3%A9.txt`, `nosniff`; 10 MiB + 1 and 20 MiB -> 413 `Tasks.AttachmentTooLarge`;
  seeded TP-5 timeline TaskCreated -> StatusChanged (score 8) -> Assigned -> StatusChanged, newest first. Backend 1354 + 225 pass.
- DECISION M14: runtime-vs-contract parity (method as 3.1 L15: runtime `/openapi/v1.json` of the compose Api vs the bundle;
  operationIds, method + path, status codes ignoring 501, header/query/path parameters with `required`, request-body presence):
  64 contract ops, 64 runtime ops, no differences; 25 runtime operations still declare 501 (the 21 stubs + partial ones).
- DECISION M15: WS4 escalated (blocked): GetTask and the re-read after CreateTask answered 500 for every task. Cause (Api log): EF
  could not translate `orderby target.Number.Value` (TaskNumber value object) in WS2's `TaskReadStore.GetTaskAsync` link queries,
  which no SQL-free test executes. Lead fix: order outgoing / incoming links in memory after materialisation (b4ad533). Live probe through
  the proxy after the fix: CreateTask 201; AddLink Blocks 201 with targetKey/Title/Status; GetTask links on the source and `linkedFrom`
  on the target; board `linkCount`/`blockedByOpen` source (1,0), target (1,1); ListAttachments 200; RemoveLink 204 with If-Match;
  timeline LinkRemoved, LinkAdded, TaskCreated. Stack reset clean (`down -v`, `up --build`), WS4 told to merge the branch and continue.
  Lesson recorded for phase 6: the five operations' SQL paths are only covered by E2E (SQL integration tests are task 3.8).
- DECISION M16: WS4 integrated (c645fa9) after one escalation (M15) and one nudge (it ended a turn while its first full run was in
  the background). Suite 99 -> 170 tests, 170/170 twice (1.1 min each), no `test.fixme` left; four 3.4 screenshots committed, earlier
  ones restored. Accepted its DECISIONs: "promote" = Backlog -> ToDo with score and "move" = ToDo -> Doing, plus a same-column reorder
  that writes no entry; the task detail shot uses 1440x1500 (the page scrolls inside the shell, so a 900-high shot cuts the timeline;
  board and dialog shots stay 1440x900); upload progress not asserted (no sleeps), the final status and row are; earlier tasks'
  task-detail screenshots left as they were (the lead does not regenerate them: they document their own tasks). Requests applied:
  `TaskCard.linkCount` / `blockedByOpen` required in `types.ts` (lint, typecheck, build pass); ADR index rows 0092, 0093. Noted, not
  bugs: AddLink bumps the source version (as every task write; the client re-reads the ETag), first assignment ignores a branch.
## Cross-review cycle 1 (`review1.md`; reviewer probed the live stack: the five operations, 413 with small-declared / chunked / over-declared bodies on :8080 and :3000, header injection, the guard with an outsider and an archived project, activity paging over 73 entries, keyboard walks; no security finding)

| # | Resolution |
|---|---|
| R1-01 med | fixed: upload compensation skips the delete once the row is committed (`committed` flag), so a failing re-read or client abort after the save never orphans the row; Domain test `AFailureAfterTheCommitKeepsTheStoredFile` |
| R1-02 med | fixed (docs): `Concurrency.Conflict` 409 after 3 append-only attempts documented on UploadAttachment and AddLink (tasks.yaml) and in the conventions row; lint valid, bundle + fixture regenerated. Accepted: no backoff or more attempts (12 parallel uploads to ONE task is not a realistic load; the web shows the problem title and the user retries; compensation was correct under contention: 6 rows = 6 files) |
| R1-03 low | fixed (docs): activity.md no longer claims event order for same-instant entries; sequence column named as the fix for 3.6/3.7 |
| R1-04 low | accepted: offset cursor on activity is pre-existing (2.7) and only repeats a row when an entry lands between two page requests; keyset cursor recorded for later (the web loads one page) |
| R1-05 low | accepted: `NamesAsync` reads all users (EF cannot translate the value-object join); demo/MVP scale, recorded for task 3.8 with the SQL integration tests |
| R1-06 low | fixed: the search field comes before the link-type select, so the native dialog focuses it on open; e2e asserts `toBeFocused` |
| R1-07 low | accepted: a lying small Content-Length / aborted upload through the Next proxy answers 400 empty / 500 text instead of problem+json (client misbehaviour, nothing stored; the Api answers problem+json directly). Rejected: a streaming route handler in Next (new proxy code for broken clients) |
| R1-08 low | fixed (docs): conventions 2.3 intro states it lists Api codes plus domain codes needing a note; rows added for `Tasks.AttachmentInvalid`, `SelfLink`, `DuplicateLink`, `LinkNotFound` |
| R1-09 low | accepted: the `Tasks.AttachmentInvalid` title mentions a storage key; it is the domain error's text for every cause; the web shows its own messages for empty/too large. Recorded for a later copy pass |
| R1-10 low | accepted: stale danger toasts stay until dismissed (the shared StatusMessage behaviour since 3.3; changing it touches every screen) |
| R1-11 low | fixed: while an upload runs the drag hint reads "Wait for the current upload to finish" instead of inviting the drop |
| R1-12 low | fixed (docs): grouped links, plain attachment rows and stacked Activity recorded as deviations from Figma 2:257 in components.md |
| R1-13 low | accepted (ADR 0090): a crash between store and save can leave an unreachable file or a `.tmp`; a sweep is optional future work |
| R1-14 low | accepted: the extra `errors.request` entry for an unconvertible `linkType` string is framework binder behaviour, shared by every JSON body |
| R1-15 info | recorded: the reviewer's session had the Figma MCP signed in and compared 2:257 (M1 superseded for the review); the lead's session still exposes only `authenticate`, so no PNG export of 2:257 was added (NOT RUN, for a later docs pass) |

- DECISION M17: no review cycle 2. Why: no high finding and no security finding; both mediums are fixed (one with a unit test, one in
  docs); the other fixes are local (focus order with an e2e assertion, a hint text, docs). Phase 7 re-runs everything on a clean stack.
  Rejected: a second reviewer pass for local fixes (same reasoning as 3.3 N11).
- DECISION M18 (phase 7): the first full run on the clean stack failed one 3.3 board test (1 of 170); repeated alone it failed 2 of 8.
  Cause: the test asserts the optimistic "Done" card, then reads the server board ONCE before the MoveTask commit; since 3.4 every write
  also runs the activity handlers, so the window is wider. Test bug, not product: the server is now polled (`expect.poll`) before the
  id lookup; 12/12 with `--repeat-each=12`, then the whole suite twice on a fresh stack. Rejected: `test.fixme` (the flow is correct).

## Final summary

**Verification on `feat/attachments-activity` (final tree)**

| Check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | 1355 Domain + 225 Api = 1580 pass (baseline 1220 + 147 = 1367) |
| redocly lint / bundle | valid; bundle regenerated with no diff; JSON fixture byte-identical to a fresh bundle |
| web `npm run lint` / `typecheck` / `build` | pass |
| grep `web/src/{components,lib,app/(app)}` for raw colours / arbitrary Tailwind values | 0 hits |
| `docker compose down -v` + `up --build -d --wait` (login 200, refresh 600) | all 5 services healthy from clean volumes; db-init applies the migration (CK 0..14); volume `taskpilot_attachments` created |
| Playwright whole suite on the clean stack | 170/170 twice (1.1 min / 1.0 min) after M18 (baseline 99): + logic, api-attachments-links, task-attachments-links, screens (4 new shots) |
| Upload survives an api restart | upload 201, `docker compose restart api`, download 200, SHA-256 equal |
| Runtime-vs-contract parity | 64/64, no differences (M14) |
| `docker compose down -v` | done; earlier tasks' screenshots restored, 3.4 screenshots from the final clean run |
| Figma MCP | NOT RUN in the lead session (only `authenticate`); the reviewer session was signed in and compared 2:257 (R1-12, R1-15) |

**Operations.** Implemented in 3.4: `UploadAttachment`, `ListAttachments`, `DownloadAttachment`, `AddLink`, `RemoveLink`;
`ListTaskActivity` now returns real entries. 43/64 implemented (M11; the expected 44 was an arithmetic slip). Still 501: AI provider and
project repository link (3.5: `GetAiProvider`, `ConfigureAiProvider`, `TestAiProvider`, `GetProjectRepository`, `LinkProjectRepository`,
`UpdateProjectRepository`, `UnlinkProjectRepository`), refinement (3.6: `ListRefinementRounds`, `GetRefinementRound`, `QueueAnalystRun`,
`AnswerRefinementQuestion`, `ConfirmRefinementScore`), agent runs and task memory (3.7: `ListTaskAgentRuns`, `GetAgentRun`,
`CancelAgentRun`, `GetAgentRunProposal`, `ApproveAgentRunProposal`, `ListTaskCheckpoints`, `AddTaskCheckpoint`, `ListTaskSummaries`,
`AddTaskSummary`); `AssignTask` to or from the agent (3.7).

**Activity types as built** (`docs/domain/activity.md`, ADR 0088; every `data` is compact JSON with `v: 1`; actor = the event's actor;
token usage null for humans; never comment bodies, descriptions, block reasons, notes, branches or file contents)

| Int | Type | Event | `data` fields |
|---|---|---|---|
| 0 | TaskCreated | TaskCreated | `key` |
| 1 | StatusChanged | TaskStatusChanged | `from`, `to`, `score?` (only when the move set it) |
| 2 | Assigned | TaskAssigned (new) | `assignee` ref (`kind`, `id?`, `name?` snapshot) |
| 3 | Reassigned | TaskReassigned | `from`, `to` refs |
| 4 | Blocked | TaskBlocked | none (reason not stored) |
| 5 | Unblocked | TaskUnblocked | none |
| 6 | CommentAdded | CommentAdded | `commentId`, `replyTo?` |
| 7-9 | RefinementEvaluated, AgentRunStarted, AgentRunFinished | reserved for 3.6/3.7 | not written |
| 10 | DetailsEdited | TaskDetailsEdited (new) | `fields` (`title`, `description`) |
| 11 | CommentEdited | CommentEdited (new) | `commentId` |
| 12 | AttachmentAdded | AttachmentAdded (new) | `attachmentId`, `fileName`, `sizeBytes` |
| 13 | LinkAdded | TaskLinkAdded (new) | `linkId`, `targetTaskId`, `targetKey?`, `linkType` |
| 14 | LinkRemoved | TaskLinkRemoved (new) | same as LinkAdded |

**What a member can now do.** Every task write leaves a timeline line in the same commit (create, edit title/description, move,
promote with score, assign, reassign, block, unblock, comment, edit comment, upload, link, unlink); the timeline shows an avatar, a
sentence, relative time with the absolute time on hover, newest first. Upload a file (button or drag onto the section, progress bar,
10 MiB client and server check), list and download attachments (always as a download, `nosniff`). Link a task to another task of the
same project (Blocks / Depends on / Relates to) through a keyboard-operable search dialog, see both directions on the detail page
(Blocked by / Depended on by / Related from), remove outgoing links; board cards show a link count and "Blocked by n".

**New ADRs (Accepted):** 0086 in-process domain event dispatching; 0087 attachment storage; 0088 activity data schema v1; 0089 activity
entries written by in-process handlers; 0090 attachment upload and download; 0091 task links; 0092 web attachments, links and timeline;
0093 attachments, links and activity E2E strategy. Migration `20261123172616_ActivityTypeAppend` (check constraint only).

**DECISION lines:** M1-M18 above; worker DECISIONs in `ws0-report.md` to `ws4-report.md`; review resolutions in the cycle 1 table;
`// DECISION:` comments in code for every choice the contract left open.

**Lead fixes after workers finished (each local, each with a test or a probe):** streamed upload model binding (M13.1), unsaved
aggregate lookups for handlers (M13.2), Next proxy body limit (M13.3), GetTask link ordering (M15), committed-upload compensation
(R1-01), link dialog focus and busy drop hint (R1-06, R1-11), board e2e race (M18).

**Gap R12 handed to 3.5:** model name and cost on `ActivityEntry` are still missing (only token usage exists); the AI layer of 3.5
knows models and prices (coverage.md "Domain changes requested").

**Deviations from the wireframes (Figma 2:257, 15:293)**
- Links are grouped by type and direction (A7) where 2:257 shows one flat list; attachments are plain rows with a download button
  where 2:257 shows bordered rows with a file icon; Activity is stacked under Comments where 2:257 has Comments / Task memory / Activity
  tabs (tab strip when task memory lands in 3.7). Recorded in components.md.
- The board card footer indicator (link count, "Blocked by n") is a code-only addition (no slot in 8:292 / 15:293).
- Upload drop zone, progress bar and the link dialog are code-only.

**Deviations from the TFG report (to update in the document)**
- Table 1, module 10 (activity history): entries are written by in-process handlers in the same transaction as the change; `data` is a
  versioned JSON object per type (no free text, no sensitive content); human actions carry no token usage; model name and cost (R12)
  arrive with 3.5.
- Table 1, module 11 (attachments): one file per upload, 10 MiB, no type allow-list (always served as a download with `nosniff`), local
  file storage on a Docker volume behind a port, no deletion or replacement, no Range requests.
- Table 1, module 15 (task links): links are directional and same-project only; three types; links are informative and never change
  status or the blocked flag; editing a link is remove + add.

**For Pablo to review afterwards**
- M13 / M15 / review 1: the lead fixed WS2/WS3/WS4 code after their workers finished (four bugs only the live stack showed: upload
  binding, unsaved lookups, proxy body limit, GetTask link ordering; plus R1-01, R1-06, R1-11, M18). SQL-backed paths of the new
  operations are covered only by E2E until the SQL integration tests of 3.8.
- Accepted lows: offset paging of activity (R1-04), all-users name lookup (R1-05), proxy answers for lying or aborted uploads (R1-07),
  `AttachmentInvalid` copy (R1-09), persistent danger toasts (R1-10), possible orphan file after a crash (R1-13).
- The demo seeder now staggers each task's step times (two hours per task, one minute per step) and writes entries through the
  handlers; no seeded comments, links or attachments (existing tests count seeded data).
- Add a PNG export of Figma 2:257 to `docs/design/figma/` (the lead session could not sign in).
- Nothing was pushed. Branch `feat/attachments-activity` is ready for a PR; worker branches `Pablovide/feat-attachments-activity-ws0`
  to `-ws4` and `-review1` and their Orca worktrees can be removed.
