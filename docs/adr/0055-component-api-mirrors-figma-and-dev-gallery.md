# ADR 0055 - Component API mirrors the Figma library; development-only gallery

- Status: Proposed
- Date: 2026-10-27

## Context
D7 requires `web/src/components/ui/` to mirror the Figma library in names, variants and props, and a way to see every variant.

## Decision
- One file per component with named exports and string-union variant props (`Button`, `Input`, `Badge`, `Avatar`, `NavItem`,
  `Tab`, `Toggle`, `ColumnHeader`, `TaskCard`, `PipelineStage`, `Comment`). Interactive elements use `forwardRef`. Only
  `Toggle` is a client component.
- Forced visual states (`state="hover|focus"`) exist so the gallery can show states that normally need a pointer.
- `/dev/components` renders every variant and calls `notFound()` unless `NODE_ENV === "development"`; the route appears in the
  production build output and `npm run build` passes with Cache Components (runtime 404 behaviour not exercised).
- The agent is always violet with the sparkle avatar; `PipelineStage` has no avatar, so stages never appear as assignees.

## Options considered
- Storybook: rejected, new dependency (D10).
- Gallery shipped in production: rejected, dev tooling only.

## Consequences
Later screens (WS4/WS6) compose these components. The gallery is the visual regression reference.
