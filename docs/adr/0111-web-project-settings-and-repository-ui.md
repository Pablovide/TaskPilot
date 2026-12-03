# ADR 0111 - Web project settings page and repository UI

- Status: Accepted
- Date: 2026-11-30
- Implements: G6 (datalist), G11, C1, C7 of task 3.5b (`docs/orchestration/git-repositories/contract.md`)
- Relates to: [0033](0033-404-over-403-for-inaccessible-resources.md), [0078](0078-code-only-admin-ui-from-the-design-system.md), [0101](0101-admin-ai-provider-tab.md), [0103](0103-repository-link-rules-and-sync-state.md)

## Context

Figma screen 06 (`2:485`) is a wireframe: a tab strip (General, Members, Repository, Agents), a Members table with email and
role editing, a Repository card (URL, branch, "Sync now"), and an Agents and an AI provider column. This task builds the repository
link; the contract offers no member email or role, no agent settings, and the AI provider is installation-wide (ADR 0101).

## Decision

- **Layout.** `/projects/[projectId]/settings` stacks two cards in the design's order: Members and access, then Repository. No tab
  strip and no right column. Administrators get one line pointing to Admin for the AI provider. The Sidebar entry points to the project
  in the URL and is hidden elsewhere; the board's "Settings" button navigates there; `/settings` redirects to `/projects`.
- **Members and access** are read-only. Grants carry only a team id and `ListTeams` shows a non-administrator their own teams, so
  another team reads "A team you are not a member of". Administrators get "Manage in Admin" (`/admin?tab=projects`).
- **Polling.** `GetProjectRepository` uses TanStack Query's `refetchInterval` as a function: 3 s while `Queued` or `Syncing`, off on a
  terminal status, off after a final 4xx (429 and 5xx keep trying), and gone with the observer on unmount. A hidden tab pauses it
  (library default). Mutations cancel the in-flight poll before writing their answer to the cache. Alternative rejected: a timer in a
  component, or server push (no channel exists).
- **Branches** are requested only when the link has a `lastSyncedAt`, so the expected 409 is not provoked. The query key holds the
  link id, `lastSyncedAt` and the default branch.
- **Token.** A password field with Show / Hide, never prefilled. On update an empty field omits `credentials` (keep), "Remove token"
  sends `null`. Link and update mutations use `gcTime: 0` so the cache does not keep the token. Keeping a token while changing the host
  would send it to the new host (allowed by G3), so the form says so before Save.
- **URL pre-check** mirrors the domain's syntax rules and shows the host. The allow-list is server-only; its 400 lands on the field.
- **Feedback.** Link, update and unlink use the shared StatusMessage. A dedicated `role="status"` region announces only changes of the
  sync status. A 429 on Sync has its own sentence. Archived projects keep "Sync now" focusable but `aria-disabled`, with the reason.
- **Reassign dialog.** A native `<datalist>` on "Working branch" when the project has a synced repository; `hasRepository` from the
  cached project list gates the requests. The field stays free text. The browser filters options by the current text, so a prefilled
  value shows suggestions only once it is edited. Alternative rejected: a custom combobox (more code, would imply the value must exist).

## Consequences

No new package, token or UI primitive. The page has no unit tests (the web app has no unit test runner); WS6 covers it end to end.
`/admin?tab=projects` opens the Projects tab only once the admin page reads the `tab` query parameter; until then it opens Users.

## Amendment (review 1)

"Sync now" is a secondary button (Figma `2:485`, R1-13) and is enabled again when the server reports `syncStale` (R1-02). The edit
form tells the user that the stored token is removed when the host changes (R1-03).
