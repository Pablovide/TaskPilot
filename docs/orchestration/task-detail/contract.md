# Task detail page (walking skeleton extension)

Read-only page opened by clicking a card on the board: `/projects/{projectId}/tasks/{taskId}`. Figma file `FdNbFTbitQzgb2yh0j5qzQ`,
screen `04 · Task detail (TP-11)` node `2:257` (use `create_session` then `get_design_context` / `get_screenshot` with explicit
fileKey and nodeId; load the `figma:figma-design-to-code` skill first; if the MCP fails fall back to your own judgement plus
`docs/ui-design-system.md`, `docs/design/components.md` and the existing screens in `web/src/app`). Everything from
`docs/orchestration/walking-skeleton/contract.md` section 0 (autonomy), D1, D2, D7 (tokens, no raw colours or arbitrary values,
a11y) and the shared rules still applies. Layering since ADR 0066: `TaskPilot.Domain.Contracts` (model, ports, read models),
`TaskPilot.Domain.Impl` (services, `AddDomain`), `TaskPilot.Infrastructure.Impl` (EF read stores), namespaces unchanged.

## Scope (read only)

Built: task header (key, title, status badge, blocked banner with reason), description, meta panel (reporter, assignee with
Human/Agent avatar, score, working branch, reported/updated/resolved dates), links, reassignment history, comments (read-only list
using the `Comment` component, agent comments violet), activity timeline, a back link to the board, loading / error / 404 states.
Buttons for not-built actions (edit, move, assign, comment box, attach) are rendered as in Figma, Disabled, with accessible
description "Available in a later iteration". NOT built: any write.

## API (existing contract, `/api/v1`, replace the 501 stubs)

`GetTask` `GET tasks/{taskId}`, `ListComments` `GET tasks/{taskId}/comments`, `ListTaskActivity` `GET tasks/{taskId}/activity`.
Access: authenticated; same visibility rule as the board (`ProjectVisibility.VisibleTo`, admin sees all, member needs a team
granted on the task's project); missing or inaccessible task -> 404 problem+json (ADR 0033). Errors via the shared
`ResultExtensions.ToActionResult`/`ToProblem`. Follow `docs/api/modules/tasks.yaml` for paging/ordering of comments (oldest first)
and activity (newest first unless the contract says otherwise). Additive DTO fields (mirror in `docs/api/**` and re-bundle with
`npx @redocly/cli@latest bundle docs/api/openapi.yaml -o docs/api/dist/openapi.bundled.yaml`), all required in the C# DTO:
- `TaskDto`: `projectName`, `projectKey`, `reporterDisplayName`, `assigneeDisplayName` (null when unassigned, "AI Agent" for the agent).
- `CommentDto`: `authorDisplayName`. `ActivityEntryDto`: `actorDisplayName`.
The web types in `web/src/lib/api/types.ts` must match these names exactly (camelCase JSON, enums as strings).
