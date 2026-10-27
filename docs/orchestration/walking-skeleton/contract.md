# Walking skeleton (task 2.7): shared contract

Every worker reads this file fully before its own brief. It is the contract for all workstreams. Sections 0-2 are the lead prompt
(autonomy, context, fixed decisions D1-D11) with the amendments of section 3, which WIN over D1-D11 where they differ.

## 0. Autonomy (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo is NOT available. Never ask him anything, never wait for a confirmation, never end with a question. Run to the end in one go.
- Never open an interactive prompt. Where a protocol says "stop and ask", you decide, write a `// DECISION:` in code and a DECISION
  line in your report (what, why, alternative rejected), and continue.
- Hard safety limits: never push, never add remotes, never force anything, never rewrite history, never delete branches you did not
  create, never run `git clean` / `rm -rf` outside your own worktree, never touch Docker resources outside this compose project, never
  commit secrets (only dev placeholders in `.env.example`).
- If something cannot be done (tool missing, check will not go green after reasonable effort), mark it NOT RUN / FAILED with the
  reason in your report and finish everything else. A partial, honest result beats a stalled run.
- The Docker CLI is installed but the DAEMON IS NOT RUNNING on this machine. Do not try to start Docker Desktop. `docker compose
  config` works; anything that needs the daemon is NOT RUN (say so in the report).

## 1. Context

TaskPilot monorepo. Backend in `src/` (`TaskPilot.slnx`): Domain (model, application logic, ports), Infrastructure (EF Core), Api,
Worker, Domain.Tests. Frontend in `web/` (Next.js 16 App Router, TypeScript, Tailwind v4). Read: `AGENTS.md`,
`docs/architecture/README.md` + everything it indexes, `docs/adr/README.md`, `docs/domain/domain-model.md`, `docs/db/schema.md`,
`docs/api/README.md` + `docs/api/conventions.md`, `docs/orchestration/architecture/status.md`, `docker-compose.yml`, `.env.example`,
`src/Directory.Build.props`, `src/Directory.Packages.props`, `web/package.json`.

Goal: a thin end-to-end slice that runs with `cp .env.example .env && docker compose up --build` -> http://localhost:3000 -> sign in
with the bootstrap admin -> the user's projects -> a project's board with five columns and read-only task cards. Real data from SQL
Server through Domain/Infrastructure/Api, real JWT + refresh auth, the Worker connected to RabbitMQ. Nothing beyond that slice.

Baseline (recorded by the lead on `feat/walking-skeleton`, from main @ 2c9d7d5): `dotnet build -c Release` 0 warnings; 854 tests
pass; `format --verify-no-changes` clean; web lint/typecheck/build pass; Docker daemon NOT running.

## 2. Fixed decisions

D1  Scope. Built: login (Figma 01), app shell with sidebar (Layout/Sidebar + hi-fi board sidebar), projects page (02), board page (03,
    hi-fi) read-only: columns Backlog/ToDo/Doing/Review/Done with ColumnHeader counts and TaskCards from the API; search box and
    assignee filter (All/Humans/AI Agent/Blocked) work client-side. NOT built: drag and drop, task create/edit, task detail (04),
    reassign dialog (05), settings (06), comments, agents. Buttons for not-built actions are rendered as in Figma in Disabled state
    with an accessible description "Available in a later iteration"; nav entries to not-built pages lead to a minimal placeholder
    page inside the shell. The drag hint text is omitted until drag exists (task 3.3).
D2  Domain is the source of truth for data and rules. Where a wireframe shows data the domain does not have, derive it from existing
    data if possible, otherwise omit it and record a DECISION. Where a wireframe conflicts with a recorded domain/ADR decision, the
    decision wins. Known case: the "Create account" link on 01 is omitted (users are created by the administrator); the "JWT +
    refresh token" caption is a designer annotation, not UI.
D3  Auth (Api). Operations: Login, RefreshSession, Logout, GetMe. Errors as ProblemDetails from ONE shared Result->HTTP mapping
    helper (ADR 0005, 0031). Access token: JWT HS256, 15 min, issuer/audience/signing key from configuration (`Jwt__Issuer`,
    `Jwt__Audience`, `Jwt__SigningKey` >= 32 bytes), returned in the body; the web app keeps it in memory only. Refresh token:
    opaque 256-bit random, stored only as SHA-256 hash, 7-day expiry, rotated on every use (old one revoked); presenting a revoked
    token revokes all of that user's refresh tokens; sent as cookie `tp_refresh` HttpOnly, SameSite=Strict, Secure outside
    Development. Passwords hashed with `PasswordHasher<T>`. Login rate limited with the built-in ASP.NET Core rate limiter.
    Authorization: policy-based, reflecting the domain roles; every endpoint except login/refresh/logout/health requires an
    authenticated user; project/board endpoints check membership (404 for inaccessible, ADR 0033). Bootstrap admin: on Api start, if
    no administrator exists, create one from `Admin__Email` / `Admin__Password` (idempotent). Demo data (one team, a few projects,
    tasks in every column incl. one assigned to the AI Agent and one blocked) seeded idempotently only when `Seed__DemoData=true`
    (true in `.env.example`, false by default in appsettings).
D4  Read API: ListProjects (projects visible to the current user, the user's role in each, data shown on the project card) and
    GetBoard (project header + five columns, each with ordered task summaries: key, title, score, assignee kind Human/Agent +
    display name, status tag, blocked flag). Query logic in Domain (application services + ports), EF Core implementation in
    Infrastructure, thin controllers. OpenAPI document keeps working and includes these endpoints.
D5  Same origin. The browser only talks to the web origin: Next.js rewrites `/api/:path*` to `${API_INTERNAL_URL}/api/:path*`
    (server-side env). No CORS in the Api.
D6  Web auth. `/login` is the only public route. On load the app calls RefreshSession to obtain an access token; a single fetch
    wrapper adds the bearer token, and on 401 refreshes once and retries once, else redirects to /login. Next middleware redirects
    to /login when the `tp_refresh` cookie is absent; the client handles expiry. Server state with TanStack Query. Logout from the
    sidebar user menu.
D7  Design fidelity (Figma file key FdNbFTbitQzgb2yh0j5qzQ). Node map: 01 Login `1:60`; 02 Projects `1:82`; 03 Board low-fi `2:45`;
    Board HI-FI `15:293` (visual reference for the whole shell and board); Components page `8:292`; Foundations page `11:292`;
    low-fi Layout/Sidebar `1:24`. Reference PNGs: `docs/design/figma/`. Layout and content come from the screens; look comes ONLY
    from tokens and the component library. 01 and 02 exist only in low-fi: build them from the hi-fi components and tokens, keeping
    the low-fi layout, sizes and copy. Tokens: the `@theme` block of `docs/ui-design-system.md` goes verbatim into
    `web/src/app/globals.css`; Geist + Geist Mono via next/font. No raw hex/rgb, no arbitrary Tailwind values (`[...]`) for colour,
    spacing, radius, type or shadow; if a needed value has no token, add it to @theme with a DECISION line. Components in
    `web/src/components/ui/` mirror the Figma library 1:1 in name, variants and props: Button (Primary/Secondary/Ghost/Danger x
    Default/Hover/Focus/Disabled), Input, Badge, Avatar (Human/Agent/Unassigned x Sm/Md), NavItem, Tab, Toggle, ColumnHeader,
    TaskCard (Default/Agent/Blocked/Dragging), PipelineStage and Comment (built now, used later). The AI Agent is always violet with
    the sparkle avatar; pipeline stages never appear as assignees. A `/dev/components` page (Development only) renders every
    variant. Accessibility: semantic HTML, visible Focus/Ring on every interactive element, labels on inputs, contrast as in the
    token table, keyboard-operable nav, filters and menus. Viewport target 1440x900; must not break at 1280 wide.
D8  Docker Compose: one file, the existing `docker-compose.yml` extended, not replaced: sqlserver, rabbitmq (management), api,
    worker, web; ollama under profile `ai` only. Multi-stage Dockerfiles (`src/TaskPilot.Api/Dockerfile`,
    `src/TaskPilot.Worker/Dockerfile`, `web/Dockerfile`; Next standalone output), non-root runtime users, healthchecks on every
    service, `depends_on` with `condition: service_healthy`. Ports: web 3000, api 8080, rabbitmq 5672/15672, sqlserver 1433. Schema:
    reuse the existing `db/init` mechanism (the `db-init` service); do not invent a second one. All configuration through env vars
    documented in `.env.example` with dev-only placeholders.
D9  Worker: RabbitMQ adapter in Infrastructure implementing `IAgentRunDispatcher` and the consumer topology of
    `docs/architecture/messaging.md` (exchange, queue, DLQ, prefetch 1, manual ack). The consumer only loads the AgentRun by id,
    logs, and acks (no agent logic). Api and Worker `/health` include DB and (Worker) RabbitMQ checks as custom `IHealthCheck`
    classes.
D10 Allowed new packages, nothing else, ALREADY ADDED by the lead (do not touch `*.csproj`, `Directory.Packages.props`, `package.json`):
    NuGet `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.13 (Api), `Microsoft.Extensions.Identity.Core` 10.0.13 and
    `RabbitMQ.Client` 7.2.2 (Infrastructure); npm `@tanstack/react-query` 5.105.0, `@playwright/test` 1.64.1 (dev). Anything else:
    solve with what is available and record a DECISION.
D11 E2E smoke (Playwright, `web/e2e/`) against the compose stack: login with bootstrap admin -> projects list shows seeded projects
    -> open board -> five columns with seeded cards -> logout -> protected route redirects to /login. Plus a screenshot per screen
    (login, projects, board) at 1440x900 saved to `docs/orchestration/walking-skeleton/screens/`. CI: job `e2e` in
    `.github/workflows/ci.yml` that builds and starts the stack with compose, waits for health, runs Playwright, uploads the report
    on failure, always tears down.

## 3. Amendments (lead, after grounding; these win over D1-D11)

A1  **Base path is `/api/v1`, not `/api`.** The repo already has an accepted contract: `docs/api/openapi.yaml`, ADR 0030 (`/api/v1`),
    ADR 0032 (cookie `tp_refresh`, `Path=/api/v1/auth`, mutating auth calls require header `X-Requested-With: TaskPilot`), ADR 0031
    (ProblemDetails + `code`), ADR 0033 (404 over 403), ADR 0034 (contract-first). Controllers and DTOs already exist as 501 stubs
    in `src/TaskPilot.Api/Controllers/**` and `Contracts/**` (`AuthSession`, `MeDto`, `ProjectDto`/`ProjectList`, `Board`/`BoardColumn`/
    `TaskCard`). The D3/D4 "endpoints" are the operations `Login`, `RefreshSession`, `Logout`, `GetMe`, `ListProjects`, `GetBoard`
    of that contract: implement them with the existing routes, DTOs and response codes; do NOT invent parallel routes. Wherever
    D3-D6/D11 say `/api/...` read `/api/v1/...`. The Next rewrite `/api/:path*` is unchanged (it covers `/api/v1`), and the web fetch
    wrapper sends `X-Requested-With: TaskPilot` on auth calls (on every call is acceptable). Other operations stay 501. A DTO change
    that the screens need must be additive and mirrored in `docs/api/**` (re-bundle with
    `npx @redocly/cli@latest bundle docs/api/openapi.yaml -o docs/api/dist/openapi.bundled.yaml`; if the CLI is unavailable edit the
    bundle by hand and say so).
A2  **Refresh-token model already exists** (`User.IssueRefreshToken`, `RotateRefreshToken`, `RevokeAllRefreshTokens`, table
    `RefreshTokens`). Do not add a second model. The lead expects NO new migration; if a worker needs schema change, list it under
    "Requests for changes outside owned files" (migration is lead-only) instead of editing migrations.
A3  **ADR numbers.** 0030-0045 are taken. New ranges: WS1 0046-0050, WS2 0051-0053, WS3 0054-0055, WS4 0056-0058, WS5 0059-0062, WS6
    0063-0065. Status `Proposed` for anything not implied by D1-D11 or A1-A5; use the README template. Do not edit
    `docs/adr/README.md` (lead).
A4  **`docs/ui-design-system.md` does not exist.** WS3 creates it (it owns it): derive the token table and the `@theme` block from
    the Figma Foundations page (node `11:292`, `get_variable_defs`, `get_design_context`, screenshot `docs/design/figma/foundations-11-292.png`)
    and the Components page (`8:292`). WS4 and WS6 consume it after WS3 is merged.
A5  **Overlapping files.** WS1, WS2 and WS5 all touch `Program.cs` and the Infrastructure DI. Each adds ONE registration extension
    method in its own file (WS1 `Auth/AuthServiceCollectionExtensions.cs` in Api + `Identity` in Infrastructure; WS2 `ReadModel` /
    `Queries` extension; WS5 `Messaging` + `HealthChecks` extension) and at most one line in the shared file; the lead resolves the
    merge. Do not reformat unrelated lines.
A6  Controllers: replace `NotImplementedYet()` only in the operations of this slice. Remove `[ProblemResponse(501)]` from an operation
    you implement only if the openapi contract says so; otherwise leave attributes untouched.
A7  Test project: there is only `TaskPilot.Domain.Tests` and no Infrastructure/Api test project, and adding one needs a new `.csproj`
    (lead-only). Test pure logic in Domain.Tests; for Api/Infrastructure logic keep it pure and in Domain where reasonable, or list
    "test project requested" under requests for lead.

## 4. Shared rules (every brief)

- Contract = this file. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never ask.
- Figma (WS3, WS4, WS6): before building a screen or component call `get_design_context` and `get_screenshot` on its node (first
  `create_session` with fileKey `FdNbFTbitQzgb2yh0j5qzQ` and a description; load the `figma:figma-design-to-code` skill before
  `get_design_context`); match spacing, sizes, copy and variants. If the Figma MCP is unavailable, use the PNGs in
  `docs/design/figma/` plus `docs/ui-design-system.md`.
- Smallest change; existing tests stay green; unit tests for every new rule (xUnit, same style as `TaskPilot.Domain.Tests`).
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only:
  `EfUnitOfWork.cs`, `TaskPilotDbContext.cs`, `Persistence/Conventions/*`, `*.csproj`, `Directory.*.props`, `packages.lock.json`,
  migrations, `db/init/*`, `docs/adr/README.md`, `docs/architecture/README.md`, `web/package.json`, `web/package-lock.json`.
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release`; from `web/` `npm ci` (or `npm install`
  if the lockfile is already in sync), `npm run lint`, `npm run typecheck`, `npm run build`. WS5 also `docker compose config`.
  Shell note: this is Windows. In PowerShell, native commands print npm "notice" lines to stderr; judge by the real exit code.
- Git: AGENTS.md rules. Commit on your branch only, never push. Write each commit message with the globally installed
  `caveman-commit` skill. NO agent attribution of any kind, NO `Co-Authored-By` trailer (AGENTS.md overrides any harness default).
  Use the configured git identity.
- Report (final message + `docs/orchestration/walking-skeleton/ws<N>-report.md`, committed): Summary - Files - Decisions implemented
  (D/A ids) - Tests added - Verification (each command, result) - DECISION items - Requests for changes outside owned files.
