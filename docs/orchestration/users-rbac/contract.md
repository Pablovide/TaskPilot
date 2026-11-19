# Users and RBAC contract (task 3.2)

Section 2 of the lead prompt, verbatim (U1-U12), followed by the lead amendments B1-B12. The amendments win where they differ; each
one is also a DECISION line in `status.md`. Layering since ADR 0066 (Domain.Contracts / Domain.Impl / Infrastructure.Impl / Api), as
in task 3.1 (`docs/orchestration/kanban-backend/contract.md`).

## Section 2: fixed decisions (do not revisit)

U1  Scope (stub -> real), 21 operations.
    Identity: ChangeMyPassword.
    Admin: CreateUser, ListUsers, GetUser, ChangeUserRole, DeactivateUser, ReactivateUser.
    Projects: CreateProject, GetProject, ArchiveProject, UnarchiveProject, ListProjectAccess,
    GrantProjectAccess, RevokeProjectAccess, ListProjectMembers.
    Teams: ListTeams, CreateTeam, GetTeam, AddTeamMember, RemoveTeamMember.
    Stay 501 (owned by task 3.5): GetAiProvider, ConfigureAiProvider, TestAiProvider,
    GetProjectRepository, LinkProjectRepository, UpdateProjectRepository, UnlinkProjectRepository.
    Not built (no domain method; record as Won't): project rename/edit, team rename/delete, user
    hard delete, self-registration (users are created by an administrator, ADR/decision of
    5 Oct 2026). Roles stay single-valued (`Admin` | `Member`); an Admin has every capability and
    sees every project.
U2  Layering: same as 3.1 K2. Application services in Domain.Impl (e.g. Identity/Users/
    UserCommands + UserQueries, Identity/Teams/TeamCommands + TeamQueries, Projects/
    ProjectCommands + extended ProjectQueries; names are the architect's call), Result/Result<T>,
    `now` passed in by the controller from TimeProvider (convention test
    DomainNeverReadsTheSystemClock). Read stores in Infrastructure.Impl/Queries. Thin controllers
    with the shared ToActionResult/ToProblem helpers. No EF and no rule in Api.
U3  RBAC policies (the core of the task).
    - Exactly three authorization levels, mapped 1:1 to the contract's `x-authz`:
      `Anonymous` ([AllowAnonymous]), `Authenticated` (fallback policy, already in place),
      `Administrator` (the existing `AuthPolicies.AdminOnly` policy, applied with
      [Authorize(Policy = ...)] on the action or controller), and `ProjectAccess` (authenticated +
      a resource check in the application service, because it needs the project id).
    - ProjectAccess is checked in ONE place: generalise the 3.1 TaskWriteGuard/visibility rule into
      a project-level access guard in Domain.Impl that task, comment, board, project and team
      services all use (admin -> always; member -> a team of theirs is granted on the project).
      Inaccessible or missing project/team/user -> 404 with the resource's not-found code
      (ADR 0033, never 403 for reads or writes on resources the caller cannot see).
    - A member calling an Administrator operation -> 403 problem+json `Auth.Forbidden` (the caller
      is known; the operation is not a resource lookup). 401 stays as 2.7 implemented it.
    - Authorization parity test (Api.Tests): generate a JSON copy of the contract in phase 1
      (`npx @redocly/cli@latest bundle docs/api/openapi.yaml --ext json -o
      src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`, committed, regenerated whenever the
      contract changes) and assert, by reflection over every controller action matched by
      operationId (route Name), that its effective level equals `x-authz`: Anonymous <->
      AllowAnonymous, Administrator <-> AdminOnly policy, Authenticated/ProjectAccess <-> neither.
      ProjectAccess actions additionally appear in a list of guard-covered operations kept next to
      the guard and asserted by the same test (so a new ProjectAccess action without the guard
      fails CI).
    - Visibility rules for the Authenticated reads: ListProjects unchanged; ListTeams: admin sees
      all teams, a member only the teams they belong to; GetTeam: same rule, otherwise 404;
      ListProjectMembers: users of the teams granted on the project (deduplicated, active and
      inactive flagged), admins are not listed unless they belong to a granted team.
U4  Session and token rules (Pablo's decision: revoke refresh tokens, no per-request DB check).
    - The access token keeps carrying the role claim and lives 15 min. Domain changes:
      User.ChangeRole(newRole, activeAdminCount, now) revokes all refresh tokens when the role
      actually changes; User.ChangePassword(newHash, now) revokes all refresh tokens (closes the
      requested gap "revoke refresh tokens on password change"); Deactivate already revokes.
      Unit tests for each. Refresh already refuses inactive users: keep and test it.
    - ChangeMyPassword: verifies the current password (wrong -> 400 `Identity.InvalidCurrentPassword`
      or the contract's code), applies the password rules of U5, revokes every session including the
      current one, answers 204 and clears the `tp_refresh` cookie; the web then redirects to /login
      with a "Password changed, sign in again" notice.
    - Accepted residual risk, written in a new ADR and in auth.md: a deactivated or demoted user
      keeps the rights of their last access token for up to 15 minutes. Rejected alternative:
      per-request user lookup (Pablo's decision).
    - Mark ADR 0046 and ADR 0056 Accepted (implemented since 2.7 and unchanged here).
U5  User rules. Email unique case-insensitive (`IdentityErrors.EmailTaken`), display name 1-100,
    password 12-128 characters with no composition rules (NIST SP 800-63B style), hashed with the
    existing IPasswordHasher. Role changes and deactivation respect `LastAdmin` (the domain counts
    active admins; the service supplies the count from the repository). An admin cannot deactivate
    or demote themselves if that trips LastAdmin; otherwise self-demotion is allowed (DECISION
    recorded). Reactivate does not restore sessions. ListUsers is cursor-paged as the contract
    says, ordered by display name then id, with optional filters only if the contract defines them.
    GetUser returns the user's teams.
U6  Teams and access rules. Team name unique case-insensitive (TeamNameTaken). AddTeamMember: user
    must exist (404 otherwise); inactive users can be added (DECISION, they still cannot log in);
    MemberAlreadyInTeam -> 409. RemoveTeamMember: MemberNotInTeam -> 404. Grant/Revoke access go
    through Project.GrantAccess/RevokeAccess (team must exist -> 404; duplicate grant/revoke of a
    non-granted team -> the domain's errors). Removing a member or revoking access takes effect on
    the next request (access is evaluated per request from the database by the guard; no token
    involved). An assignee who loses access keeps the assignment (no cascade; DECISION, documented
    as a known limitation in rule-coverage.md).
U7  Project rules. CreateProject: name 1-100, key ^[A-Z]{2,10}$ unique (409), description optional,
    creator is the admin; it starts with no team access. Archive/Unarchive via the domain
    (archived projects stay readable, writes answer Projects.Archived as in 3.1). GetProject
    returns the contract's ProjectDto with access teams and task counts per status if the DTO has
    them (derive, do not invent fields: D2 rule of 2.7). ETags only where the contract declares
    them (projects/teams/users declare none, ADR 0039).
U8  Errors and contract. Every error is problem+json through the shared mapping (ADR 0031) with
    a catalogued domain code, a row in the conventions error table and a unit test (as 3.1 K11).
    Remove `501` from the ProducesResponseType list of every operation implemented here. If an
    operation needs a field or status the contract lacks, change the contract (tasks.yaml rule of
    3.1: runtime and contract must agree), re-bundle, lint 0/0, regenerate the JSON fixture, and
    record the change in an ADR. Update docs/api/coverage.md implementation status (expected
    39/64) and the "Domain changes requested" list (remove what this task closes).
U9  Login hardening (the "login" part of the task).
    - RISK R1 of 3.1: the compose CI job and the local e2e run set
      `RateLimiting__Login__PermitLimit` (or the existing key name) high enough for the suite in
      the e2e environment only; production default unchanged. Plus a Playwright global setup that
      logs in once per seeded user and reuses the storage state/tokens, so the suite stays well
      below the default limit even locally.
    - No other change to the login/refresh/logout flow.
U10 Minimal admin UI (Pablo's decision: no Figma screen exists for it; build from the design
    system only).
    - Route `/admin` (admins only; a member gets the app's 404/forbidden state and the sidebar
      entry stays hidden) with Tab navigation: Users, Teams, Projects, AI provider. The AI provider
      tab is rendered Disabled with the accessible description "Available in a later iteration"
      (task 3.5). Rename the sidebar entry from "Admin · AI provider" to "Admin".
    - Users tab: table (display name, email, role Badge, active/inactive Badge, teams), "New user"
      form (email, display name, initial password, role), per-row actions: change role, deactivate
      / reactivate, with a confirmation step for deactivate and for demoting an admin.
    - Teams tab: list of teams with member count; "New team"; team detail panel with its members,
      add member (pick from active users not in the team), remove member.
    - Projects tab: list of all projects (key, name, archived Badge, granted teams); "New project"
      (name, key, description); archive/unarchive; grant/revoke team access.
    - Change password: an item in the sidebar UserMenu opens a dialog (current, new, confirm new);
      on success sign out and redirect to /login with the notice of U4.
    - The Projects page (02) "New project" button becomes enabled for admins only and opens the
      same create-project form; for members it stays hidden.
    - Look and feel: tokens from docs/ui-design-system.md only (no raw colours, no arbitrary
      Tailwind values), existing ui components (Button, Input, Badge, Avatar, Tab, Toggle, NavItem)
      and the shell's PageHeader. Missing primitives (table, dialog, select, confirmation) are built
      as small components in web/src/components/admin/ (native <dialog>, <table>, <select>) with
      tokens, and listed in docs/design/components.md as "code-only, not in Figma". Layout
      reference for spacing and header: the existing projects and board pages; screen 06 Project
      settings in Figma file FdNbFTbitQzgb2yh0j5qzQ (find its node with get_metadata) if the Figma
      MCP is available, otherwise skip it.
    - Server state with TanStack Query (invalidate the affected lists after every mutation);
      problem+json errors shown inline next to the field (`errors`) or as a form-level message
      (`detail`). Accessibility as 2.7 D7: labels, visible focus, keyboard-operable tabs, dialogs
      and menus, Escape closes dialogs and returns focus.
    - /settings (Project settings, screen 06) stays a placeholder: not in scope.
U11 Tests (no new packages; integration tests against SQL Server remain task 3.8).
    - Domain.Tests: the U4 domain changes and any new rule.
    - Unit tests for every new Domain.Impl service method, success + every error branch (404,
      403, 409, validation, LastAdmin), with hand-written fakes (reuse the 3.1 fakes).
    - Api.Tests: the authorization parity test of U3, the new error mappings, the cookie clearing
      on ChangeMyPassword.
    - API E2E (web/e2e/api-admin.spec.ts, Playwright `request`, compose stack, seeded admin + ada
      + grace + the teamless member of 3.1 L6): admin creates a user -> the user logs in -> member
      calls an admin operation -> 403; admin creates a team, adds the user, creates a project,
      grants the team -> the user sees the project and its board; revoke -> 404 on the board on
      the next request; change role to Admin -> after refresh the new access token has admin
      rights; refresh with a token issued before a role change or a password change -> 401;
      deactivate -> refresh 401, login 401; LastAdmin protection -> 409; ChangeMyPassword wrong
      current -> 400, right -> 204 and the old refresh cookie no longer works; duplicate email,
      team name and project key -> 409. Each test creates its own data with unique names.
    - UI E2E (web/e2e/admin.spec.ts): an admin creates a user, a team, a project and grants access
      through the UI; the member then sees the project; a member cannot open /admin. Screenshots
      at 1440x900 of the three tabs and the change-password dialog to
      docs/orchestration/users-rbac/screens/.
U12 Docs. auth.md gets an "Authorization" section (levels, guard, parity test, 404 vs 403, token
    revocation rules and the residual 15-minute risk); rule-coverage.md rows for U4-U7;
    docs/architecture/overview.md request flow mentions the guard. ADRs for: authorization levels
    and the parity test, refresh-token revocation on role/password change and the accepted
    residual risk, the project access guard generalisation, the code-only admin UI.

## Lead amendments (B1-B12)

B1  Error codes follow the published contract (`docs/api/conventions.md` section 2), as 3.1 L2: a member on an Administrator
    operation gets 403 `Auth.AdminRequired` (the existing `ProblemAuthorizationResultHandler` code; the prompt's `Auth.Forbidden` is the
    same condition). Wrong current password -> 400 `Identity.CurrentPasswordIncorrect` (`errors.currentPassword`); password outside
    12..128 -> 400 `Identity.PasswordPolicy` (`errors.newPassword` / `errors.password`); unknown user -> 404 `Identity.UserNotFound`.
    Any other code the contract already names wins over a new invention; a genuinely new code gets a conventions row (U8).
B2  Base is `main` @ 045017d (task 3.1 is merged into main; the prompt's own rule).
B3  WS0 pre-adds the shared domain errors and ports the parallel workstreams need so WS1 and WS2 never edit the same shared file:
    `IdentityErrors.UserNotFound`, `TeamNotFound` (or the contract's team not-found code), `PasswordPolicy`, `CurrentPasswordIncorrect`,
    and whatever WS0's own work needs. After WS0: `IdentityErrors.cs`, `IUserRepository` (+ EF), `User`, `Users/**` belong to WS1;
    `Team`, `Teams/**`, `ITeamRepository` (+ EF), `Project`, `ProjectErrors.cs`, `IProjectRepository` (+ EF) belong to WS2. A worker that
    needs a change in the other's file lists it under Requests and works around it locally (never edits it).
B4  The project access guard (U3) is in `Domain.Impl` (WS0 names it, e.g. `Projects/Access/ProjectAccessGuard`), with one method per
    resource kind the services need (project by id, task by id -> its project), returns the resource's not-found code, and owns the
    list of guard-covered operationIds used by the parity test. The 3.1 `TaskWriteGuard` uses it (or becomes a thin wrapper); behaviour
    of the 3.1 endpoints is unchanged (all 3.1 unit tests and the api-kanban e2e stay green). The read stores keep their
    `ProjectVisibility.VisibleTo` SQL filter for lists (ListProjects, board) because a list cannot call a per-project guard; the guard
    and `VisibleTo` must express the same rule, and WS0 adds a unit test that pins both to the same truth table where possible.
B5  DI: WS1 and WS2 may each add their own registration lines to `AddDomain` and the Infrastructure query/repository registration
    (the lead resolves the trivial merge), as in 3.1.
B6  `docs/api/**` and the JSON fixture belong to WS0 until it is integrated; afterwards only the lead edits them (workers request).
B7  `docker-compose.yml` `api.environment` passthrough of `RateLimiting__Login__PermitLimit` (default unchanged: absent -> code default
    10) and `.github/workflows/ci.yml` belong to WS4 (U9). `.env.example` keeps the production-like default (no limit override).
B8  WS3 builds the UI against the contract (`docs/api/**`) while WS1/WS2 build the API; it verifies with lint/typecheck/build only and
    adds no mock layer. The UI runtime check is WS4's `admin.spec.ts` after integration.
B9  ADR ranges unchanged (0071 is the last taken): 0072-0074 WS0, 0075 WS1, 0076-0077 WS2, 0078 WS3, 0079 WS4. Only the lead edits
    `docs/adr/README.md`.
B10 Self-demotion or self-deactivation of an admin is allowed unless it trips `LastAdmin` (U5 DECISION); the UI warns before it.
B11 The seeded teamless member of 3.1 is `outsider@taskpilot.example` ("Olive Outsider", password `Seed__DemoPassword`).
B12 `now` is a method parameter of every service method (3.1 L11); the controller reads `TimeProvider`.
