# Architecture

Design of the TaskPilot backend (task 2.4). Decisions are recorded as [ADRs](../adr/README.md). Diagrams are Mermaid.

| Document | Content |
|---|---|
| [overview.md](overview.md) | Layers and dependency rules, components, deployment, request flows, module map |
| [state-machines/agent-run.md](state-machines/agent-run.md) | `AgentRun` machine: escalation kinds, token budget, Attempt/Interrupt, cooperative cancel |
| [state-machines/agent-delivery.md](state-machines/agent-delivery.md) | `AgentDelivery` machine: push, pull request, conflict, attempts and recovery |
| [state-machines/task-status.md](state-machines/task-status.md) | `TaskStatus` machine, board-drag policy `TaskTransitions`, cross-aggregate choreography |
| [state-machines/refinement-round.md](state-machines/refinement-round.md) | `RefinementRound` lifecycle and the Analyst sequence |
| [ai-layer.md](ai-layer.md) | `ILlmClient` port, output contracts, adapter, invalid-JSON retry, agent runtime (executor, prompt builder, structured call helper, sweeper; 3.6) |
| [ai-claude-code-cli.md](ai-claude-code-cli.md) | Claude Code CLI provider: invocation, isolation, credential handling, output and error mapping, cost, limits (ADRs 0145-0153) |
| [agents/analyst.md](agents/analyst.md) | Analyst agent: inputs, prompt, output rules, effects, limits, failure table ([prompt example](agents/analyst.prompt-example.md)) |
| [agents/pipeline.md](agents/pipeline.md) | Minimal agent pipeline (3.7/3.8): stages, inputs, outputs, edit rules, limits, failure table, resume, prompt examples |
| [auth.md](auth.md) | Login, refresh rotation and reuse revocation, authorization policies, token and cookie table |
| [messaging.md](messaging.md) | RabbitMQ topology, dispatch after commit, idempotent consumer, sweep, event dispatch |
| [git.md](git.md) | Repository link, `repository-sync` flow, clone store, network safety, bounded repository context (task 3.5b) |

Related: [domain model](../domain/domain-model.md), [database schema](../db/schema.md).
