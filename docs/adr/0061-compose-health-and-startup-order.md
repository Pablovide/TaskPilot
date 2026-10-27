# ADR 0061 - Compose health checks and startup ordering

- Status: Accepted
- Date: 2026-10-27

## Context

The app depends on SQL Server, schema initialization, RabbitMQ, and the web-to-API path. Starting containers in order alone does not establish readiness.

## Decision

Compose waits for healthy SQL Server before `db-init`; API and Worker wait for schema initialization, and API additionally waits for healthy RabbitMQ. Web waits for healthy API. Every long-running service has a health check. API /health queries SQL Server. The Worker is a web-SDK host (lead change after WS5) that serves `/health` on port 8081 with custom `IHealthCheck` classes for SQL Server and RabbitMQ; the compose healthcheck issues an HTTP GET with bash `/dev/tcp` because the images have no curl.

## Options considered

- Use start-order-only dependencies: rejected because dependencies can still be unavailable when a consumer starts.
- Add an HTTP server to Worker: deferred because it requires a lead-owned project framework-reference change.

## Consequences

Compose gates dependent startup on actual readiness. The Worker marker reports broker/consumer readiness but does not expose a standalone HTTP health endpoint.
