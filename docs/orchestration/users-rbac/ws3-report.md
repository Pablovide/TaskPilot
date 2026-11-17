# WS3 report - Admin UI (task 3.2)

Branch: `Pablovide/feat-users-rbac-ws3` (from the integrated base e7c8f43 + d218840). Not pushed.

## Summary

`/admin` with Users, Teams, Projects tabs and a disabled "AI provider" tab; change-password dialog in the UserMenu; "New project" button
(admins only) on the Projects page; "Password changed, sign in again" notice on `/login`; sidebar entry renamed "Admin". Typed API
functions and TanStack Query hooks/mutations against the contract, no mocks (B8). Code-only primitives in `web/src/components/admin/`.

## Files

- `web/src/app/(app)/admin/page.tsx` (page, tabs, member -> not-found state)
- `web/src/components/admin/`: `Dialog`, `ConfirmDialog`, `Table`, `Select`, `TabBar`, `FormMessage`, `QueryGate`, `UsersTab`, `TeamsTab`,
  `ProjectsTab`, `CreateUserDialog`, `CreateTeamDialog`, `CreateProjectDialog`, `ChangePasswordDialog`
- `web/src/lib/api/`: `admin.ts` (new), `problem.ts` (new), `client.ts` (ApiError gets optional `detail`/`errors`; `request`, `allPages` exported), `types.ts` (additions)
- `web/src/components/shell/UserMenu.tsx` (Change password item, arrow-key menu), `Sidebar.tsx` (label), `web/src/app/(app)/projects/page.tsx`, `web/src/app/login/page.tsx` (notice)
- `docs/design/components.md` (code-only rows), `docs/adr/0078-code-only-admin-ui-from-the-design-system.md`, this report

## Decisions implemented

U10 (all bullets), U4 (notice, local sign-out), U5/B10 (self-demotion and self-deactivation warning; server decides LastAdmin 409, shown as form-level message), B1 (403 -> "not allowed"; `errors.currentPassword`/`newPassword` inline), B8 (no mock layer), B9 (ADR 0078).

## API calls per screen (operationId)

| Screen / action | operationId |
|---|---|
| Users tab: list | `ListUsers` (follows `nextCursor`, limit 200), `ListTeams` (teams column) |
| New user | `CreateUser` |
| Change role (confirm step when demoting an admin) | `ChangeUserRole` |
| Deactivate (confirm) / Reactivate | `DeactivateUser` / `ReactivateUser` |
| Teams tab: list | `ListTeams`; detail panel also `ListUsers` |
| New team / add member / remove member | `CreateTeam` / `AddTeamMember` / `RemoveTeamMember` |
| Projects tab: list | `ListProjects`, `ListTeams`, `ListProjectAccess` once per project |
| New project (tab and Projects page) | `CreateProject` |
| Archive / Unarchive | `ArchiveProject` / `UnarchiveProject` |
| Access dialog: grant / revoke | `GrantProjectAccess` / `RevokeProjectAccess` |
| Change password | `ChangeMyPassword` (204 -> `/login?notice=password-changed`) |

Accessible names WS4 can use: buttons "New user", "New team", "New project", "Change role of {name}", "Deactivate {name}", "Reactivate {name}",
"Manage {team}", "Remove {user} from {team}", "Access"/"Manage access to {project}", "Archive {project}", "Revoke {team} from {project}";
dialogs are named by their title ("New user", "Change role", "Demote administrator?", "Deactivate user?", "Change password", "New team",
"New project", "Access to {project}"); fields by label (Email, Display name, Initial password, Role, Team name, Name, Key, Description,
Current password, New password, Confirm new password, Add member, Grant access to a team); tabs `role=tab` Users/Teams/Projects/AI provider.
On the Projects page the admin button text is "+ New project" (members: absent).

## Tests added

None (brief: lint/typecheck/build only; runtime check is WS4's `admin.spec.ts`). Playwright NOT RUN (needs the compose stack).

## Verification

| Command (from `web/`) | Result |
|---|---|
| `npm run lint` | pass, 0 problems |
| `npm run typecheck` | pass |
| `npm run build` | pass (`/admin` prerendered) |
| grep raw hex/rgb/hsl and arbitrary `[...]` Tailwind values in owned files | none (only JS array indexing matches) |
| backend / `src/` | untouched; dotnet commands NOT RUN (no backend change) |
| Playwright smoke/screens | NOT RUN; visible texts they use unchanged (checked `web/e2e/*.ts`: "Log out" menuitem, user-menu button name still match) |
| Figma | NOT USED (layout taken from existing pages; MCP not needed) |

## DECISION items

- D1: Users table "Teams" column is derived from `ListTeams` (contract `User` has no teams; calling `GetUser` per row rejected, N requests and it has no teams either).
- D2: Granted teams per project come from one `ListProjectAccess` per project (no bulk read); rejected: extending the contract.
- D3: Sign-out after password change is local: clear the in-memory token and full navigation to `/login?notice=password-changed`, instead of `useAuth().logout` (it POSTs logout with a revoked session and its own `router.replace("/login")` races with the layout guard and would drop the query). `lib/auth` is not owned.
- D4: Demoting an admin uses a second step inside the Change role dialog (Back / Demote) rather than a separate dialog; self-demotion shows the B10 warning there.
- D5: Members opening `/admin` get a "Page not found" state in the page (no global not-found route exists); the sidebar entry was already admin-only.
- D6: The disabled "AI provider" tab stays focusable (`aria-disabled`) with the description "Available in a later iteration", cannot be selected.
- D7: Team detail and access are dialogs/panels driven from list data (no `GetTeam`/`GetProject` calls).
- D8: ListUsers order is the contract's (`createdAt`), not U5's display name; the UI shows the server order.

## Requests for changes outside owned files

- Lead/WS2: ListTeams for admins must return every team with `members` (the UI relies on it for member counts and the users' teams column).
- Lead/WS4: e2e names above; `admin.spec.ts` must expect the full navigation to `/login?notice=password-changed`.
- Lead: `docs/adr/README.md` row for ADR 0078.
