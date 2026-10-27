# WS6b report - E2E re-run

Branch `Pablovide/feat-walking-skeleton-ws6b`. Nothing pushed.

## Summary

Re-ran the whole Playwright suite against the real stack on the tree that contains both integration fixes (BoardReadStore EF translation; `web/src/proxy.ts` removed, client-side guard in `(app)/layout.tsx`), with no temporary patches. All specs passed (3/3 as shipped, 4/4 after adding one spec). No product bugs found. The three screenshots were regenerated at 1440x900; they came out byte-identical to the committed ones, so git shows no change.

## Spec change

`web/e2e/smoke.spec.ts`: added "visiting /projects without a session ends on /login" (fresh context, no session). The existing logout test already asserted the same redirect, but only after a login, so the new test covers the plain unauthenticated visit. No existing spec relied on the removed proxy redirect.

## Commands

1. LocalDB scratch DB: `sqlcmd -S "(localdb)\MSSQLLocalDB" -E -Q "CREATE DATABASE TaskPilotE2E"`, then `sqlcmd -d TaskPilotE2E -b -i db/init/010-schema.sql`.
2. Api: `dotnet run --no-launch-profile --project src/TaskPilot.Api` with env from `.env.example` (Jwt__*, Admin__*, Seed__DemoData=true, ASPNETCORE_ENVIRONMENT=Development), `ConnectionStrings__TaskPilot` pointing at the scratch DB and `ASPNETCORE_URLS=http://localhost:8080`. The launch profile must be skipped, otherwise it binds 5297 and ignores `ASPNETCORE_URLS`.
3. Web: `npm ci`, `npm run build`, `npx playwright install chromium`, `API_INTERNAL_URL=http://localhost:8080 npx next start -p 3000` (`next start` warns that `output: standalone` prefers `node .next/standalone/server.js`; it works).
4. `npx playwright test`; `npm run typecheck`; `npm run lint`.

## Results

| Check | Result |
|---|---|
| `npx playwright test` (as shipped) | 3 passed |
| `npx playwright test` (with new spec) | 4 passed |
| `npm run typecheck`, `npm run lint` (web) | pass |
| Screenshots `login/projects/board.png` | regenerated, 1440x900, identical bytes |
| Compose / Docker / CI | NOT RUN |

Cleanup: Api and `next start` processes stopped (ports 3000/8080 free), scratch database dropped, LocalDB instance stopped.

## Product bugs found

None. Sign in reaches `/projects`, the board loads (no 500), and an unauthenticated `/projects` ends on `/login`.

Note: `rewrites()` in `web/next.config.ts` reads `API_INTERNAL_URL` at build time, so it must be set when running `npm run build`. The default is `http://localhost:8080`, which is what I used. Worth confirming the Dockerfile passes it as a build arg if the Api host is not `localhost:8080`.
