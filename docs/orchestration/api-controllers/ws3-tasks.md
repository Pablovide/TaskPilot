# WS3: Tasks controllers

Read first: `AGENTS.md`, `docs/orchestration/api-controllers/rules.md` (binding), the contract module(s) listed below
(`docs/api/modules/*.yaml`, plus `docs/api/components/common.yaml` and `docs/api/conventions.md`), and the existing files under
`src/TaskPilot.Api` (`Controllers/ApiControllerBase.cs`, `Contracts/Common`, `Program.cs`).

## Owns
- `src/TaskPilot.Api/Controllers/Tasks/**`, `src/TaskPilot.Api/Contracts/Tasks/**`

## Scope
All operations of `docs/api/modules/tasks.yaml` (18): board, tasks, moves, block/unblock, assignee, comments, links, attachments, activity. `If-Match` is a required header parameter where the contract says so (R8). The 202 of the assignee operation references the agents module `AgentRun` resource which WS4 defines: declare that response WITHOUT a type for now (`[ProducesResponseType(StatusCodes.Status202Accepted)]`) and add the comment `// TODO(lead): AgentRunResponse at integration` on that action only. Attachment upload is `multipart/form-data` with `IFormFile`.
