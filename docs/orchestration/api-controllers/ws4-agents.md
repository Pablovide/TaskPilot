# WS4: Agents controllers

Read first: `AGENTS.md`, `docs/orchestration/api-controllers/rules.md` (binding), the contract module(s) listed below
(`docs/api/modules/*.yaml`, plus `docs/api/components/common.yaml` and `docs/api/conventions.md`), and the existing files under
`src/TaskPilot.Api` (`Controllers/ApiControllerBase.cs`, `Contracts/Common`, `Program.cs`).

## Owns
- `src/TaskPilot.Api/Controllers/Agents/**`, `src/TaskPilot.Api/Contracts/Agents/**`

## Scope
All operations of `docs/api/modules/agents.yaml` (14): refinement rounds and answers, analyst trigger, agent runs, cancellation, proposal, task memory. You own the single `AgentRun` resource type (name it `AgentRunResponse`, in `TaskPilot.Api.Contracts.Agents`) with its nested types and enums; WS3 will reuse it at integration through the lead. The 202 `RunAccepted` response uses it.
