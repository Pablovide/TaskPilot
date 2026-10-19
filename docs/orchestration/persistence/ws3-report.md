# WS3 report - Tasks persistence

## Summary

EF mappings for the 8 `tasks` tables and the two repositories (`TaskItemRepository`, `ActivityEntryRepository`) are
done and registered. Model validates, DDL matches `docs/db/schema.md` with ONE exception: the unique index
`(ProjectId, Number)` on `TaskItems` cannot be expressed in EF Core 10 (see DECISION 1 / Requests). Build, format and
the 790 domain tests pass.

## Files

- `Configurations/Tasks/TaskItemConfiguration.cs` - root, FK Project, complex `Number`/`WorkingBranch`/`Blocked`, actors, checks, indexes, field access on the 6 collections.
- `Configurations/Tasks/CommentConfiguration.cs`, `TaskLinkConfiguration.cs`, `AttachmentConfiguration.cs`, `ReassignmentConfiguration.cs`, `CheckpointConfiguration.cs`, `TaskSummaryConfiguration.cs` - child tables.
- `Configurations/Tasks/ActivityEntryConfiguration.cs` - append-only root, `TokensIn/TokensOut`, `(TaskItemId, OccurredAt DESC)`.
- `Repositories/Tasks/TaskItemRepository.cs`, `ActivityEntryRepository.cs`, `TasksRepositoryRegistration.cs` (both scoped).
- `Domain/Tasks/TaskItems/ITaskItemRepository.cs`, `Domain/Tasks/Activity/IActivityEntryRepository.cs` - port changes below.

## Tables / queries implemented

Tables: TaskItems, Comments, TaskLinks, Attachments, Reassignments, Checkpoints, TaskSummaries, ActivityEntries.
Queries (all translated with `ToQueryString()`): `GetByIdAsync` (6 includes, split query), `GetByNumberAsync`
(same includes), `GetByProjectAsync` (optional status filter, `ORDER BY Position`), `GetByTaskAsync`
(`AsNoTracking`, `OccurredAt DESC`, `OFFSET/FETCH`).

## Verification

- Scratch console project (outside repo, not committed) with stub `Project`/`User`: model validation OK; DDL generated
  via `IMigrationsModelDiffer` + `IMigrationsSqlGenerator` and compared with schema.md: columns, types, lengths,
  FKs (cascade vs no action), CHECKs (Status, Score, Reporter, Assignee, Blocked pair, Author/From/To/By/Actor, LinkType,
  Kind, Outcome, Type, SizeBytes > 0, tokens pair) and indexes match, except the missing unique index.
- `dotnet build TaskPilot.slnx -c Release`: 0 warnings, 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes`: exit 0.
- `dotnet test TaskPilot.slnx -c Release`: 790 passed, 0 failed.

## Domain changes

- `ITaskItemRepository.UpdateAsync(TaskItem, CancellationToken = default)` - required by the brief (Update of an aggregate).
- `IActivityEntryRepository.GetByTaskAsync` signature changed to `(TaskItemId, int skip = 0, int take = 50, CancellationToken = default)` - paging, as the brief asks.

## DECISION items

1. **Unique `(ProjectId, Number)` not in the model.** `Number` is a complex property (`TaskNumber`); EF Core 10.0.13
   rejects indexes over complex-type properties both in the fluent API (`HasIndex("ProjectId","Number.Value")` and the
   expression form throw) and via `Metadata.AddIndex`. Commented in `TaskItemConfiguration`. Recommended fix: lead adds
   `migrationBuilder.CreateIndex("IX_TaskItems_ProjectId_Number", "TaskItems", ["ProjectId","Number"], "tasks", unique: true)`
   by hand in `InitialCreate` (and keeps it when regenerating), or makes `TaskNumber` a value-converted scalar instead of a complex type.
2. **`GetByProjectAsync` does not include children** (board listing, tracked, ordered by Position ascending); full aggregate via `GetByIdAsync`/`GetByNumberAsync`.
3. **`UpdateAsync` is a no-op for an already tracked aggregate** (change detection INSERTs new children; `Update()` would mark them Modified, the trap in the brief); a detached root is attached via `Update()`.
4. **TaskItem hard delete (D3) not implemented**, no `RemoveAsync`. Recommendation: keep it out; cancel tasks via status instead, because `ActivityEntries`, `RefinementRounds` and `TaskLinks.TargetTaskId` reference `TaskItems` with NO ACTION and would block the delete.
5. Property of the domain is `TaskItem.Blocked` (brief called it `BlockReason`); mapped to `BlockedText`/`BlockedAt`.
6. Risk, not mine to fix: `HasActor` maps a shadow FK property to the same column as the complex `Actor.UserId`. I could not run SaveChanges without a database; if EF reports conflicting values for the shared column at insert, the fix is in the lead's helper.

## Requests for changes outside owned files

- InitialCreate migration (lead): add the unique index `(ProjectId, Number)` on `tasks.TaskItems` (DECISION 1).
