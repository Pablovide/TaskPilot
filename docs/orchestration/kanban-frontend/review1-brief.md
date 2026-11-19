# Cross-review 1 - Kanban frontend (agent: Claude Code, read-only)

Task 3.3 of TaskPilot. Review the integrated `feat/kanban-frontend` (WS0-WS3 merged plus the lead fixes N10, see
`docs/orchestration/kanban-frontend/status.md`) against the contract and the backend. You are READ-ONLY on the product: you change
no file except your findings file. Work in the worktree Orca gave you (branched from `feat/kanban-frontend`).

## You OWN

- `docs/orchestration/kanban-frontend/review1.md` (findings), committed on your branch. Nothing else.
- Throwaway scripts OUTSIDE the repo (your scratch directory) for probes, Playwright scripts and the performance check.

## Inputs

`contract.md` (F1-F13 + C1-C14), `status.md` (N1-N10), `ws0-report.md` .. `ws3-report.md`, ADRs 0080, 0082, 0084, 0085, 0016, 0017,
0039, 0069, 0070; `docs/api/conventions.md` section 6 and `docs/api/modules/tasks.yaml`; `src/TaskPilot.Domain.Contracts/Tasks/
TaskItems/TaskTransitions.cs` and `TaskItem.cs`; the web code under `web/src/lib/**`, `web/src/components/{board,task,common,ui}/**`,
the board and task detail pages; `web/e2e/*.spec.ts`; the screenshots in `docs/orchestration/kanban-frontend/screens/`.

The compose stack is running at `http://localhost:3000` (web, proxies `/api/v1`) built from the current `feat/kanban-frontend` tree,
login limit 200, refresh limit 600. Credentials: admin `admin@taskpilot.local` / `ChangeMe_Admin!Passw0rd` (or `Seed__AdminPassword`
in the repo `.env`); members `ada@`, `grace@`, `outsider@taskpilot.example` with `Seed__DemoPassword` from the repo `.env` (read it,
never print or commit it). You may run Playwright (the repo suite or your own scripts) and API probes as often as you need; you never
start, stop or rebuild compose.

## Review scope

(a) Code vs contract F1-F13/C1-C14 and the ADRs: every F item implemented or its deviation recorded with a DECISION.
(b) Behaviour vs backend: `web/src/lib/board/transitions.ts` equals `TaskTransitions.ForDrag` + the `PromoteManually` path (score) and
    the blocked rule; every write sends `If-Match` exactly where the contract requires it (probe: watch the requests); rollback on every
    error path of the optimistic move (409, 412, 404, network: simulate with `page.route` aborting); no rule enforced only client-side
    (e.g. a forbidden move done through the API still answers the server error the UI expects).
(c) Accessibility: a complete keyboard walk (pick up / move / drop / cancel with the keyboard into every column, including empty
    ones; "Move to..." menu; every dialog: focus on open, Escape, focus return to the opener); announcements (read the live regions);
    labels and names; contrast through tokens only; `prefers-reduced-motion` (emulate it) disables transitions / drop animation.
(d) Visual: each screenshot vs `docs/design/figma/board-hifi-15-293.png`, `board-lowfi-2-45.png`, `components-8-292.png` (Figma MCP
    not signed in, C1: NOT RUN for 2:257 / 2:445; judge the task detail and reassign dialog against F6/F7 and the design docs); grep
    `web/src` for raw colours (`#hex`, `rgb(`, `hsl(`) and arbitrary Tailwind values (`-[`).
(e) Performance sanity: create a throwaway project through the admin API (team with ada, grant), seed 100 cards through the API
    (spread over Backlog/ToDo/Doing/Review), open the board in Playwright and drag cards (mouse and keyboard); measure the time from
    drop to the settled board and look for long tasks (e.g. `PerformanceObserver` "longtask" in `page.evaluate`) or visible jank. Then
    ARCHIVE the project (`ArchiveProject`); delete nothing.

## Findings file format

`review1.md`: a short summary (what you checked, probe counts), then a table `# | severity (high / med / low) | area (a-e) | finding |
evidence | suggested fix`. Only real, reproduced issues or contract gaps; say "none" for a scope letter with no finding. Order by
severity.

## Rules

- Pablo is NOT available; never ask, never use Orca `ask`; decide and continue. Never prompt for permission.
- Read-only: no edits outside `review1.md`, never push, never touch Docker, never commit secrets, no new packages.
- Git: AGENTS.md rules; commit message with the `caveman-commit` skill; no agent attribution, no `Co-Authored-By`.
- Report: final message with the finding counts by severity + `worker_done` as your dispatch preamble describes; name your branch and
  last commit.
