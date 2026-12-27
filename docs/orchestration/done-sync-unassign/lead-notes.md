# Lead notes (phases 1-2)

## Stack and suite

- `docker compose -f docker-compose.yml -f docker-compose.e2e.yml up --build -d --wait`, from the lead's checkout, with
  `POSTGRES_PASSWORD=<any local value>`, `RateLimiting__Login__PermitLimit=200`, `RateLimiting__Refresh__PermitLimit=600` in the shell.
  Playwright needs `E2E_MEMBER_PASSWORD` (= `Seed__DemoPassword` of `.env`).
- The suite can run as three independent groups in parallel, each with its own `--output` and `PLAYWRIGHT_HTML_OUTPUT_DIR`:
  1. shared state (AI provider, stub, Worker restart, repository sync): `admin-ai-*`, `agent-handover-ui`, `analyst-ui`, `api-ai-*`,
     `api-analyst`, `api-kanban`, `api-pipeline`, `api-repository`, `*-live` of the pipeline and Claude Code, `project-settings`,
     `screens`; never split this one;
  2. `board`, `task-attachments-links`, `task-detail-edit`;
  3. `admin`, `analyst-live`, `analyst-logic`, `api-admin`, `api-attachments-links`, `logic`.
  Then `smoke` alone, after the three groups: its logout ends every session of the administrator (`AuthService.LogoutAsync`) and sends
  UI specs that run beside it to `/login`.
  New specs that sync repositories or use the stub belong to group 1 (`api-done-sync-unassign`, `shell-scroll`). The runs rewrite screenshots of older batches: restore them.

## S5 reproduction (base code, `main` @ be59d00, Chromium)

After expanding every section and scrolling `main` and the document to the bottom:

| Page | Viewport | document scrollHeight / clientHeight / scrollTop | main scrollHeight / clientHeight | sidebar top |
|---|---|---|---|---|
| Task with an expanded proposal diff + 12 comments | 1440x900 | 1274 / 900 / **374** | 2758 / 900 | **-374** |
| same | 1280x800 | 1274 / 800 / **474** | 2778 / 800 | **-474** |
| Task with 40 comments, no diff | both | no document scroll | 9028 / 900 | 0 |
| Board (25 cards in Backlog), settings, admin | both | no document scroll | - | 0 |

Cause: the shell is one viewport tall and `main` is `overflow-auto`, but `main` is not positioned. The diff viewer renders an `sr-only` span
(`position: absolute`) in a table cell of each changed line. Its containing block is the initial containing block, so `main` does not clip it,
and it extends the document. The measured escaping elements were exactly four `SPAN.sr-only < TD` in "Change proposal". Setting
`position: relative` on `main` brought the document back to one viewport in both sizes.

Every other absolutely positioned element without a positioned ancestor has the same latent defect (`sr-only` status regions in
RefinementSection, AgentRunPanel, AssigneeControl, RepositorySection; tables in admin). So fix the containing block in the shell, not the
diff viewer, and check the sidebar the same way. The spec needs a task with a real diff: comments alone do not fail before the fix.

## Baseline Playwright (`main` @ be59d00)

Group 3: 186 passed, 1 skipped. Group 2: 27 passed, 2 failed (`board.spec.ts` "reordering inside a column persists after a reload" and
"keyboard drag into an empty column"), both 3/3 green when repeated with less load: drag timing suffers when three groups run at once.
Rerun a failed drag test alone before calling it a defect. Group 1: 110 passed, 30 skipped, 1 failed (`agent-handover-ui` "a successful run shows the proposal and its diff", already recorded as flaky by the PostgreSQL batch).
