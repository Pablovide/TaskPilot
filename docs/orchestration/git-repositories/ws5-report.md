# WS5 report - Project settings page, screen 06

Agent: Claude Code. Branch `Pablovide/feat-git-repositories-ws5`. Not pushed.

## Summary

`/projects/[projectId]/settings` is built: Members and access (read-only) and the Repository section (link, status with 3 s polling,
branches, Sync now, Edit, Unlink). The Sidebar entry and the board "Settings" button lead to it, `/settings` redirects to
`/projects`, and the reassign dialog suggests synced branches. Lint, typecheck, build and the backend checks pass. The integrated
backend is not in this base, so nothing was clicked through against the real API; the UI was driven in a browser against a mocked
API. WS6 covers it end to end.

**Two changes outside my files are needed (below): the Admin `?tab=projects` deep link and one outdated e2e assertion.**

## Files

| Area | Files |
|---|---|
| Route | new `web/src/app/(app)/projects/[projectId]/settings/page.tsx`; `web/src/app/(app)/settings/page.tsx` redirects |
| Components | new `web/src/components/settings/{MembersSection,RepositorySection,LinkedRepository,RepositoryForm}.tsx`, `repositoryUrl.ts` |
| API client | new `web/src/lib/api/repository.ts`; `types.ts` (additions only). `client.ts` unchanged |
| Navigation | `web/src/components/shell/Sidebar.tsx`; `web/src/app/(app)/projects/[projectId]/page.tsx` (Settings button) |
| Reassign dialog (G6) | `web/src/components/task/AssigneeControl.tsx` |
| Docs | `docs/design/components.md`, ADR 0111, this report |

## Decisions implemented (G/C ids)

G6 (branch list in the UI, datalist as suggestion only), G11 (route, navigation, both sections, polling, admin pointer, tokens only,
a11y, live region), C1 (ADR 0111), C7 (branch list read from the snapshot; asked only after a successful sync), and the
keep / `null` / replace credential rule of projects.yaml.

Figma (G11): done. `get_design_context` on `2:485`, screenshots of `15:293` and `8:292`. Screen 06 is a wireframe, so its order was
followed and the existing tokens and primitives give the look. Its sidebar images were not downloaded: the Sidebar already exists.

## Tests added

None committed (the web app has no unit test runner; no package allowed; e2e specs are WS6's).

Hooks for WS6: forms `Link repository` / `Edit repository`; labels `Repository URL`, `Default branch`, `Access token (optional)`,
`Remove token`; buttons `Show token`, `Link repository`, `Sync now`, `Edit`, `Save`, `Unlink` (dialog `Unlink repository`, confirm
`Unlink repository`); status region `getByRole("status", { name: "Repository sync status" })`; lists `Teams with access`, `Members`,
`Branches`.

## Verification

| Command or check | Result |
|---|---|
| `web/`: `npm ci`, `npm run lint`, `npm run typecheck`, `npm run build` | passed |
| Raw-colour / arbitrary-value grep over every touched file under `web/` | 0 matches |
| `src/`: `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `src/`: `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `src/`: `dotnet test TaskPilot.slnx -c Release` | Domain 1637 passed; Api 425 passed, 10 live skipped; 0 failed |
| Throwaway Playwright script, `next start`, API mocked with `page.route` (not committed) | 32 / 32 passed: sidebar hidden / active, board button, client checks and focus, server 400 on the URL field, token show / hide, queued -> succeeded polling, polling stops on terminal status and on unmount, announcements, keep / remove token bodies, 429 text, failed state, unlink focus, admin link `href`, `/settings` redirect, no page errors. The first run found one bug (a stale client error hid the `Host:` hint), fixed before the passing run. Afterwards only the "Show token" button variant changed (lint, typecheck, build rerun) |
| Same kind of script for the reassign dialog | synced: two options; no repository: no repository request; never synced: no branches request; free text accepted in all three |
| Screenshots of the mocked page, compared by eye | empty and succeeded states viewed; screenshots for the repository are WS6's |
| Click-through against the real API | NOT RUN: WS1-WS3 are not in this base |
| Playwright suite (`web/e2e`), with and without profile `ai` | NOT RUN: needs the integrated compose stack. One assertion is known to be outdated (request 2) |

## DECISION items

| What | Why | Rejected |
|---|---|---|
| No tabs; Members and access, then Repository, stacked | only two of the design's sections exist | a tab strip with dead tabs |
| AI section: one line linking to Admin, administrators only | provider is installation-wide (3.5a) | rebuilding the read-only panel |
| Members show name, avatar, "Inactive"; no email or role | the contract returns neither | extra admin-only calls |
| A grant whose team the caller cannot see reads "A team you are not a member of" | grants carry ids only; `ListTeams` is filtered for members | hiding the row; showing the GUID |
| "Manage in Admin" links to `/admin?tab=projects` | the admin page keeps its tab in state and is not mine | editing it; a link without the parameter |
| Board "Settings" stays a `Button` with `router.push` | primitive reused, same role as before | a link styled as a button |
| Edit opens the same form in a `Dialog` | focus return and reset come with it | swapping the card content inline |
| Non-validation failures of Link / Update show in the form | next to the button that caused them | a toast only |
| Warning when a kept token would go to a new host | G3 keeps the token when only the URL changes | clearing it silently (against the contract) |
| Archived project: "Sync now" `aria-disabled` with the reason; Link stays | G8 | hiding the button |
| Datalist requests gated by `hasRepository` of the project list | no 404 / 409 noise on tasks without a repository | asking always. Consequence: archived projects (not in that list) get no suggestions |
| Mutations that carry the token use `gcTime: 0` | the cache would keep the token for 5 minutes | default |

## Requests for changes outside owned files

1. **Lead - `web/src/app/(app)/admin/page.tsx`:** open the tab named in `?tab=`. Until then "Manage in Admin" lands on Users.
   Suggested (not built or tested here): wrap the page in `<Suspense>` (Next needs it around `useSearchParams` for a prerendered
   page) and start the state from the parameter:

   ```tsx
   const requested = useSearchParams().get("tab");
   const [tab, setTab] = useState<TabId>(() => (TABS.some((t) => t.id === requested) ? (requested as TabId) : "users"));
   ```

2. **WS6 - `web/e2e/screens.spec.ts` lines 47-49:** it asserts the board "Settings" button is disabled. It is now enabled, so the
   spec fails until the assertion becomes `toBeEnabled()` and the comment is updated.
3. **WS6:** with a synced repository the "Working branch" input has role `combobox` (it has a `list`), not `textbox`. Without one
   (the existing specs) it stays a `textbox`.
4. **Lead, optional:** `web/src/components/shell/Placeholder.tsx` has no importer left and can be deleted.
5. **Lead - `docs/adr/README.md`:** index 0111.
