# WS3 report - Agents API

## Summary

Implemented domain services and controller actions for the eight queue, read, answer, confirm and cancel operations. The work is partial: the required named WS3 unit and HTTP tests are not added, and integration registries outside this workstream still need updates. Codex version: GPT-6 (Codex); mode: Default.

## Files

- `src/TaskPilot.Domain.Impl/Agents/Runs/`: shared analyst queue path, run commands and queries.
- `src/TaskPilot.Domain.Impl/Agents/Refinement/`: refinement commands, queries and response read models.
- `src/TaskPilot.Domain.Impl/DomainServiceCollectionExtensions.cs`: registered WS3 services and default analyst options.
- `src/TaskPilot.Api/Controllers/Agents/AgentRunsController.cs` and `RefinementRoundsController.cs`: implemented the eight operations.
- `src/TaskPilot.Api/Contracts/Agents/AgentMappings.cs`: run and round response mapping.

## Decisions implemented (R/C ids)

- R9/C11/C14: shared queue pre-checks and analyst availability follow the specified order; queue commits before dispatch and bounds publication to ten seconds.
- R8/C15: answer writes a human task comment and links it to the question in one unit of work; a last answer attempts re-evaluation in a second unit of work.
- R9/C5: cancellation uses `RequestCancellation`; archived-project checks precede write validation; run reads are guarded through the run's task.
- DECISION: the Domain.Impl project has no logging abstraction or Microsoft.Extensions.Logging reference. Dispatch failure is sent through `System.Diagnostics.Trace.TraceWarning` with the run id and exception type, without logging exception details. Alternative rejected: adding a package, which is prohibited.

## Tests added (each one named)

None. The required WS3 test names remain unimplemented; the full required list in the task brief is outstanding.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (src/) | PASS, 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` (src/) | PASS, exit 0 |
| `dotnet test TaskPilot.slnx -c Release` (src/) | FAILED: existing dependency convention rejects new cross-module agent service dependencies; API authorization parity reports WS3 routes still pending in `ProjectAccessCoverage`. API.Tests: 744 passed, 14 skipped, 1 failed. Required WS3 service/HTTP tests are not present. |

## DECISION items

- Dispatch failure warning uses `Trace.TraceWarning` because the owned Domain.Impl project does not reference a logging abstraction and package additions are forbidden. This is weaker than structured application logging; rejected alternative: adding a new package.
- The tests require extending cross-module allowances in `Domain.Tests/Common/Conventions/DependencyConventionTests.cs`. That file is outside the owned test paths and is listed under requests below instead of being edited.
- The route coverage registry is in `Domain.Impl/Projects/Access/ProjectAccessCoverage.cs`, outside the owned files; changes are requested below.

## Requests for changes outside owned files

- `src/TaskPilot.Domain.Impl/Projects/Access/ProjectAccessCoverage.cs`: add Guard coverage for `QueueAnalystRun`, `ListTaskAgentRuns`, `GetAgentRun`, `CancelAgentRun`, `ListRefinementRounds`, `GetRefinementRound`, `AnswerRefinementQuestion`, and `ConfirmRefinementScore`.
- `src/TaskPilot.Domain.Tests/Common/Conventions/DependencyConventionTests.cs`: permit the WS3 application service namespaces to orchestrate Agents, Providers, Projects and Tasks; current test failure identifies these references.
- Lead/API config: bind `AnalystOptions` from `Agents__Analyst__*` rather than the current default-only registration, including validation.
- Lead: provide a structured Warning logging port or logging reference for Domain.Impl so dispatch failures use the project's normal warning logger.
- Add all WS3 unit and HTTP tests required by the task brief before integration.
