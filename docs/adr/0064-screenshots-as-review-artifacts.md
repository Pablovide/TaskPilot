# ADR 0064 - Screenshots as review artifacts

- Status: Proposed
- Date: 2026-10-28

## Context

Reviewers of UI work need to see the screens without running the stack.

## Decision

`screens.spec.ts` writes `login.png`, `projects.png` and `board.png` at 1440x900 to `docs/orchestration/walking-skeleton/screens/` (override with `SCREENSHOT_DIR`). The PNGs are committed as review artifacts, not as visual-regression baselines; nothing compares against them.

## Options considered

- Playwright `toHaveScreenshot` baselines: rejected for the skeleton, fonts and rendering differ between Windows and CI Linux.

## Consequences

Screenshots can go stale; regenerate them with `npx playwright test screens.spec.ts` when a screen changes.
