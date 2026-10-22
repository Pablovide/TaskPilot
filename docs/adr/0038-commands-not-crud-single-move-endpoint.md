# ADR 0038 - Commands, not generic CRUD; one move endpoint

- Status: Accepted
- Date: 2026-10-22

## Context

The board needs status changes, and the domain exposes one command per transition (`StartDoing`, `SendToReview`, ...) resolved by `TaskTransitions.ForDrag` (ADR 0015). A generic `PUT /tasks/{id}` with a `status` field would bypass these guards and duplicate the policy in the API.

## Decision

Task fields are edited with `PATCH /tasks/{taskId}` (`application/merge-patch+json`, editable fields only). Status changes go through ONE endpoint, `POST /tasks/{taskId}/moves` `{ to, position? }`, which calls `TaskTransitions.ForDrag(from, to)` (a policy that resolves which of the five board commands runs) and then that command; failure is 409 `Tasks.InvalidTransition`. When `position` is sent, `TaskItem.Move(position)` is applied BEFORE the status command (a task in Done refuses `Move`), and `position` is ignored when `to` is `Done`. Backlog to ToDo is the separate `POST /tasks/{taskId}/promotion` (needs a Ready refinement round). Other commands are action sub-resources named after the domain command (`block`, `unblock`, `assignee`). No RPC verb per transition.

## Options considered

- `PUT/PATCH status` on the task: rejected, hides which command runs and reintroduces the policy in the API.
- One endpoint per transition (`/start`, `/review`, `/complete`): rejected, five near-identical endpoints and a client-side copy of the table.

## Consequences

The client needs one call for any drop and learns the legal moves from the 409 problem. The board table is tested once, in the domain. Adding a transition changes `TaskTransitions`, not the contract.
