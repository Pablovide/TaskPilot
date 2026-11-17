# ADR 0049 - Bootstrap administrator and demo data seeding

- Status: Proposed
- Date: 2026-10-27

## Context
There is no self-registration and users are created by an administrator, so a fresh installation has nobody who can sign in. The domain factory `User.CreateInitialAdmin` leaves the "only when none exists" guard to the application. The walking skeleton also needs data to show.

## Decision
A hosted service in the Api runs after start in the background: first the bootstrap administrator, then, only when `Seed__DemoData=true`, the demo data. The administrator is created from `Admin__Email` and `Admin__Password` when no active administrator exists; otherwise nothing happens. When the variables are missing it logs a warning and skips; the password is never logged. The demo seed creates, in one unit of work, the team "Demo Team" (administrator plus two members, Ada Lovelace and Grace Hopper, sharing `Seed__DemoPassword`, default the administrator password; a third member, Olive Outsider `outsider@taskpilot.example`, is in no team so end-to-end tests have a user without project access, added in task 3.1), three projects (TP, MOB, WEB) with access for the team, and 13 tasks across all five columns, one assigned to the AI Agent and one blocked, scores set through the domain path (refinement round Ready then `PromoteToToDo`). It is idempotent: when the team name already exists nothing is written. The hosted service retries with exponential backoff (12 attempts, up to 30 s) while the database or schema is not ready, then logs an error and gives up without stopping the host. `Seed:DemoData` defaults to false in `appsettings.json`.

## Options considered
- Seeding in the SQL init scripts (`db/init`): rejected; passwords must be hashed by the application and the domain invariants should hold.
- Running before the host starts listening: rejected; it would block `/health` while SQL Server starts.

## Consequences
The seed uses the production factories, so it cannot create states the domain forbids. A partial team (renamed or deleted) blocks re-seeding; the key is the team name. The demo password is a shared dev credential and must never be enabled in production.
