# Architecture decision records

One decision per ADR, Nygard format with options (Title, Status, Date, Context, Decision, Options considered, Consequences).
Status is `Accepted`, `Proposed` (awaiting confirmation by Pablo) or `Superseded by NNNN`. Architecture documents: [`../architecture/`](../architecture/README.md).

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
| [0009](0009-read-only-git-repository-access.md) | Read-only repository access with LibGit2Sharp | Superseded by [0164](0164-agents-deliver-to-git.md) |
| [0010](0010-typed-escalation.md) | Typed escalation on AgentRun | Accepted |
| [0011](0011-token-budget-escalation.md) | Token budget exhaustion escalates the run | Accepted |
| [0012](0012-crash-recovery-attempt.md) | Crash recovery: Attempt and Interrupt | Accepted |
| [0013](0013-cooperative-cancel.md) | Cancel while Running is cooperative | Accepted |
| [0014](0014-agent-run-final-state-machine.md) | Final AgentRun state machine | Accepted |
| [0015](0015-board-drag-policy-task-transitions.md) | Board drag maps to commands through TaskTransitions (no human Backlog -> ToDo) | Superseded by [0069](0069-manual-backlog-to-todo-promotion.md) |
| [0016](0016-done-is-terminal.md) | Done is a terminal task status | Superseded by [0135](0135-move-back-from-any-status.md) |
| [0017](0017-blocked-tasks-go-back-only.md) | A blocked task may move backwards but not forwards | Accepted (assignee part amended by [0158](0158-a-move-into-backlog-or-todo-unassigns-the-task.md)) |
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
| [0029](0029-publish-after-commit.md) | Publish agent work after commit | Accepted (amended by [0159](0159-post-commit-messages-of-in-process-handlers.md)) |
| [0030](0030-rest-style-and-url-versioning.md) | REST style and URL versioning | Accepted |
| [0031](0031-problem-details-and-error-code-mapping.md) | Problem Details and error code mapping | Accepted |
| [0032](0032-refresh-token-cookie-transport.md) | Refresh token transport: httpOnly cookie | Proposed |
| [0033](0033-404-over-403-for-inaccessible-resources.md) | 404 over 403 for inaccessible resources | Accepted |
| [0034](0034-contract-first-openapi.md) | Contract-first OpenAPI | Accepted |
| [0035](0035-admin-only-project-and-team-administration.md) | Project creation, archival and team administration are Administrator-only at the API | Proposed |
| [0036](0036-write-only-repository-credentials-with-full-replacement.md) | Repository link credentials are write-only and replaced on update | Superseded by [0103](0103-repository-link-rules-and-sync-state.md) |
| [0037](0037-project-archival-and-access-as-sub-resources.md) | Archival and access grants are sub-resources of the project | Accepted |
| [0038](0038-commands-not-crud-single-move-endpoint.md) | Commands, not generic CRUD; one move endpoint | Accepted |
| [0039](0039-optimistic-concurrency-etag-if-match.md) | Optimistic concurrency with ETag and If-Match | Accepted (implemented by 0070) |
| [0040](0040-assignee-resource-and-agent-handover.md) | Assignee as a resource; human to agent hand-over returns 202 | Accepted (context-note rule superseded by [0137](0137-assignment-without-context-note.md)) |
| [0041](0041-board-projection-and-attachment-limits.md) | Board as one unpaginated projection; attachment limits | Accepted |
| [0042](0042-async-agent-work-202-polling.md) | Agent work is asynchronous: 202 Accepted and polling | Accepted |
| [0043](0043-refinement-answers-as-comments.md) | Refinement answers are posted as text and linked atomically | Accepted |
| [0044](0044-run-cancellation-and-single-active-run.md) | Run cancellation as a sub-resource and one active run per task | Accepted |
| [0045](0045-typed-read-only-agent-outputs.md) | Typed read-only agent outputs and explicit proposal approval | Proposed (approval dropped by [0164](0164-agents-deliver-to-git.md)) |
| [0046](0046-jwt-hs256-access-token-and-configuration-keys.md) | JWT HS256 access token and configuration keys | Accepted |
| [0047](0047-refresh-token-hashing-and-reuse-revocation.md) | Refresh token storage, rotation and reuse revocation | **Proposed** |
| [0048](0048-authorization-policies-and-project-membership.md) | Authorization: fallback policy, AdminOnly and project membership | **Proposed** |
| [0049](0049-bootstrap-admin-and-demo-seeding.md) | Bootstrap administrator and demo data seeding | **Proposed** |
| [0050](0050-auth-rate-limiting.md) | Rate limiting of the authentication endpoints | **Proposed** |
| [0051](0051-project-read-query-projection.md) | Project list uses a dedicated read projection | **Proposed** |
| [0052](0052-board-column-composition-and-ordering.md) | Board query composes fixed columns and ordered cards | **Proposed** |
| [0053](0053-project-visibility-read-rule.md) | Project read visibility follows access grants | **Proposed** |
| [0054](0054-tailwind-v4-tokens-no-arbitrary-values.md) | Tailwind v4 token strategy and no arbitrary values | **Proposed** |
| [0055](0055-component-api-mirrors-figma-and-dev-gallery.md) | Component API mirrors the Figma library; development-only gallery | **Proposed** |
| [0056](0056-in-memory-access-token-with-cookie-refresh.md) | In-memory access token with cookie refresh | Accepted |
| [0057](0057-fetch-wrapper-and-single-flight-refresh.md) | Fetch wrapper and single-flight refresh | **Proposed** |
| [0058](0058-client-side-board-filtering.md) | Client-side board filtering | **Proposed** |
| [0059](0059-rabbitmq-infrastructure-adapter.md) | RabbitMQ infrastructure adapter and topology | Accepted |
| [0060](0060-agent-run-consumer-slice.md) | Agent-run consumer slice behavior | Accepted |
| [0061](0061-compose-health-and-startup-order.md) | Compose health checks and startup ordering | Accepted |
| [0062](0062-compose-e2e-ci.md) | Compose end-to-end CI job | Accepted |
| [0063](0063-e2e-smoke-against-running-stack.md) | E2E smoke runs against an externally started stack | **Proposed** |
| [0064](0064-screenshots-as-review-artifacts.md) | Screenshots as review artifacts | **Proposed** |
| [0065](0065-e2e-test-data-via-demo-seed.md) | E2E test data comes from the demo seed | **Proposed** |
| [0066](0066-contracts-and-impl-project-split.md) | Split Domain and Infrastructure into Contracts and Impl projects | **Proposed** |
| [0067](0067-task-detail-read-model.md) | Task detail read model and cursor paging | **Proposed** |
| [0068](0068-task-detail-page.md) | Read-only task detail page | **Proposed** |
| [0069](0069-manual-backlog-to-todo-promotion.md) | Manual Backlog to ToDo promotion | Accepted (table and score rule amended by [0135](0135-move-back-from-any-status.md)) |
| [0070](0070-atomic-optimistic-concurrency-port.md) | Atomic optimistic concurrency port | Accepted |
| [0071](0071-task-details-merge-patch-and-validation-problem.md) | Task details editing as merge patch and one validation problem factory | Accepted |
| [0072](0072-authorization-levels-and-parity-test.md) | Authorization levels and the parity test | Accepted |
| [0073](0073-refresh-token-revocation-on-role-and-password-change.md) | Refresh-token revocation on role and password change | Accepted |
| [0074](0074-project-access-guard-generalisation.md) | Project access guard generalisation | Accepted |
| [0075](0075-get-user-returns-teams.md) | GetUser returns the user's teams | Accepted |
| [0076](0076-team-and-project-administration-services.md) | Team and project administration services | Accepted |
| [0078](0078-code-only-admin-ui-from-the-design-system.md) | Code-only admin UI built from the design system | Accepted |
| [0079](0079-e2e-login-fixture-and-login-rate-limit-setting.md) | E2E login fixture and login rate-limit setting | Accepted |
| [0080](0080-client-write-path-etag-and-optimistic-board-move.md) | Client write path: ETag and If-Match, optimistic board move, error mapping | Accepted |
| [0082](0082-board-drag-and-drop-with-dnd-kit.md) | Board drag and drop with dnd-kit | Accepted |
| [0084](0084-task-detail-writes.md) | Task detail writes: in-place edit with ETag, comment rules, human assignment, block | Accepted |
| [0085](0085-board-e2e-strategy.md) | Board E2E strategy | Accepted |
| [0086](0086-in-process-domain-event-dispatching.md) | In-process domain event dispatching | Accepted (amended by [0159](0159-post-commit-messages-of-in-process-handlers.md)) |
| [0087](0087-attachment-storage.md) | Attachment storage: port, local file adapter, volume | Accepted |
| [0088](0088-activity-data-schema-v1.md) | Activity entry data schema v1 | Accepted |
| [0089](0089-activity-entries-written-by-in-process-handlers.md) | Activity entries written by in-process handlers | Accepted |
| [0090](0090-attachment-upload-and-download.md) | Attachment upload and download over HTTP | Accepted |
| [0091](0091-task-links.md) | Task links: same-project rule, directionality and read fields | Accepted |
| [0092](0092-web-attachments-links-timeline.md) | Web: attachments, links and the activity timeline | Accepted |
| [0093](0093-attachments-links-activity-e2e-strategy.md) | Attachments, links and activity E2E strategy | Accepted |
| [0094](0094-provider-neutral-llm-client-contract.md) | Provider-neutral LLM client contract | Accepted |
| [0095](0095-structured-output-schemas.md) | Structured output schemas | Accepted |
| [0096](0096-activity-model-cost-and-pricing-port.md) | R12 activity model and cost, and the pricing port | Accepted |
| [0097](0097-meai-llm-client-and-provider-factory.md) | Microsoft.Extensions.AI LLM client and provider factory | Accepted |
| [0098](0098-ollama-provider.md) | Ollama provider | Accepted |
| [0099](0099-secret-protection-and-ai-provider-admin-operations.md) | Secret protection and the AI provider admin operations | Accepted |
| [0100](0100-ollama-compose-runtime.md) | Ollama compose runtime | Accepted |
| [0101](0101-admin-ai-provider-tab.md) | Admin AI provider tab | Accepted |
| [0102](0102-ai-provider-e2e-strategy.md) | AI provider E2E strategy | Accepted |
| [0103](0103-repository-link-rules-and-sync-state.md) | Repository link rules and sync state | Accepted |
| [0104](0104-repository-sync-queue-and-messages.md) | Repository sync queue and messages | Accepted |
| [0105](0105-repository-access-ports.md) | Repository access ports | Accepted |
| [0106](0106-repository-api-operations.md) | Repository API operations | Accepted (amended by [0159](0159-post-commit-messages-of-in-process-handlers.md)) |
| [0107](0107-repository-clone-store-and-sync-worker.md) | Repository clone store and sync worker | Accepted (amended by [0160](0160-every-move-to-done-queues-a-repository-sync.md), [0166](0166-push-safety-and-test-hosts.md)) |
| [0108](0108-repository-network-safety.md) | Repository network safety | Accepted (amended by [0165](0165-push-from-the-shallow-clone.md), [0166](0166-push-safety-and-test-hosts.md)) |
| [0109](0109-repository-context-provider.md) | Repository context provider | Accepted (amended by [0164](0164-agents-deliver-to-git.md)) |
| [0110](0110-git-clone-runtime-and-security.md) | Git clone runtime and security | Accepted (amended by [0164](0164-agents-deliver-to-git.md), [0166](0166-push-safety-and-test-hosts.md)) |
| [0111](0111-web-project-settings-and-repository-ui.md) | Web project settings and repository UI | Accepted |
| [0112](0112-git-repository-e2e-strategy.md) | Git repository E2E strategy | Accepted |
| [0113](0113-agent-run-lifecycle-additions.md) | Agent run lifecycle additions: queued event, heartbeat, cancellation request, overrun accounting | Accepted |
| [0114](0114-refinement-round-rationale-and-answers.md) | Refinement round rationale, re-evaluation, analyst availability and the answer response | Accepted |
| [0115](0115-agent-runtime-abstractions.md) | Agent runtime abstractions and extension points for 3.7 and 3.8 | Accepted |
| [0116](0116-agent-run-executor-delivery-and-recovery.md) | Agent run executor: delivery and ack policy, heartbeat, cancellation watcher and sweeper | Accepted |
| [0117](0117-prompt-builder-sections-and-budgets.md) | Prompt builder: delimited sections, per-section budgets, shrink order and embedded templates | Accepted |
| [0118](0118-structured-call-helper.md) | Structured call helper: retries, backoff, usage accounting and logging | Accepted |
| [0119](0119-analyst-handler.md) | Analyst run handler: inputs, validation and effects | Accepted |
| [0120](0120-agents-api-application-services.md) | Agents API: application services for runs and refinement | Accepted |
| [0121](0121-analyst-refinement-ui.md) | Analyst refinement UI: run polling, availability, board chip | Accepted |
| [0122](0122-deterministic-ollama-stub-for-analyst-e2e.md) | Deterministic Ollama stub for analyst E2E | Accepted |
| [0123](0123-pipeline-profile-and-missing-context-outcome.md) | Pipeline profile and the MissingContext stage outcome | Accepted (amended by [0162](0162-full-pipeline-profile-by-configuration.md)) |
| [0124](0124-stage-records-edits-and-proposal-shape.md) | Stage records, structured edits and the proposal shape | Accepted (amended by [0162](0162-full-pipeline-profile-by-configuration.md)) |
| [0125](0125-task-memory-domain-and-summaries.md) | Task memory domain: run summaries and the summary event | Accepted |
| [0126](0126-ports-for-the-pipeline-and-the-hand-over.md) | Ports for the pipeline and the hand-over | Accepted (amended by [0164](0164-agents-deliver-to-git.md)) |
| [0127](0127-agent-handover-service.md) | Agent hand-over service: pre-check order, first assignment, agent -> human refusal | Accepted (context-note checks removed by [0137](0137-assignment-without-context-note.md); repository check amended by [0160](0160-every-move-to-done-queues-a-repository-sync.md), [0168](0168-agent-delivery-lifecycle-and-recovery.md)) |
| [0128](0128-task-memory-summary-writer-composer-provider.md) | Task memory: summary writer, composer and memory provider | Accepted (amended by [0163](0163-architect-tester-routing-and-static-validation.md)) |
| [0129](0129-pipeline-handler-stage-flow-and-resume.md) | Pipeline handler: stage flow, budgets and resume | Accepted (amended by [0163](0163-architect-tester-routing-and-static-validation.md), [0164](0164-agents-deliver-to-git.md)) |
| [0130](0130-edit-model-validation-and-diff.md) | Edit model, validation and unified diff | Accepted (amended by [0140](0140-tolerant-edit-matching-and-retry-feedback.md), [0166](0166-push-safety-and-test-hosts.md)) |
| [0131](0131-per-stage-side-scope-commit.md) | Per-stage side-scope commit (RecordStageAsync) | Accepted |
| [0132](0132-read-only-agent-file-reader.md) | Read-only agent file access and review APIs | Accepted (amended by [0164](0164-agents-deliver-to-git.md), [0166](0166-push-safety-and-test-hosts.md)) |
| [0133](0133-web-agent-handover-run-panel-proposal-and-memory.md) | Web: agent hand-over, run panel, proposal diff and task memory | Accepted (amended by [0164](0164-agents-deliver-to-git.md)) |
| [0134](0134-deterministic-ollama-stub-for-agent-pipeline.md) | Deterministic Ollama stub for agent pipeline | Accepted |
| [0135](0135-move-back-from-any-status.md) | Tasks move back to ToDo or Backlog from any status; Done can be reopened | Accepted (assignee part amended by [0158](0158-a-move-into-backlog-or-todo-unassigns-the-task.md)) |
| [0136](0136-attachment-removal-and-file-lifecycle.md) | Attachment removal and stored-file lifecycle | Accepted |
| [0137](0137-assignment-without-context-note.md) | Assignment without a context note | Accepted |
| [0138](0138-manual-agent-retries.md) | Manual agent retries: run trigger, round caps, supersede and block author | Accepted |
| [0139](0139-refinement-rounds-backlog-only-and-analyst-retry.md) | Refinement rounds only from Analyst runs on Backlog tasks; analyst manual retry | Accepted |
| [0140](0140-tolerant-edit-matching-and-retry-feedback.md) | Tolerant edit matching, whole-file edits and retry feedback | Accepted |
| [0141](0141-pipeline-retry.md) | Pipeline retry: fresh run, block author rule, ReturnToDoingOnRetry | Accepted (amended by [0168](0168-agent-delivery-lifecycle-and-recovery.md)) |
| [0142](0142-attachment-removal-and-active-run-moves.md) | Attachment file deleted after commit, orphan cleanup on start; Move refused while an agent run is active | Accepted |
| [0143](0143-collapsible-task-sections-and-attachments-main-column.md) | Collapsible task detail sections and attachments in the main column | Accepted |
| [0144](0144-llm-stub-scenarios-for-agent-retries-late-analyst-and-whole-file-edits.md) | LLM stub scenarios for agent retries, late analyst and whole-file edits | Accepted |
| [0145](0145-claude-code-cli-provider-kind-and-configuration.md) | Claude Code CLI provider kind and its configuration | Accepted |
| [0146](0146-child-processes-only-through-iprocessrunner.md) | Child processes only through IProcessRunner | Accepted |
| [0147](0147-provider-reported-cost.md) | Provider-reported cost | Accepted |
| [0148](0148-claude-code-cli-invocation-and-isolation.md) | Claude Code CLI invocation and isolation | Accepted |
| [0149](0149-claude-code-cli-output-and-error-mapping.md) | Claude Code CLI output and error mapping | Accepted |
| [0150](0150-admin-backend-for-claude-code-cli.md) | Admin backend for the Claude Code CLI provider | Accepted |
| [0151](0151-claude-code-cli-in-the-images.md) | Claude Code CLI in the api and worker images | Accepted |
| [0152](0152-admin-form-for-claude-code-cli.md) | Admin form for the Claude Code CLI provider | Accepted |
| [0153](0153-fake-claude-code-cli-for-e2e.md) | Fake Claude Code CLI for E2E | Accepted |
| [0154](0154-postgresql-xmin-concurrency.md) | Optimistic concurrency on PostgreSQL's xmin | Accepted |
| [0155](0155-postgresql-types-and-collations.md) | PostgreSQL types, UTC and collations | Accepted |
| [0156](0156-postgresql-tests-and-live-sql-verification.md) | PostgreSQL tests and live SQL verification | Accepted |
| [0157](0157-postgresql-instead-of-sql-server.md) | PostgreSQL instead of SQL Server | Accepted |
| [0158](0158-a-move-into-backlog-or-todo-unassigns-the-task.md) | A move into Backlog or ToDo unassigns the task | Accepted |
| [0159](0159-post-commit-messages-of-in-process-handlers.md) | Messages of in-process handlers are published after the commit by a unit-of-work decorator | Accepted |
| [0160](0160-every-move-to-done-queues-a-repository-sync.md) | Every move to Done queues a repository sync | Accepted (amended by [0168](0168-agent-delivery-lifecycle-and-recovery.md)) |
| [0161](0161-timeline-entries-for-unassignment-and-done-sync.md) | Timeline entries for the unassignment and the sync on Done | Accepted |
| [0162](0162-full-pipeline-profile-by-configuration.md) | The Full pipeline profile, chosen by configuration | Accepted |
| [0163](0163-architect-tester-routing-and-static-validation.md) | Architect and tester stages, feedback routing and the static-validation line | Accepted |
| [0164](0164-agents-deliver-to-git.md) | Agents deliver to Git | Accepted |
| [0165](0165-push-from-the-shallow-clone.md) | Push from the depth-1 clone through an own receive-pack transport | Accepted |
| [0166](0166-push-safety-and-test-hosts.md) | Network and ref safety of the push, and test hosts | Accepted |
| [0167](0167-pull-request-adapters-and-content.md) | Pull request adapters and content rules | Accepted |
| [0168](0168-agent-delivery-lifecycle-and-recovery.md) | Agent delivery: lifecycle, idempotency and recovery | Accepted |
