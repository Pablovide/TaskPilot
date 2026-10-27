# WS4 report - app shell and screens

## Summary
Built the web app slice: typed API client, in-memory-token auth with single-flight refresh, TanStack Query provider, proxy route
protection, `/login`, the `(app)` shell (sidebar, keyboard user menu with Log out), `/projects`, `/projects/[projectId]` board
(client-side search + assignee tabs), and placeholder pages. Checked in a browser against a throwaway mock API (not committed).

## Files
`web/next.config.ts` (standalone, rewrites, `/` redirect), `web/.env.example`, `web/src/proxy.ts`, `web/src/lib/{api,auth,query}/**`,
`web/src/app/layout.tsx` (providers), `web/src/app/login`, `web/src/app/(app)/{layout,projects,projects/[projectId],settings,admin}`,
`web/src/components/shell/**`, removed `web/src/app/page.tsx`, ADRs 0056-0058, `ws4-screens/*.png`.

## Decisions implemented
D1, D2 (no "Create account", no JWT caption), D5, D6, D7, A1 (`/api/v1`, `X-Requested-With`).

## Tests added
None (no web test runner in `package.json`, which I may not edit). Behaviour covered by the manual Playwright run below.

## Verification
- `npm ci`: pass. `npm run lint`: pass . `npm run typecheck`: pass. `npm run build`: pass (first attempt printed a
  Next security-advisory stop notice; retry built fine; I did not upgrade Next, package.json is not mine).
- Browser run (Chromium 1228, 1440x900, mock API on :8080, `next start`): unauthenticated `/projects` -> `/login`; Enter submits;
  projects list; board with 5 columns; "AI Agent" tab 3 cards, ArrowRight -> "Blocked" 1 card; no horizontal scroll at 1280; Escape
  closes menu; Log out -> `/login`; protected route redirects again. Only console error: the expected 401 of the first refresh.
- Screenshots: `docs/orchestration/walking-skeleton/ws4-screens/` (login, projects, board, board-1280, menu). Compared by eye with
  `docs/design/figma/*`: layout, sidebar, columns, cards, blocked/agent looks match. Differences: no team switcher, no Add task, no
  drag hint (by decision); page title is 28px (`heading-xl`) vs 24px in Figma; search box is 320px (Input default) vs 280px.
- Grep guard over `web/src` (excluding `app/dev`): no hex/rgb, no arbitrary `[...]` utilities.
- Figma MCP get_design_context works with explicit fileKey + nodeId (board 15:293 read).
- Not run: against the real Api/compose (WS1/WS2 not merged, Docker daemon down).

## DECISION items
1. `proxy.ts` instead of `middleware.ts` (Next 16 rename), in `src/`.
2. Team switcher omitted: API has no teams read model. Breadcrumb is `TaskPilot / <project>`.
3. Project card: the API has no repo URL or "with AI" count; shows key, "Repository linked/No repository linked", "N open · M members".
   Relies on WS2's additive `role`, `memberCount`, `openTaskCount`, `assigneeDisplayName`, `projectName/Key` (read from WS2's uncommitted
   worktree); fields are optional in the client so it degrades.
4. Column counts follow the filter (ADR 0058). Status tag derived (Blocked / Done).
5. Nav entries without pages: Project settings and Admin · AI provider (admins only) go to placeholders.
6. Title 28px and search width 320px because no matching tokens/props exist.
7. 401 redirect uses `window.location.href` (full reload resets state) with a scoped eslint-disable.

## Requests for changes outside owned files
- `Input` fixes its width to `w-80`, `className` cannot override it reliably (no tailwind-merge); ask for a width prop if 280px matters.
- Add a `heading-2xl`/24px token if the 24px page title is wanted.
- Lead: WS2 must keep the optional fields named as above, or tell me to rename.
