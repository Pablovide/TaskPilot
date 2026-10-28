# WS4 - App shell and screens (agent: Claude Code with Figma MCP)

Branch `feat/walking-skeleton-ws4` from `feat/walking-skeleton` AFTER the lead has merged WS3 into it (the lead tells you the base
in the dispatch; you consume `web/src/components/ui/**` and `docs/ui-design-system.md`). First read
`docs/orchestration/walking-skeleton/contract.md` fully (autonomy, D1-D11, A1-A7, shared rules, especially D1, D5, D6, D7, A1).

## You OWN (exclusive)

`web/src/app/**` except `globals.css` and `dev/**`, `web/src/lib/**` (api client, auth, query), `web/src/middleware.ts` (Next 16:
if the framework renamed it, e.g. `proxy.ts`, use the name the installed Next version expects; check `node_modules/next` docs and
record a DECISION), the rewrites in `web/next.config.ts` (+ `output: "standalone"`: coordinate: WS5 needs it, you add it), the keys
of `web/.env.example` (create it: `API_INTERNAL_URL=http://localhost:8080`), ADRs 0056-0058 (suggested: in-memory access token with
cookie refresh; fetch wrapper and single-flight refresh; client-side board filtering), `docs/orchestration/walking-skeleton/ws4-report.md`.
You must NOT edit `components/ui/**` (request changes from the lead) nor `web/package.json`.

## Work

1. API layer `web/src/lib/api/`: typed client over the contract (`docs/api/openapi.yaml` / `dist/openapi.bundled.yaml`): hand-write
   the few types you need (AuthSession, Me, Project list item, Board, TaskCard) mirroring the DTOs in `src/TaskPilot.Api/Contracts`.
   One fetch wrapper: base `/api/v1`, bearer from the in-memory token store, `X-Requested-With: TaskPilot`, `credentials: "same-origin"`,
   ProblemDetails parsing to a typed `ApiError { status, code, title }`, 401 -> single-flight RefreshSession once -> retry once ->
   else clear token and redirect to `/login`. Never put a token in localStorage/sessionStorage/cookies readable by JS.
2. Auth `web/src/lib/auth/`: `AuthProvider` (client) that on mount calls RefreshSession to bootstrap, exposes `user`, `login`,
   `logout`, status; TanStack Query provider with sane defaults in `web/src/lib/query/`.
3. Route protection: middleware redirects to `/login` when the `tp_refresh` cookie is absent (matcher excludes `/login`, `_next`,
   static assets, `/api`); `/login` with a cookie present may redirect to `/projects`. `/` redirects to `/projects`.
4. Screens (get_design_context + screenshot per node first; low-fi 01/02 built from hi-fi components, D7):
   - `/login` (01, `1:60`): form with labelled email + password Inputs, primary Button, error state from ProblemDetails (generic
     message for 401), no "Create account" link (D2), keyboard submit, focus management.
   - Shell layout (route group `(app)`): sidebar per hi-fi `15:293` / low-fi `1:24`: brand, NavItems (Projects active; entries for
     not-built pages link to a minimal placeholder page in the shell), user menu with Logout (keyboard operable menu).
   - `/projects` (02, `1:82`): project cards from ListProjects, loading/empty/error states; the "new project" button rendered
     Disabled with accessible description "Available in a later iteration" (D1).
   - `/projects/[projectId]` (03 hi-fi, `15:293`): header (name, key), search Input and assignee filter Tabs (All / Humans / AI Agent
     / Blocked) filtering client-side, five columns with `ColumnHeader` counts (counts reflect the filter or total as in the Figma;
     DECISION if unclear) and `TaskCard`s; read-only (no drag hint, no create/edit). 404 from the API -> not-found state.
   - Placeholder pages for the other nav entries ("Available in a later iteration").
5. A11y: landmarks (`nav`, `main`), labels, `aria-current`, visible focus ring, filters as real tabs/radio semantics with arrow keys,
   menu with Escape/arrow keys. Viewport 1440x900, no break at 1280.
6. Until WS1/WS2 are merged you can develop against the contract with a throwaway local mock (NOT committed). Build must pass
   without a running API (no data fetching at build time; pages are client-fetched).
7. Grep guard as in WS3 (no raw colours / arbitrary values in `web/src`); put the result in the report.

## Acceptance

`npm run lint`, `npm run typecheck`, `npm run build` pass. Self-check screenshots (Playwright via `@playwright/test`, browsers
available permitting) at 1440x900 of the three screens compared by eye to `docs/design/figma/*.png`; findings and fixes in the report.
