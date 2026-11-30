# WS1 report - Repository API

Agent: Codex (GPT-6, Default mode). Branch `Pablovide/feat-git-repositories-ws1`.

## Summary

Implemented the project repository service, HTTPS host allow-list, six API actions, credential keep/replace/clear contract, read-only link response, branch snapshot mapping, and per-project sync limiter. All six routes use the project access guard; sync publishes after commit and records a sanitized failure if dispatch throws. Read responses expose `hasCredentials` only.

## Files

- Domain.Impl repository service, snapshots, credential input, and DI registration.
- Infrastructure URL policy, credential protector adapter, and registration.
- API repository controller, request/response DTOs, JSON-aware credential validation, sync limiter and policy.
- Domain and API service/HTTP tests; authorization parity and coverage entries.

## Decisions implemented (G/C ids)

- G2/C9: the allow-list matches trimmed entries case-insensitively and exactly; URL hosts ending in a dot are rejected rather than normalized.
- G3: omitted update credentials keep the stored value; explicit null or empty values clear; link null/empty values mean no credential. Credentials are protected before entering the aggregate.
- G4/C10: sync requests already Queued or Syncing return 202 without publishing; otherwise persistence precedes dispatch. Dispatch exceptions persist `NetworkError` so a later sync can be requested.
- G5: unlink publishes clone deletion after commit.
- G6/C7: branch data comes from the persisted snapshot, default branch sorts first, and `isDefault` is computed from the configured branch.
- G8/G9: all six actions use `ProjectAccessGuard`, inaccessible projects remain 404, and 501 response attributes were removed.

## Tests added

- `ProjectRepositoryServiceTests`: missing/inaccessible project and link, URL syntax/host/branch failures, duplicate link, protection failure and ciphertext-only domain input, all six operation result paths, update no-op, save-before-publish ordering, queued/syncing idempotence, archived sync refusal, dispatcher failure recovery, deletion dispatch ordering, and branch snapshot ordering.
- `RepositoryHttpTests`: all six routes through the real MVC/JWT/Kestrel pipeline; HTTP status and Location behavior, duplicate link, URL/branch error codes and fields, oversized credential model validation, token/ciphertext absence from every response body, update keep/clear semantics, branch-not-synced, unlink, and sync 429 with `Retry-After`.
- Configurable URL policy tests for exact/case-insensitive matching, unlisted host, trailing dot, and IP literal; authorization coverage updated for the six routes.

## Contract and runtime parity

- `AuthorizationParityTests` passes against the committed OpenAPI JSON fixture: the fixture declares 66 operations, every operation maps to exactly one controller action, and the six repository actions are guard-covered and no longer return 501.
- No runtime-generated OpenAPI versus fixture parity test exists in this worktree. Runtime-vs-contract parity was not run; no new parity test was invented.
- Reviewed repository error metadata in `docs/api/modules/projects.yaml`: URL syntax, scheme and host errors map to `errors.url`; branch validation maps to `errors.defaultBranch`; credential length maps to `errors.credentials`. No contract mismatch was found.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (from `src/`) | Passed, 0 warnings and 0 errors. |
| `dotnet format TaskPilot.slnx --verify-no-changes` (from `src/`) | Passed. |
| `dotnet test TaskPilot.slnx -c Release` (from `src/`) | Passed: Domain.Tests 1,644 passed; Api.Tests 437 passed and 10 opt-in live tests skipped. |

## DECISION items

- A JSON-aware credential length validator replaces `StringLengthAttribute`: the latter casts its input to `string` and threw for `JsonElement`, returning 500 on link/update requests. The custom attribute preserves Undefined versus null and returns the documented validation problem.
- Trailing-dot URLs are refused rather than normalized because the allow-list is exact.
- A broker dispatch exception after persistence records Syncing then Failed(NetworkError) in a follow-up save, allowing a later sync after the idempotent queued/running rule.

## Requests for changes outside owned files

- No mismatch found in the repository error codes or field mappings documented in `docs/api/modules/projects.yaml`.
- Runtime-generated OpenAPI versus fixture parity remains unverified because no such test exists in this worktree; fixture-to-controller/action and authorization parity passed at 66 operations.
- ADR 0106 is recorded in `docs/adr/0106-repository-api-operations.md` with the API credential contract and sync recovery decisions.
