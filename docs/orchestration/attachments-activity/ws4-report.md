# WS4 report - E2E and screenshots (task 3.4)

Branch: `Pablovide/feat-attachments-activity-ws4`. Last commit: see `git log -1` on the branch (the report is committed with the final commit).

## Summary

E2E coverage of A10 is in: pure logic (activity sentences, sizes, times), an API spec for attachments, links and the activity history, a UI
spec for upload, download, keyboard linking, the board indicators and the timeline, and four 1440-wide screenshots. The whole suite is
green twice in a row: **170 passed in 1.1 min, both runs** (99 existing + 71 new: 15 API, 4 UI, 4 screenshot specs and the rest logic cases);
The 10 MiB and 10 MiB + 1 byte uploads work through the Next proxy (201 and 413). One product
bug found earlier in the session (below) was escalated and fixed by the lead before the final runs; no `test.fixme` is left.

## Files

- `web/e2e/logic.spec.ts` (additions; TaskCard fixtures now carry `linkCount` and `blockedByOpen`), `web/e2e/support.ts` (additive helpers:
  `makeBuffer`, `apiUpload`, `apiAddLink`, `apiRemoveLink`, `apiActivity`, `currentEtag`, `MAX_ATTACHMENT_BYTES`),
  `web/e2e/api-attachments-links.spec.ts`, `web/e2e/task-attachments-links.spec.ts` (new), `web/e2e/screens.spec.ts` (new describe at the end),
  `docs/orchestration/attachments-activity/screens/*.png` (4), `docs/adr/0093-attachments-links-activity-e2e-strategy.md`, this report.

## Decisions implemented

A10 in full; A3 (a reorder inside a column raises nothing, asserted), A4 (`data` shapes compared exactly, no body, description, title or block
reason), A5 (download headers), A6/C7 (same `LinkTargetInvalid` body for another-project and missing targets, compared), C9 (`linkedFrom`,
`linkCount`, `blockedByOpen`), C11 (413 at the exact edge), C16 (proxy passes 10 MiB and keeps the 413).

## Tests added

- **logic.spec.ts**: all 15 ActivityTypes (12 written + 3 reserved) with sentences, unknown type, bad `data` (not JSON, null, array, number, wrong `v`,
  missing fields), unknown properties, `parseActivityData`, `formatBytes` edges (0, 1023, 1024, 1536, 240 KB, 1 MiB - 1, 10 MiB, 10 MiB + 1, GB, negative,
  NaN, Infinity), relative and absolute time.
- **api-attachments-links.spec.ts (15)**: upload/list/download with non-ASCII name (bytes equal, `filename*=UTF-8''`, ASCII fallback, nosniff,
  Content-Length, stored type), oldest-first list and octet-stream default, exactly 10 MiB 201 and +1 byte 413, empty file and missing part 400,
  unknown attachment 404, outsider 404 on all five operations, archived project 409 on upload and link (archive/unarchive in `try/finally`),
  link same project (201, target key, GetTask both directions, board counts), `blockedByOpen` with a Done blocker, other-project/missing/self 400,
  duplicate 409, unknown type 400, remove 204 / 404 `LinkNotFound` / stale 412 / missing 428, full activity order (13 entries from create to unlink,
  exact `data`, times non-increasing, no sensitive text), no-op edit and field lists.
- **task-attachments-links.spec.ts (4)**: upload through the input with a real download (file name and bytes), client-side refusals with no request,
  keyboard-only link dialog and both directions, board indicator and "Blocked by 1", removal with confirmation, timeline order, incoming read-only links.
- **screens.spec.ts (4)**: `task-detail-links-attachments.png`, `link-dialog.png`, `board-link-indicators.png`, `attachments-drop.png`.

## Verification

| Command (from `web/`, `E2E_MEMBER_PASSWORD` from `.env`) | Result |
| --- | --- |
| `npx playwright test` run 1 | 170 passed (1.1 min), 0 flaky |
| `npx playwright test` run 2 | 170 passed (1.1 min), 0 flaky |
| `npm run lint`, `npx tsc --noEmit` | pass |
| grep of the new specs for raw colours | 0 hits |
| earlier screenshots | restored with `git restore docs/orchestration/` after the runs; only the four 3.4 shots are committed |
| dotnet build/test/format, `npm run build` | NOT RUN (no product file touched) |

## Findings (product)

1. **FIXED by the lead (b4ad533):** `GET /tasks/{id}` and `POST create task` answered 500 for every task on the first stack
   (EF could not translate `orderby target.Number.Value` in `TaskReadStore.GetTaskAsync`). Found by the first API run, escalated, rebuilt, re-run green.
2. Not a bug, noted: the first assignment ignores `workingBranch` (documented in `TaskCommands`), so a later reassign needs its own branch.
3. `AddLink` bumps the source task's version (an ETag read before it is stale for the next write); tests re-read the ETag.

## DECISION items

- The activity-order test treats "promote" as Backlog -> ToDo with score and "move" as ToDo -> Doing, plus a same-column reorder that must write nothing.
- The detail screenshot uses a 1440x1500 viewport (the page scrolls inside the shell, so `fullPage` cuts at 900). Rejected: two shots.
- Earlier tasks' screenshots (including the task detail ones that legitimately changed) are restored, not recommitted; the lead can regenerate them.
- Upload progress is not asserted (a small file finishes too fast to observe without sleeps); the final status and row are.

## Requests for changes outside owned files

- Make `TaskCard.linkCount` and `blockedByOpen` required in `web/src/lib/api/types.ts`: the logic fixtures now include them.
- Add the 0093 row to `docs/adr/README.md`.
