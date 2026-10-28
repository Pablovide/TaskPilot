# ADR 0065 - E2E test data comes from the demo seed

- Status: Proposed
- Date: 2026-10-28

## Context

The smoke test needs projects and tasks in every column, one AI Agent task and one blocked task.

## Decision

The test relies on `Seed__DemoData=true` (`DemoDataSeeder`: TaskPilot Platform, Mobile App, Website Revamp; board `TP` has nine tasks) and asserts on those names. It creates no data of its own.

## Options considered

- Seed through the Api from the test: rejected, no create endpoints exist in the slice.

## Consequences

Changing the demo seed titles or assignments requires updating `web/e2e/smoke.spec.ts`. The specs are read-only and safe to rerun.
