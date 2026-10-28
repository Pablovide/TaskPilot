# TD-B report: task detail page (web)

Branch `feat/task-detail-b`. Backend untouched.

## Delivered

- `web/src/lib/api/types.ts`: `Task`, `TaskLink`, `Reassignment`, `Comment`, `ActivityEntry`, `CursorPage` with the additive display-name fields named exactly as in contract.md.
- `web/src/lib/api/client.ts`: `getTask`, `listComments`, `listTaskActivity` (cursor-following); `web/src/lib/api/tasks.ts`: `useTask`, `useTaskComments`, `useTaskActivity`.
- `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx`: header (key, title, status badge), blocked banner, description, meta panel (reporter, assignee with Human/Agent avatar, score, branch, reported/updated/resolved), links, reassignment history, comments (`Comment` component, agent violet), activity timeline, back link, loading / error with retry / 404 states, disabled not-built actions described by "Available in a later iteration".
- `TaskCard` takes an optional `href`; the board passes it. Filters and search are unchanged.
- e2e: new smoke test (open card, assert title/description/comments/activity headings, back link).
- ADR 0068 (Proposed) and its index line.

## Verification

From `web/`: `npm run lint`, `npm run typecheck`, `npm run build` pass; `npx playwright test --list` shows 5 tests; grep guard for raw colours and arbitrary Tailwind values in `web/src` is clean.
Not run: the e2e test itself and the 1440x900 screenshot comparison (no API or browser stack was started, per the brief). The page was therefore not exercised against the real API.

## DECISIONs

- DECISION: the Figma frame (2:257) is a wireframe with an agent-run panel, task memory, tabs and attachment list; these have no API in this iteration, so they are not built. Comments and activity are stacked sections instead of tabs, so both are reachable and testable.
- DECISION: Comments and activity load every page (limit 200, follow `nextCursor`) instead of paging in the UI.
- DECISION: the whole card is clickable through a stretched `::after` on the title link, keeping one interactive element per card.
- DECISION: dates render in UTC (`en-GB`), deterministic across machines.
- DECISION: reassignment history actors are labelled "AI Agent" / "Teammate"; linked tasks show the first 8 characters of the target id. Both need API follow-ups (names, target key and title).
- DECISION: status tones: Backlog/ToDo neutral, Doing brand, Review warning, Done success.
- DECISION: `docs/api/**` DTO mirroring and the bundle are left to TD-A (backend workstream); only the web types were added here.
