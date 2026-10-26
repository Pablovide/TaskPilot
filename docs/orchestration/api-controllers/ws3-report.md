# WS3 report: Tasks controllers

## Summary

All 18 operations of `docs/api/modules/tasks.yaml` are exposed as controller actions that return `NotImplementedYet()`. `dotnet build TaskPilot.slnx -c Release` gives 0 warnings and 0 errors, and `dotnet test` still passes 854 tests.

## Files

- `src/TaskPilot.Api/Controllers/Tasks/`: `BoardController`, `TasksController`, `CommentsController`, `LinksController`, `AttachmentsController`, `ActivityController`.
- `src/TaskPilot.Api/Contracts/Tasks/`: `Board`, `BoardColumn`, `TaskCard`, `BlockInfo`, `TaskDto`, `TaskLinkDto`, `ReassignmentDto`, `CommentDto`, `AttachmentDto`, `AttachmentList`, `ActivityEntryDto`, `CreateTaskRequest`, `UpdateTaskRequest`, `MoveTaskRequest`, `PromoteTaskRequest`, `BlockTaskRequest`, `AssignTaskRequest`, `AddCommentRequest`, `EditCommentRequest`, `AddLinkRequest`, `UploadAttachmentRequest`.

## Operations (18)

| operationId | method | path | controller.action |
|---|---|---|---|
| GetBoard | GET | /projects/{projectId}/board | BoardController.GetBoard |
| CreateTask | POST | /projects/{projectId}/tasks | TasksController.CreateTask |
| GetTask | GET | /tasks/{taskId} | TasksController.GetTask |
| UpdateTask | PATCH | /tasks/{taskId} | TasksController.UpdateTask |
| MoveTask | POST | /tasks/{taskId}/moves | TasksController.MoveTask |
| PromoteTask | POST | /tasks/{taskId}/promotion | TasksController.PromoteTask |
| BlockTask | POST | /tasks/{taskId}/block | TasksController.BlockTask |
| UnblockTask | POST | /tasks/{taskId}/unblock | TasksController.UnblockTask |
| AssignTask | PUT | /tasks/{taskId}/assignee | TasksController.AssignTask |
| ListComments | GET | /tasks/{taskId}/comments | CommentsController.ListComments |
| AddComment | POST | /tasks/{taskId}/comments | CommentsController.AddComment |
| EditComment | PATCH | /tasks/{taskId}/comments/{commentId} | CommentsController.EditComment |
| AddLink | POST | /tasks/{taskId}/links | LinksController.AddLink |
| RemoveLink | DELETE | /tasks/{taskId}/links/{linkId} | LinksController.RemoveLink |
| ListAttachments | GET | /tasks/{taskId}/attachments | AttachmentsController.ListAttachments |
| UploadAttachment | POST | /tasks/{taskId}/attachments | AttachmentsController.UploadAttachment |
| DownloadAttachment | GET | /tasks/{taskId}/attachments/{attachmentId}/content | AttachmentsController.DownloadAttachment |
| ListTaskActivity | GET | /tasks/{taskId}/activity | ActivityController.ListTaskActivity |

All paths are under `/api/v1`.

## Deviations from the contract and why

- `AssignTask` declares the 202 without a type, with the `// TODO(lead): AgentRunResponse at integration` comment, as the brief says.
- `Score` is `int?` on the wire (Fibonacci values) because the Domain `Score` struct is not a JSON integer.
- `Task`, `Comment`, `Attachment`, `ActivityEntry`, `Reassignment` and `TaskLink` carry the `Dto` suffix because they clash with Domain types. `CommentPage` and `ActivityPage` are `CursorPage<CommentDto>` and `CursorPage<ActivityEntryDto>` from `Contracts/Common`.
- Enums `TaskStatus`, `LinkType` and `ActivityType` are the Domain enums. `TaskStatus` is aliased in the files that use it because it clashes with `System.Threading.Tasks.TaskStatus`.
- The `If-Match` header is a non-nullable `string`, so an absent header is a 400 from model binding. The contract says 428, which needs the real implementation.
- `UpdateTaskRequest` has no `minProperties: 1` and `UploadAttachment` has no 10 MiB limit. Neither can be expressed declaratively here.
- `UploadAttachment` binds `IFormFile file` directly, so the OpenAPI body is the multipart form with a `file` part. `UploadAttachmentRequest` exists as a contract type but is not used by the action.
- Response headers (ETag, Location, Content-Disposition, Content-Length) are documented in the action `<remarks>` only.
- I did not diff the runtime `/openapi/v1.json` against the contract. I only checked the build and the tests.

## Requests for the lead

- Wire `AgentRunResponse` (WS4) into the 202 of `AssignTask`.
- Decide how a missing `If-Match` becomes 428 (middleware or filter) and how the 10 MiB upload limit is enforced (`Attachments:MaxSizeBytes`).
- Decide whether `UploadAttachmentRequest` should replace the `IFormFile` parameter, or be deleted.
