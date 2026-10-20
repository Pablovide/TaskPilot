# Architecture decision records

One decision per ADR, Nygard format with options (Title, Status, Date, Context, Decision, Options considered, Consequences).
Status is `Accepted` or `Proposed` (awaiting confirmation by Pablo). Architecture documents: [`../architecture/`](../architecture/README.md).

## Template

```markdown
# ADR NNNN - Title

- Status: Accepted | Proposed
- Date: YYYY-MM-DD

## Context
## Decision
## Options considered
## Consequences
```

## Index

| # | Decision | Status |
|---|---|---|
| [0001](0001-record-architecture-decisions.md) | Record architecture decisions | Accepted |
| [0002](0002-layered-domain-driven-design.md) | Layered DDD, application logic in Domain, no Application project | Accepted |
| [0003](0003-separate-worker-and-rabbitmq.md) | Separate Worker host and RabbitMQ for long work | Accepted |
| [0004](0004-domain-owned-provider-neutral-ports.md) | Domain-owned provider-neutral ports | Accepted |
| [0005](0005-results-and-domain-errors.md) | Result pattern and DomainError | Accepted |
| [0006](0006-plural-aggregate-namespaces-and-common-values.md) | Plural aggregate namespaces, shared value objects in Common | Accepted |
| [0007](0007-retain-taskstatus-name.md) | Keep the `TaskStatus` name | Accepted |
| [0008](0008-installation-wide-ai-provider-config.md) | Installation-wide AiProviderConfig singleton | Accepted |
| [0009](0009-read-only-git-repository-access.md) | Read-only repository access with LibGit2Sharp | Accepted |
| [0010](0010-typed-escalation.md) | Typed escalation on AgentRun | Accepted |
| [0011](0011-token-budget-escalation.md) | Token budget exhaustion escalates the run | Accepted |
| [0012](0012-crash-recovery-attempt.md) | Crash recovery: Attempt and Interrupt | Accepted |
| [0013](0013-cooperative-cancel.md) | Cancel while Running is cooperative | Accepted |
| [0014](0014-agent-run-final-state-machine.md) | Final AgentRun state machine | Accepted |
| [0015](0015-board-drag-policy-task-transitions.md) | Board drag maps to commands through TaskTransitions (no human Backlog -> ToDo) | **Proposed** |
| [0016](0016-done-is-terminal.md) | Done is a terminal task status | Accepted |
| [0017](0017-blocked-tasks-go-back-only.md) | A blocked task may move backwards but not forwards | Accepted |
| [0018](0018-domain-events-then-in-process-handlers.md) | Domain events then in-process handlers | Accepted |
| [0019](0019-refinement-round-lifecycle.md) | Refinement round lifecycle and promotion | Accepted |
| [0020](0020-structured-llm-port.md) | Structured LLM port | Accepted |
| [0021](0021-meai-ollama-adapters.md) | LLM infrastructure adapters (commercial vendor to choose) | **Proposed** |
| [0022](0022-secret-protection-port.md) | Secret protection port | Accepted |
| [0023](0023-bounded-repository-context.md) | Bounded repository context | Accepted |
| [0024](0024-invalid-json-retry-policy.md) | Invalid JSON retry policy | Accepted |
| [0025](0025-rabbitmq-topology-and-dlq.md) | RabbitMQ topology and dead-letter queue | Accepted |
| [0026](0026-sweep-instead-of-outbox.md) | Sweep instead of outbox | Accepted |
| [0027](0027-idempotent-consumer.md) | Idempotent agent run consumer | Accepted |
| [0028](0028-domain-event-dispatcher.md) | Domain event dispatcher in the unit of work | Accepted |
| [0029](0029-publish-after-commit.md) | Publish agent work after commit | Accepted |
