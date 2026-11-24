# Review 1 - Cross-review of task 3.4 (agent: Claude Code, READ-ONLY on product code)

You review `feat/attachments-activity` @ 65ef084 (WS0-WS4 integrated plus lead fixes M13/M15, see `status.md`). You change NO
product file: you write `docs/orchestration/attachments-activity/review1.md` (and may add throwaway probe scripts OUTSIDE the repo).
The compose stack is running from this tree (web http://localhost:3000, Api http://localhost:8080, clean volumes, login limit 200,
refresh limit 600; admin credentials and `Seed__DemoPassword` are in the repo `.env`). Do NOT start, stop, rebuild or `down` it.
Work in the worktree Orca gave you.

Read first: `contract.md` (A1-A11 + C1-C16), `status.md` (all DECISION lines, especially M13 and M15: four bugs only a live stack
showed), the five `ws<N>-report.md`, ADRs 0086-0093, `docs/domain/activity.md`.

## What to review (each finding: id, severity high/med/low, evidence (file:line, command + output, screenshot), and a concrete fix)

a. **Code vs contract and ADRs.** Every A-item and C-item implemented as written or with a recorded DECISION; ADRs 0018/0028 (same
   transaction), 0039 (If-Match only on RemoveLink), 0017 (links never touch the blocked flag or status), 0033 (404 over 403).
b. **Security.** No path traversal or user-controlled storage path (read `AttachmentStorageKey`, `LocalFileAttachmentStorage`, the
   upload path). 413 enforced before buffering: send (1) a body with a SMALL declared Content-Length but a larger real body,
   (2) a chunked body (no Content-Length) over 10 MiB, (3) a declared Content-Length over the limit, each directly to :8080 and
   through :3000; observe status, memory/disk effects (no file left in the volume: `docker compose exec api ls -R
   /var/lib/taskpilot/attachments` is read-only and allowed), and the API log. Downloads always `attachment` + `nosniff`, never inline,
   for every content type incl. `text/html` and `image/svg+xml`. Filename header injection impossible (CR/LF, quotes, `;`, non-ASCII,
   very long names). Every one of the five operations goes through the guard: an outsider (`outsider@taskpilot.example`) gets 404 on
   all five, an archived project 409 on the writes. Activity `data` free of sensitive text (comment bodies, descriptions, block
   reasons).
c. **Transactionality.** A handler exception leaves no aggregate change and no orphan file (read the dispatcher + EfUnitOfWork + the
   upload compensation; reason about it, and if feasible prove it with a unit-level argument or an existing test; you may NOT change
   code). Activity entries exist for every write path: grep every `Raise(` in Domain.Contracts against the handler list and the API
   E2E. Ordering newest first, tie-break by id.
d. **UI.** Look at `docs/orchestration/attachments-activity/screens/*.png` against `docs/design/figma/*.png` (Figma MCP: try it; if
   only `authenticate` is exposed, record NOT RUN as C1) and the design-system docs; keyboard walk of the link dialog (open, search,
   arrows, Enter, type select, Add, Escape, focus return) and of upload (button, file input, drop zone) with Playwright scripts
   OUTSIDE the repo or `npx playwright test` with a temporary spec you delete afterwards; live-region messages; reduced motion;
   raw-colour / arbitrary-value grep over `web/src`.
e. **Docs vs code.** activity.md table vs handlers vs `web/src/lib/activity.ts`; messaging.md, task-status.md, overview.md,
   running-locally.md, coverage.md (43/64), schema.md, conventions error table vs `TaskErrors`.

Also look for SQL-only failures like M15: run each of the five operations and GetTask / GetBoard / ListTaskActivity with links,
attachments and many entries through the real stack (pagination with `limit` and `cursor` over activity too).

## Output

`review1.md`: a summary line (counts by severity), the findings table, then the probe log (each request and response status). Commit
it on your branch (caveman-commit skill, no attribution), then `worker_done`.

## Autonomy

Pablo is NOT available: never ask, never use Orca `ask`, never prompt for permission; decide and record. Never push, never force,
never rewrite history, never touch Docker beyond read-only `docker compose exec api ls` / `docker compose logs`, never commit
secrets, never add packages. If a check cannot be done, write NOT RUN with the reason and continue.
