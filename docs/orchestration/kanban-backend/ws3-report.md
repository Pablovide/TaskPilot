# WS3 report: API E2E (task 3.1)

## Summary

`web/e2e/api-kanban.spec.ts` (7 Playwright `request`-fixture tests) runs against the live compose stack through the web proxy
(`http://localhost:3000/api/v1`). 4 pass; 3 fail and each failure is a real API-vs-contract defect (below). Assertions were not weakened.

## Files

- `web/e2e/api-kanban.spec.ts` (new)
- `web/e2e/support.ts` (added `apiLogin` with 429 retry, `findProjectId`, `ApiSession`, member email constants, `MEMBER_PASSWORD`)

## Decisions implemented

K12 E2E scenarios, A1 error codes, A2 If-Match forms (`abc`, `W/"1"`, `*`, list -> 400 `Validation.Failed` with `errors["If-Match"]`), A3 order
(412 before 409), A11 outsider fixture. The outsider case also asserts CreateTask -> 404 `Projects.NotFound`.

## Tests added (7)

1. full lifecycle create/edit/reorder/assign/Backlog->ToDo(score)->Doing->Review->Done, GET task + board checked after each write (pass)
2. Backlog->Doing 409, Backlog->ToDo no score 400 `Tasks.ScoreRequired`, Done->anything 409 (pass)
3. 412 stale, 428 missing, 400 malformed If-Match (pass)
4. validation 400s are `application/problem+json` with `code` + `errors` (FAIL, finding 1)
5. block, forward 409 `Tasks.Blocked`, back allowed, unblock (pass)
6. comments as ada: add, reply, edit own, grace 403, oldest first (FAIL, finding 2)
7. outsider: GET/Move/AddComment 404, CreateTask 404 (FAIL, finding 2)

## Verification

- `npm run lint`: pass. `npm run typecheck`: pass.
- `npx playwright test e2e/api-kanban.spec.ts`: `3 failed, 4 passed`.
- `npx playwright test` (whole suite): `3 failed, 9 passed` (smoke 4, screens 1, api-kanban 4 pass; the 3 failures are api-kanban only).

## Findings: API vs contract (real bugs, running stack)

1. **Framework validation 400 has the wrong content type.** `POST /projects/{id}/tasks` with `{"title":""}` returns 400 with
   `code: Validation.Failed` and `errors`, but `Content-Type: application/json; charset=utf-8` instead of `application/problem+json`
   (K11/A1). Other 400s (domain, If-Match, empty patch) are `application/problem+json`. Fix: the `InvalidModelStateResponseFactory`
   result must set the problem content type (e.g. `ObjectResult` with `application/problem+json`).
2. **Every read/write that goes through the non-admin visibility query returns 500 `Common.Unexpected`.** As ada (member), `GET /tasks/{id}`,
   `GET /tasks/{id}/comments`, `GET /projects/{id}/board` and `POST /tasks/{id}/comments` (comment is persisted, then the re-read fails) all
   500; as outsider `GET /tasks/{id}` 500 instead of 404. API log: `InvalidOperationException: The LINQ expression 'DbSet<TeamMember>() ... Any(t1 => t1.Id.Value == @userId)' could not be translated`,
   thrown from `TaskReadStore.GetCommentAsync` (`TaskReadStore.cs:108`) via `VisibleTasks(userId, isAdmin)`. Admin paths work, so
   the earlier suites never hit it. The team-membership predicate in `VisibleTasks` must be rewritten into a translatable form
   (e.g. compare `m.UserId == new UserId(userId)` on the `TeamMember` set, not `.Id.Value`).

## DECISION items

- DECISION: `apiLogin` retries 429 (login is rate limited) with `Retry-After` (default 10 s) and the `beforeAll` timeout is 150 s,
  because a worker restart after a failing test logs in again. Rejected: caching tokens on disk (secrets in files).
- DECISION: credentials are read from `E2E_ADMIN_*`/`E2E_MEMBER_PASSWORD`/`Seed__DemoPassword` env vars; the repo `.env` was exported into
  the shell for the run, no secret is committed. The member password has no hard-coded default.
- DECISION: assignment in the lifecycle uses `workingBranch: "feat/e2e"` so Doing is reachable.
- Side effect: the E2E (and one manual probe) leaves tasks `e2e ...` / `probe` in "TaskPilot Platform"; there is no delete in 3.1.

## Requests for changes outside owned files

- Fix findings 1 and 2 (WS0/lead: `Api` problem factory, `TaskReadStore.VisibleTasks`).
