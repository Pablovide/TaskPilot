# TD-B: task detail page (agent: Claude Code with Figma MCP)

Read `docs/orchestration/task-detail/contract.md` first. Branch `feat/task-detail-b` from `feat/task-detail`.
You own: `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/**`, `web/src/lib/api/**` additions (types + client functions
`getTask`, `listComments`, `listTaskActivity` and TanStack Query hooks), a link from board cards to the page (change
`web/src/components/ui/TaskCard.tsx` minimally so a card is a real `<a>`/`next/link` with the visible focus ring, and update
`web/src/app/(app)/projects/[projectId]/page.tsx`; filters/search must keep working; no nested interactive elements), e2e in
`web/e2e/` (extend the smoke spec: open a board, click a card, assert key/title/description/comments heading, back link returns to
the board; use role/label locators), ADR 0068 (task detail page; Proposed), report `docs/orchestration/task-detail/ws-b-report.md`.
Do not touch `src/` backend code. The API is built in parallel (TD-A); code against the DTO contract in contract.md and add the new
fields to `web/src/lib/api/types.ts` exactly as named there. Until the API merges you can test against a throwaway local mock
(not committed). Build must pass without a running API.
Acceptance: from `web/` `npm run lint`, `npm run typecheck`, `npm run build`; `npx playwright test --list` shows the specs; grep guard:
no raw colours / arbitrary Tailwind values in `web/src`. Self-check screenshot at 1440x900 vs Figma node 2:257 if a browser works.
Commit with the caveman-commit skill, no agent attribution, no Co-Authored-By, never push. Never ask the user; DECISION lines in
the report. Then worker_done.
