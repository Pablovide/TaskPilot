# Review 1 - Cross-review of task 3.4 (attachments, links, activity)

Reviewed `feat/attachments-activity` @ 65ef084 (the stack runs a tree one docs commit later, 59ed194; same code). Product code untouched.
Probe scripts live outside the repo. The compose stack was not started, stopped or rebuilt; only `docker compose exec api find/ls` and `logs` were used.

**Summary: 0 high, 2 medium, 12 low, 1 info.** No security finding: every probe of path traversal, header injection, sniffing, 413 and
authorization came out as designed. The two mediums are transactionality/availability edges, not data exposure.

## Findings

| id | sev | area | finding | evidence | fix |
|---|---|---|---|---|---|
| R1-01 | med | c | Upload compensation can delete a **committed** file. After `guard.SaveAsync` succeeds, a failing or cancelled `readStore.GetAttachmentAsync` (exception, or `null` -> `AttachmentNotFound`) falls into the `catch` / `result.IsFailure` branches, which call `CompensateAsync(stored)`. The row is committed, the file is gone: the attachment lists and then answers 404 `Tasks.AttachmentContentMissing` forever, and the client saw a 500 or 404. Window is narrow (read right after commit; a client abort in that window triggers it via `OperationCanceledException`). | `src/TaskPilot.Domain.Impl/Tasks/Commands/AttachmentCommands.cs:80-103` (compensation keyed only on `stored`, no "committed" flag). Not reproducible live without fault injection. | Set `committed = true` right after `saved.IsSuccess` and skip `CompensateAsync` when it is set; return the created row built from the aggregate (no re-read) or swallow a read failure after commit. Add a test: read store throws after a successful save -> file still exists. |
| R1-02 | med | a/c | Append-only writes lose to contention after 3 attempts and answer **409 `Concurrency.Conflict`**, which the contract and conventions do not list for `UploadAttachment` / `AddLink` (tasks.yaml documents only `Projects.Archived` for 409). Live: 12 parallel uploads to one task -> 6x 201, 6x 409; 8 parallel links -> 3x 201, 5x 409 (see log). A user whose 10 MiB upload loses the race re-uploads the whole file. Compensation is correct (rows 6 = files on disk 6). | `TaskWriteGuard.RunAppendOnlyAsync` (`MaxAppendOnlyAttempts`, ends `ConcurrencyErrors.Conflict`); `docs/api/modules/tasks.yaml` UploadAttachment/AddLink 409 text; `docs/api/conventions.md` row `Concurrency.Conflict` ("CreateTask or AddComment"). Probe P6. | Document the second 409 cause in tasks.yaml (UploadAttachment, AddLink) and in the conventions row; consider more attempts or a short backoff for uploads since the stored file is reused. Web: surface "try again" on that code (it already shows the problem title). |
| R1-03 | low | c | Ties on `OccurredAt` order by random Guid, so entries of one unit of work that share a timestamp are not in event order. `activity.md` ("entries of one unit of work keep the order of the events") is therefore not guaranteed. No single command raises two task events today (M9), and 0 ties appeared in 13 + 73 live entries. | `TaskReadStore.ListActivityAsync` `OrderByDescending(OccurredAt).ThenByDescending(Id)`; `docs/domain/activity.md` "Ordering and paging". | Reword the sentence in activity.md ("same-instant entries have no defined order") or add a sequence column when 3.6 raises several events per command. |
| R1-04 | low | c | Activity paging is an **offset** cursor (`o:<n>`) on a newest-first list: an entry written between two page requests shifts the offset and repeats the last row of the previous page. Pre-existing (2.7); now reachable because entries are real. Live paging with no concurrent writes was exact (3 pages / 5 pages / 73 unique of 73). | `TaskQueries.ListActivityAsync` `Page()`; `TaskReadStore.cs:175-197` `.Skip(skip).Take(take)`. | Keyset cursor on `(OccurredAt, Id)`; or let the web de-duplicate by `id` when appending pages. |
| R1-05 | low | e | `NamesAsync` loads the **whole Users table** into memory on every activity list, attachment list and board read, then filters in memory (EF cannot translate the value-object join). Fine for the demo, linear in users otherwise. | `TaskReadStore.cs` `NamesAsync` (`db.Set<User>()...ToListAsync()` then `.Where(wanted.Contains)`); same pattern in `BoardReadStore`. | Query `Where(u => wantedGuids.Contains(u.Id.Value))` if translatable, or project through a keyless view; otherwise record the limit. |
| R1-06 | low | d | Link dialog: the search input has `autoFocus` but focus opens on the **Link type select** (Dialog focuses the first focusable). Typing straight after opening goes to the select, not the search. Keyboard walk otherwise passes: Tab reaches "+ Link task" (23-25 tabs), Enter opens, Tab -> combobox, arrows move `aria-activedescendant`, Enter selects without submitting ("Selected: ..." in a polite live region), Tab -> Cancel -> Add link, Enter adds, focus returns to "+ Link task", first Escape clears the query, second closes with focus returned. | Playwright walk P8. `LinkTaskDialog.tsx` `autoFocus` on the input vs `Dialog` first-focusable rule. | Move the search input before the Link type select, or let `Dialog` honour an `initialFocus` ref. |
| R1-07 | low | b | Through the Next proxy (:3000) a body with a lying small `Content-Length` returns an empty-body 400 and a client-aborted/truncated upload returns a plain-text 500 (`Internal Server Error`), not the Api's problem+json. The Api direct answers 400 `Tasks.AttachmentInvalid` for the lying case. No file is stored either way. All three requested 413 cases are correct on both ports. | Probe P2: `curl -H "Content-Length: 300" --data-binary @11MiB` -> 8080: 400 problem; 3000: 400 empty. Socket probe on :3000 with 1 MiB of a declared 20 MiB -> 500 text. Web log: `Request body exceeded 10.13MB ... Only the first 10.13MB will be available` (the C16 setting). | Accept and record (proxy-level, client misbehaviour), or add a Next route handler that streams to the Api. |
| R1-08 | low | e | `docs/api/conventions.md` section header says every code in the table is produced by the Api layer "none from a `DomainError`", while the table now holds `Domain (kind ...)` rows (also pre-existing rows). The table is a curated subset: 24 `TaskErrors` codes (e.g. `Tasks.AttachmentInvalid`, `Tasks.DuplicateLink`, `Tasks.SelfLink`, `Tasks.LinkNotFound`, `Tasks.CursorInvalid`) have no row. The three new codes A9/C7 required (`AttachmentNotFound`, `AttachmentContentMissing`, `LinkTargetInvalid`) do have rows. | `docs/api/conventions.md:100-140` vs `TaskErrors.cs` (38 codes). | Fix the intro sentence; add rows for the new-behaviour codes `AttachmentInvalid`, `DuplicateLink`, `SelfLink`, `LinkNotFound` (all produced by 3.4 operations). |
| R1-09 | low | a | `Tasks.AttachmentInvalid` title shown to users for a missing `file` part: "An attachment needs a file name, content type, storage key and a size above zero." (mentions a storage key). | Probe P1 "UPLOAD wrong part name" / json body -> 400 with that title. | Split into a user-facing message per cause or a neutral "Send one file in the `file` part." for the controller path. |
| R1-10 | low | d | Status toasts accumulate in the live region and **errors persist** until dismissed: after a failed oversize/empty pick, later successful uploads show the old `alert` ("empty.txt: The attachment is empty...") next to "Uploaded ..." . Screen readers announce additions correctly, but stale errors stay in the page. | Probe P8 "live regions after drop". | Clear the previous message of the same source on the next attempt (or auto-dismiss danger toasts after a delay that WCAG 2.2.1 allows to be pausable). |
| R1-11 | low | d | A file dropped while an upload is in flight is silently ignored (`dropEffect = "none"` is set but the "Drop the file to upload it" hint stays visible and no message appears). Drag hint is visual only (no live region); the button is the keyboard path. | `AttachmentsSection.tsx` `onDrop` `if (!busy)`, `dragging` hint. | Show "Wait for the current upload" via the status region, or hide the hint while busy. |
| R1-12 | low | d | Versus Figma 2:257 (fetched in this session, see Figma below): the design shows **Comments / Task memory / Activity as tabs** and attachments as bordered rows with a file icon; the implementation stacks Activity under Comments and shows plain text rows with a download icon. Links are a flat "TP-08 - title" list in Figma, grouped by direction in the implementation (A7 asks for the grouping). Pure design drift, no behaviour impact; not recorded as a DECISION in `status.md` / ADR 0092. | `screens/task-detail-links-attachments.png` vs Figma 2:257 screenshot. | Record a DECISION (grouping and stacked activity as code-only deviations) in `docs/design/components.md`, or add the tab strip when task memory lands (3.7). |
| R1-13 | low | c | A crash between "file stored" and "row saved", or a killed process mid-write, leaves an unreachable file or a `.<guid>.tmp` that nothing sweeps (accepted limit, ADR 0090; the temp file is never served). | `LocalFileAttachmentStorage.SaveAsync` temp file; `AttachmentCommands.CompensateAsync`. | Optional: a startup sweep of `*.tmp` older than a day in the Worker. |
| R1-14 | low | a | `AddLink` with a non-enum string `linkType` returns 400 with an extra spurious field `errors.request: ["The request field is required."]` besides `errors.linkType`. | Probe P1 "ADDLINK badtype str". | Cosmetic: drop the `request` entry when the body is present but a member failed to convert (binder behaviour; may be framework-wide). |
| R1-15 | info | d | C1 was recorded NOT RUN ("Figma MCP exposes only authenticate"). In this session the Figma MCP was signed in (`whoami` ok) and node 2:257 rendered. C1/M1 can be updated; 2:257 exists, so the "no PNG export" premise of M1 no longer holds. | `get_screenshot(FdNbFTbitQzgb2yh0j5qzQ, 2:257)`. | Add a PNG of 2:257 to `docs/design/figma/` in the next docs pass. |

## Checked and fine (no finding)

- **a. Contract and ADRs.** All five operations and their statuses behave as C7/C10 (see log); `LinkTargetInvalid` is one body for missing, foreign-project and (by construction) invisible targets (ADR 0033: no enumeration). `RemoveLink`: 428 without If-Match, 412 stale, 204, then 404 twice and 404 for another task's link id; `AddLink` takes no If-Match (ADR 0039). Links never change status or the blocked flag (`TaskItem.AddLink/RemoveLink` touch only `_links`/`UpdatedAt`; GetTask status stayed Backlog). Same transaction (ADR 0018/0028): handlers run inside `EfUnitOfWork.SaveChangesAsync` before the single `SaveChanges`. Dispatcher is Scoped, resolves by runtime type, handler order is ordinal type name (recorded DECISION vs "registration order"). `blockedByOpen` went 1 -> 0 when the blocker moved to Done; links on a Done task are accepted (A6). Implemented count 43/64 matches the coverage table arithmetic (6+3+9+5+20 = 43).
- **b. Path/storage.** Key = `<projectId>/<taskId>/<attachmentId>` built from ids, `AttachmentStorageKey.IsValid` (strict lower-case GUID regex, `\z`) **and** a `GetFullPath` + root-prefix check run in `ResolvePath` for save, open and delete. File names are metadata only: `../../etc/passwd` stored as `passwd`, `..\..\win.ini` as `win.ini`, a 400-char name was accepted (sanitiser cap of 255 not probed: the stored length was not read back); CR/LF handling is in the header probes below. Content type is normalised (`not a type`, tab-bearing -> `application/octet-stream`).
- **b. 413.** Enforced before buffering: declared length above 10 MiB + 64 KiB is refused by the resource filter with no body read (0.003 s, `up=0`), chunked bodies are cut by Kestrel at the request limit (413 after ~10 MiB), a 64 MiB body stops at ~11 MiB sent. A small declared length with a bigger real body reads only the declared bytes -> 400, remaining bytes are never read. A file of exactly 10 MiB -> 201 on both ports; +1 byte -> 413. Volume file count unchanged by every 413/400 probe (63 -> 65 only from the two intended 10 MiB 201s). API log shows no warnings or errors for the whole run (startup warnings only). Memory: NOT RUN (`docker stats` is outside the allowed Docker commands); the argument is code-level: `MultipartReader` -> 80 KiB buffer -> temp file, no `IFormFile`, no `ReadToEnd`.
- **b. Downloads.** All 9 stored types incl. `text/html` and `image/svg+xml`: `Content-Disposition: attachment; filename="..."; filename*=UTF-8''...`, `X-Content-Type-Options: nosniff`, `Content-Length` exact, bytes equal, no `Accept-Ranges`. Injection: `%0d%0a` kept literal (`a_0d_0aX-Evil: 1.txt`), real CR/LF via `filename*` collapsed (`aX-Evil: 1.txt`), `"` and `;` quoted/escaped, non-ASCII -> `___` fallback + RFC 5987 form, content-type `text/html\tX` / `not a type` normalised; no `X-Evil` response header in any case.
- **b. Guard.** Outsider (`outsider@taskpilot.example`): 404 on upload, list, download, AddLink, RemoveLink, activity; archived project: 409 on UploadAttachment, AddLink, RemoveLink; list, download and activity stay 200. Unauthenticated upload 401.
- **b. Activity data.** Description, comment body, block reason, reassign context note/instruction/branch and file contents never appear (leak checks False for `SECRET` markers). Only ids, status names, score, file name, size, link type, key and a human display-name snapshot (`assignee.name`, documented in activity.md).
- **c. Transactionality.** `InProcessDomainEventDispatcher` lets handler exceptions propagate; `EfUnitOfWork.SaveChangesAsync` dispatches (all rounds) before calling `dbContext.SaveChangesAsync`, so an exception means no aggregate change and no entry; events stay on the aggregates. Existing proof: `InProcessDomainEventDispatcherTests.AnExceptionPropagatesAndStopsTheLaterHandlers` and `AHandlerExceptionAbortsTheUnitOfWorkBeforeAnySaveAndKeepsTheEvents` (line 206). Upload: stored file deleted on domain refusal, empty file, size breach, save failure and exceptions (but see R1-01); live proof under contention: 6 rows = 6 files. All 12 task events raised in `TaskItem` (`Raise(` grep: TaskCreated, TaskDetailsEdited, TaskAssigned, TaskReassigned, TaskBlocked, TaskUnblocked, CommentAdded, CommentEdited, TaskLinkAdded, TaskLinkRemoved, AttachmentAdded, TaskStatusChanged) have one handler each in `Domain.Impl/Tasks/Activity` (12 files) and each produced its entry live (create, edit title+desc, edit desc only, comment, edit comment, ToDo with score, assign, reassign, block, unblock, status moves, upload, link, unlink); identical edit text and identical comment edit wrote no entry. Newest first verified; no ties observed.
- **d. UI.** Screens read: task detail, board indicators (link icon + count with sr-only text, amber "Blocked by n" tag: colour not the only carrier). Raw colour / arbitrary-value grep over `web/src` (hex, rgb/hsl, `w-[..]`-style, `[#..]`): 0 hits outside `globals.css`; the only inline styles are dnd-kit transform, popup position and the progress width (dynamic values). New components add no animation (reduced motion emulated; progress bar has `role=progressbar` with min/max/now). Upload via keyboard: Tab reaches "+ Upload", Enter opens the file chooser; the 10 MiB + 1 message equals the server text; empty file message; drop zone (drag hint, 3 files via input/drop uploaded, text drag ignored); download via click yields the right file name. Timeline lines render for upload/link/create.
- **e. Docs.** activity.md table matches live `data` for every type probed (0-6, 10-14; reserved 7-9 not written); messaging.md, task-status.md (G4 text), running-locally.md (volume, wipe), `.env.example`, compose volume, schema.md (CK 0..14, `010-schema.sql` constraint list 0..14 in the migration block) are consistent; coverage.md 43/64 correct; ADR/conventions: see R1-08.

## Not run / limits

- Memory/disk effects beyond file counts: no `docker stats` (not in the allowed Docker commands).
- SQL integration tests do not exist (task 3.8); everything SQL-side was covered by the live stack only. Probed with links, attachments and 73 activity entries: GetTask, GetBoard, ListTaskActivity (limit 0/201/abc -> 400, bad cursor -> 400 `Tasks.CursorInvalid`), ListAttachments, five operations: no 500 anywhere.
- Reassign with agent assignee, Review column UI, and the remove-link confirm dialog were not driven by Playwright (WS4 specs cover them).
- The probes left data in the running stack (projects `Review1 RV...`, `Other ...`, `Arch ...`, about 20 tasks, ~20 files) and the volume now holds 82+ files.

## Probe log (requests -> status)

Stack: Api http://localhost:8080, web http://localhost:3000. Probe scripts in the session scratchpad (outside the repo); admin from `.env`.

### P1 five operations, headers, names
```
POST /projects (Review1 RVNSQMD)                              201
OUTSIDER upload / list / download / AddLink / RemoveLink / activity   404 x6
UPLOAD plain.txt text/plain                    201  DL 200 attachment; filename="plain.txt"; filename*=UTF-8''plain.txt  nosniff  CL=11 bytes_eq
UPLOAD page.html text/html                     201  DL 200 CT text/html, attachment, nosniff, bytes_eq
UPLOAD pic.svg image/svg+xml                   201  DL 200 CT image/svg+xml, attachment, nosniff, bytes_eq
UPLOAD x.bin octet-stream                      201  DL 200
UPLOAD 'resume "q";x.pdf' (my raw quote, malformed header)  400   (probe error: an unescaped quote breaks the header; not a product defect)
UPLOAD ../../etc/passwd                        201  fileName=passwd
UPLOAD ..\..\win.ini                           201  fileName=win.ini
UPLOAD 400-char name                           201  DL filename quoted, 200
UPLOAD <Japanese>.txt                          201  DL filename="___.txt"; filename*=UTF-8''%E6%97%A5%E6%9C%AC%E8%AA%9E.txt
UPLOAD filename="a%0d%0aX-Evil: 1.txt"         201  DL filename="a_0d_0aX-Evil: 1.txt"  no X-Evil header
UPLOAD filename*=UTF-8''a%0D%0AX-Evil%3A%201   201  fileName=aX-Evil: 1.txt  DL no X-Evil header
UPLOAD ct "text/html; x=1" / "text/html;charset=utf-8"  201  served as sent
UPLOAD ct "not a type" / "text/html<TAB>X"     201  stored application/octet-stream
UPLOAD empty 400 | wrong part name 400 | JSON body 400 | no auth 401
DL unknown attachment id 404 | DL attachment of T1 via T2 404
LIST 200 oldest first, uploaderDisplayName "Administrator"
ADDLINK Blocks T1->T2 201 (targetKey/Title/Status) | dup 409 | self 400 | missing target 400 | linkType "Nope" 400 | linkType 99 400
ADDLINK T3 DependsOn T1 201
GetTask T1: links [T2 Blocks], linkedFrom [T3 DependsOn], status Backlog | GetTask T2 linkedFrom [T1 Blocks]
REMOVELINK no If-Match 428 | stale 412 | ok 204 | again 404 | link of another task 404
```
### P2 413 (curl, both ports; Content-Length and chunked)
```
:8080 chunked 10MiB+1 413 | declared 10MiB+1 413 | chunked 11 MiB 413 | declared 11 MiB 413 (up=0) | 20 MiB 413 | 64 MiB 413
:3000 same matrix: all 413 (problem+json Tasks.AttachmentTooLarge), declared-length ones answered in ~5 ms
lying CL=300, real 11 MiB      :8080 400 (problem)   :3000 400 (empty body)
lying CL=70, real 10 MiB file  :8080 400             :3000 400 (empty body)
exactly 10 MiB file            :8080 201             :3000 201
raw socket 1 MiB of declared 20 MiB (client abort) :3000 500 plain text
files on volume before 63, after all probes 65 (the two 10 MiB 201s); API log: no warn/fail/exception lines
web log: "Request body exceeded 10.13MB for .../attachments. Only the first 10.13MB will be available"
```
### P3 activity, pagination, board, archive
```
create task, PATCH title+desc, PATCH desc, PATCH identical (200, no entry), POST comment, PATCH comment, PATCH comment identical (200, no entry),
move ToDo score 5, assign, block, unblock, move Doing, upload, AddLink, RemoveLink   all 2xx
activity: 13 entries newest first, types TaskCreated..LinkRemoved as in activity.md, no ties; leak checks False
paging limit=3 -> 5 pages, 13 unique, same order as the unpaged list; limit=25 over 73 entries -> 3 pages, 73 unique, descending
limit=0 / 201 / abc -> 400 | cursor=garbage / AAAA -> 400 Tasks.CursorInvalid
GetTask 200 | GetBoard 200 cards linkCount/blockedByOpen present | cross-project AddLink 400 LinkTargetInvalid
archive project -> upload 409 | AddLink 409 | list 200 | activity 200
```
### P4 more
```
X blocks Y: card Y (1,1), X (1,0); X -> ToDo/Doing/Review/Done all 200; Y (1,0) after X Done; RelatesTo link on Done X 201
reassign without workingBranch 400 Tasks.WorkingBranchRequired; with branch/contextNote/instruction 200, Reassigned data has from/to only (no notes)
member (ada, team access) upload 201
archived project P3: AddLink 409, RemoveLink (If-Match) 409, upload 409, download 200, list 200; outsider upload 404, RemoveLink 404
```
### P6 contention (R1-02)
```
12 parallel uploads, one task: [201,201,201,409,409,409,409,409,201,201,201,409]  rows 6, files on disk 6
8 parallel uploads: 5x201 3x409 | 8 parallel AddLink: 3x201 5x409 | mixed 8: 4x201 4x409; after: 8 attachments, 4 links, AttachmentAdded 8, LinkAdded 4 (entries = rows)
no *.tmp files left
```
### P8 Playwright (Chromium, 1440x900, reduced motion, standalone script outside the repo)
```
Tab x23-25 -> "+ Link task"; Enter -> dialog; focus on Link type select (R1-06); Tab -> Search tasks combobox
ArrowDown/Up move aria-activedescendant; Enter -> "Selected: KEY title" (aria-live polite), dialog stays open
Tab -> Cancel -> Add link -> leaves dialog; Escape (query set) clears; Escape closes, focus back on "+ Link task"
Enter on Add link -> status "Linked RVNSQMD-8 (relates to)", dialog closed, focus on "+ Link task"
Tab -> "+ Upload"; Enter -> file chooser (single file); set file -> "Uploaded up1.txt"
10 MiB+1 file -> alert "big11.bin: The attachment exceeds the maximum allowed size of 10485760 bytes." (no request)
empty file -> alert "empty.txt: The attachment is empty. Choose a file with content."
drop of a file: hint "Drop the file to upload it" while dragging, upload, timeline shows 3 "uploaded ..." lines; text drag: no hint
download click: suggested file name up1.txt
```
Figma (C1): `whoami` ok, `create_session` ok, `get_screenshot(FdNbFTbitQzgb2yh0j5qzQ, 2:257)` returned a 1440x1240 frame (compared in R1-12).
