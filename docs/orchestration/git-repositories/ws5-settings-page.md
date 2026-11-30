# WS5 - Project settings page, screen 06 (agent: Claude Code)

Task 3.5b of TaskPilot ("Git repository access: link a repository per project, read-only clone, bounded repository context for agents"). A member or administrator links one Git repository to a project from the project settings page; the Worker keeps a read-only local clone up to date; agents (3.6/3.7) ask `IRepositoryContextProvider` for a bounded context; nothing ever writes to the remote. Work in the worktree Orca gave you (branched from `feat/git-repositories`).

ADR: 0111 (C1). Read `ws0-report.md` and the updated `docs/api/modules/projects.yaml` first: you build against the contract, the
backend may not be merged into your base yet (you are rebased before integration).

## You OWN (exclusive)

- `web/src/app/(app)/projects/[projectId]/settings/**`, `web/src/components/settings/**`, the repository/members API additions in
  `web/src/lib/api/**` (new files preferred; minimal edits to `types.ts` / `client.ts`), the Sidebar "Project settings" entry in
  `web/src/components/shell/Sidebar.tsx`, the board header "Settings" button (enable it, link to the page), the
  `web/src/app/(app)/settings/page.tsx` placeholder (redirect to /projects), the 3.3 reassign dialog's branch field datalist (G6,
  suggestion only), `docs/design/components.md` rows, ADR 0111, `docs/orchestration/git-repositories/ws5-report.md`.

NOT yours: backend, `docs/api/**`, `web/package.json` (no new package), `globals.css` @theme, e2e specs (WS6).

## Work

1. **Figma (G11).** File `FdNbFTbitQzgb2yh0j5qzQ`: screen 06 Project settings `2:485`, components `8:292`, board hi-fi `15:293`.
   Load the `figma:figma-design-to-code` skill and use the Figma MCP (`get_design_context` / `get_screenshot`). If the MCP is not
   signed in or fails, record NOT RUN and follow `docs/design/**` and the existing screens (admin AI provider tab, board).
2. **Route + navigation (G11).** As G11. The Sidebar entry is hidden when no project is selected.
3. **Repository section (G11).** Empty state with the Link form (URL, default branch, optional token: password input with a
   show/hide toggle, note "Stored encrypted, never shown again"). Linked state: URL, default branch, "Token stored" badge, sync
   status badge with the sanitized message on Failed, last synced relative time, short head sha, size, branch list, actions Sync
   now / Edit (same form; empty token keeps it; "Remove token" checkbox clears it) / Unlink with a confirmation dialog. Poll
   GetProjectRepository every 3 s (TanStack Query `refetchInterval` as a function of the status) while Queued/Syncing, stop on a
   terminal status and on unmount. Client-side URL pre-check (https only, shows the host) with the server's 400 shown on the field.
   429 on Sync: a clear message. Live region (`role="status"`) announcing sync status changes.
4. **Members and access (G11).** Read-only teams with access (ListProjectAccess) and members (ListProjectMembers) with Avatars; for
   administrators a "Manage in Admin" link to the Admin Projects tab. AI section: not built; at most a one-line pointer to Admin
   for administrators (DECISION, record).
5. **Rules.** Design tokens only, no raw colours, no arbitrary Tailwind values; a11y as 2.7 D7 (labels, focus order, focus on the
   first invalid field, `aria-disabled` while pending as in the 3.5a admin tab); reuse the existing primitives (Button, dialog,
   Badge, Avatar, form fields); follow the 3.5a `AiProviderTab` patterns for form state and validation.
6. **Verification.** lint, typecheck, build, raw-colour/arbitrary-value grep 0 in touched files. If the integrated backend is not in
   your base you cannot click through the real API: say so; WS6 covers it end to end.

## Lead notes after WS0 (win over the file lists above)

- `web/src/lib/api/types.ts` needs the new `RepositoryLink` fields (`syncStatus`, `lastSyncError`, `headCommit`,
  `repositorySizeBytes`, `hasCredentials`) and the branch type: you own those additions. Update request: omit `credentials` to keep
  the token, send `null` to clear it (projects.yaml).

## Read first (in this order)

1. `docs/orchestration/git-repositories/contract.md`: G1-G13 (fixed, do not revisit) and the lead amendments C1-C14 (they win where
   they narrow a G item). It is your contract.
2. `AGENTS.md`; `docs/architecture/README.md` and what it indexes that your work touches (messaging.md, ai-layer.md, auth.md);
   ADRs 0009, 0023, 0031, 0033, 0039, 0066, 0072-0074, 0078 and 0094-0102 where relevant.
3. The code you change and the code around it, before writing anything.

## Section 0 of the prompt (autonomy; overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the project owner) is NOT available and neither is the lead for questions: never ask anything, never use `ask`, never wait
  for a confirmation, never end with a question. Run your work to the end in one go.
- Wherever a protocol says "stop and ask", you decide, write `// DECISION:` in code (or a DECISION line in docs) plus a line in
  your report (what, why, alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits: never push (to TaskPilot or to any cloned repository), never add remotes to TaskPilot, never force anything,
  never rewrite history, never delete branches you did not create, never run `git clean`/`rm -rf` outside your own worktree and
  the temp folders your tests create, never touch Docker resources that do not belong to this compose project, never commit secrets
  or tokens (tests use public repositories without credentials or fake tokens), never add a package (the only new package of the
  task, LibGit2Sharp 0.32.0, is already referenced by Infrastructure.Impl).
- If something cannot be done (Docker not available, no outbound network, a check that will not go green after reasonable effort),
  mark it NOT RUN / FAILED with the reason in your report and finish everything else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = contract.md. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never
  ask.
- Smallest change; existing tests stay green (unit + the whole Playwright suite with and without profile `ai`).
- Security first: never log or return a token, never shell out to `git`, never execute anything from a cloned repository, never
  follow a redirect to another host, never accept a path from a request into the clone store.
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only:
  EfUnitOfWork.cs, TaskPilotDbContext.cs, Persistence/Conventions/*, *.csproj, Directory.*.props, packages.lock.json, migrations,
  db/init/*, Program.cs and DI files (WS0-WS3 may add their own registrations, the lead reconciles),
  AuthServiceCollectionExtensions, DemoDataSeeder, docs/adr/README.md, docs/architecture/README.md, docs/api/** after WS0 (later
  contract changes are requested; the lead edits, re-bundles and regenerates the fixture), web/package.json + lockfile,
  web/src/app/globals.css @theme, .github/workflows/ci.yml.
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release` (live tests skipped unless their env
  var is set); from `web/` `npm run lint`, `npm run typecheck`, `npm run build` plus the raw-colour / arbitrary-value grep (zero in
  touched files). Extra commands for your workstream are listed below.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill (Conventional Commits). No
  agent attribution of any kind, no `Co-Authored-By` trailer, use the configured identity (never override user.name/user.email).
  Commit on your branch only, never push.
- Report: your final message (worker_done) AND `docs/orchestration/git-repositories/ws<N>-report.md`, committed, with the sections
  Summary - Files - Decisions implemented (G/C ids) - Tests added - Verification (each command, result) - DECISION items - Requests
  for changes outside owned files. Codex workers also state the Codex version and mode they ran with.
