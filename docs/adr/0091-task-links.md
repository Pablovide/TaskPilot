# ADR 0091 - Task links: same-project rule, directionality and read fields

- Status: Accepted
- Date: 2026-11-23
- Implements: A6, C7, C9, C10 of task 3.4 (`docs/orchestration/attachments-activity/contract.md`)
- Relates to: [0017](0017-blocked-tasks-go-back-only.md) (links never block), [0039](0039-optimistic-concurrency-etag-if-match.md),
  [0033](0033-404-over-403-for-inaccessible-resources.md)

## Context

`AddLink` and `RemoveLink` were stubs and `TaskLink` carried only ids. The detail page and the board card need "blocked by TP-3" and a
link count without a request per task.

## Decision

- **Same project only.** The domain does not check the target's project (A-11.9); `LinkCommands.AddAsync` does, after the guard has
  passed on the source: the target is loaded, and a target that is missing or of another project is refused.
- **One answer, no enumeration.** Missing, invisible and other-project targets all answer `Tasks.LinkTargetInvalid` (400) with the same
  body, so the endpoint cannot be used to probe which task ids exist or which projects hold them. Because the caller reaches the source's
  project, "same project" already implies "visible"; a target in another project the caller can also see is still refused (A6). A source
  the caller cannot see is 404 `Tasks.NotFound` through the guard, as every write. Self link is `Tasks.SelfLink` (400), a repeated
  (target, type) pair `Tasks.DuplicateLink` (409), an archived project `Projects.Archived` (409).
- **Concurrency.** `AddLink` is append-only (no If-Match, `RunAppendOnlyAsync` retries a lost race); `RemoveLink` requires If-Match
  (428 missing, 412 stale) and answers 404 `Tasks.LinkNotFound` for an unknown link, so a second remove is a 404.
- **Done tasks.** Links can be added and removed on a Done task (metadata). Links never change status or the blocked flag.
- **Directional as stored.** A link `A blocks B` is a row on A. `GetTask` returns A's own `links` (with `targetKey`, `targetTitle`,
  `targetStatus`) and, on B, `linkedFrom` (`id` = the link id on A, `sourceTaskId`, `sourceKey`, `sourceTitle`, `sourceStatus`,
  `linkType`), so the UI renders "Blocked by" / "Depended on by" from one request. Both lists come from one join each in the detail
  query, restricted to the task's own project and ordered by task number then type. The 201 of `AddLink` carries the same `TaskLink`.
- **Card counts.** Each board card has `linkCount` (outgoing + incoming links with both ends on this board) and `blockedByOpen`
  (incoming `Blocks` links whose source is not Done). One query reads every link whose source is in the project, the counts are grouped
  in memory: constant queries per board, never one per card.
- Rejected: a 404 for a target of another project (it would tell the caller the id exists); a status check on Done sources; deriving
  the blocked flag from `Blocks` links (ADR 0017).
