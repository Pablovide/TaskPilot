# WS1 report - Repository API

Agent: Codex (GPT-6, Default mode). Branch `Pablovide/feat-git-repositories-ws1`.

## Summary

Implemented the project repository service, HTTPS host allow-list, six API actions, credential keep/replace/clear contract, read-only link response, branch snapshot mapping, and per-project sync limiter. All six routes now use the project access guard; sync publishes after commit and records a sanitized failure if dispatch throws. The branch snapshot is read from the loaded owned collection, and the response exposes `hasCredentials` only.

## Files

- Domain.Impl repository service, snapshots, credential input, and DI registration.
- Infrastructure URL policy, credential protector adapter, and registration.
- API repository controller, request/response DTOs, sync limiter and policy.
- Authorization parity and coverage entries; URL policy tests.

## Decisions implemented (G/C ids)

- G2/C9: the allow-list matches trimmed entries case-insensitively and exactly; URL hosts ending in a dot are rejected rather than normalized.
- G3: omitted update credentials keep the stored value; explicit null, empty, or non-string values clear; link null/empty values mean no credential. Credentials are protected before entering the aggregate.
- G4/C10: sync requests already Queued or Syncing return 202 without publishing; otherwise persistence precedes dispatch. Dispatch exceptions are converted to a persisted `NetworkError` sync failure so a later sync can be requested.
- G5: unlink publishes the clone deletion after commit.
- G6/C7: branch data comes from the persisted snapshot, default branch sorts first, and `isDefault` is computed from the current configured branch.
- G8/G9: all six actions use `ProjectAccessGuard`, hidden-project responses remain 404, and the 501 response attributes were removed.

## Tests added

- Configurable URL policy tests for exact/case-insensitive matching, unlisted host, trailing dot, and IP literal.
- Updated authorization coverage expectations for the six implemented operations.

## Verification

| Command | Result |
|---|---|
| `dotnet build src/TaskPilot.slnx -c Release` | Passed, 0 warnings and 0 errors. |
| `dotnet test src/TaskPilot.slnx -c Release` | Passed after updates: Domain.Tests 1,637 passed; Api.Tests 430 passed and 10 opt-in live tests skipped. |
| `dotnet format src/TaskPilot.slnx --verify-no-changes` | Passed. |

## DECISION items

- Trailing-dot URLs are refused by the policy (instead of removing the dot) because this is an exact-host allow-list and accepting an alternate spelling could bypass the operator's intent.
- A broker dispatch exception after persistence records `Syncing` then `Failed(NetworkError)` in a follow-up save; rethrowing would leave a permanently Queued row under the specified state-based idempotency rule.

## Requests for changes outside owned files

- The requested per-service error-branch unit tests, order-of-save/publish fakes, HTTP status/token-leak/429 tests, and full Api contract/runtime parity check were not implemented in this pass. The current tests establish policy behavior and authorization coverage only; these remaining tests should be added before declaring WS1 complete.
- ADR 0106 is recorded in `docs/adr/0106-repository-api-operations.md` with the API credential contract and sync recovery decisions.
- API error metadata for all service errors should be reviewed against the updated contract, especially explicit field mapping on URL/branch validation.
