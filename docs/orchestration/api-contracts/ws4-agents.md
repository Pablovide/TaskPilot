# WS4: Agents

Read first: `AGENTS.md`, `docs/orchestration/api-contracts/decisions.md` (R1-R14 and shared rules, binding),
`docs/api/components/common.yaml`, `docs/architecture/README.md` and what it indexes, `docs/adr/README.md`,
`docs/domain/domain-model.md`, `docs/domain/rule-coverage.md`, `docs/db/schema.md`, and the C# domain in `src/TaskPilot.Domain`.
Design task: no controllers, DTOs or C# changes.

## Owns
- docs/api/modules/agents.yaml (refinement rounds and answers, analyst trigger, agent runs, cancellation, proposal, task memory/checkpoints)

## Flows
- docs/api/flows/refinement.md, docs/api/flows/agent-run.md (202 + polling + escalation)

## ADR range
0042-0045. Minimum: 202 + polling for agent work (R7).

## Scope
RefinementRound aggregate (ADR 0019, state-machines/refinement-round.md), AgentRun (state-machines/agent-run.md, ADR 0010-0014: EscalationKind, attempts, cooperative cancel, token budget), analyst trigger, cancellation (202), typed read-only agent outputs and the pipeline proposal (R11; explicit approval endpoint is Could), task memory/checkpoints (Checkpoint, TaskSummary). The run resource is the single AgentRun schema other modules link to; WS3 may reference it as SHARED-CANDIDATE. Agent-run lists are cursor-paginated (R9).

## Acceptance
- `npx @redocly/cli@latest lint` on each owned module file: 0 errors, 0 warnings.
- Every public domain command in your area is either an operationId or listed under "Domain commands NOT exposed and why".
- Report committed at `docs/orchestration/api-contracts/ws4-report.md`; commit all owned files on your branch.
