# ADR 0008 - Installation-wide AiProviderConfig singleton

- Status: Accepted
- Date: 2026-10-20

## Context

AI configuration belongs to the installation, not to an individual task or user. Persistence needs a stable identity while callers should not invent arbitrary IDs. (A-8)

## Decision

Represent one AiProviderConfig aggregate with AiProviderConfigId.Instance and expose repository GetAsync, AddAsync, and UpdateAsync operations.

## Options considered

- One configuration per project or per user: rejected because the product decision (A-8) is one provider setup per installation; per-project config adds ownership and secret-management rules nobody asked for.
- Settings in `appsettings` only: rejected because an admin must change the provider at runtime and the API key must be stored encrypted (ADR 0022).

## Consequences

A single row with the fixed id `AiProviderConfigId.Instance`; there is no list endpoint and no project-level override. Supporting several providers later needs a new ADR and a migration.
