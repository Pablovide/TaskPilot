# ADR 0078 - Code-only admin UI built from the design system

- Status: Accepted
- Date: 2026-11-17
- Implements: [0054](0054-tailwind-v4-tokens-no-arbitrary-values.md) (no new packages), [0056](0056-in-memory-access-token-with-cookie-refresh.md)

## Context

Task 3.2 needs user, team and project administration and a change-password dialog (U10). No Figma screen exists for them, and the
design system has no table, dialog, select or confirmation component.

## Decision

- The admin UI is built from `docs/ui-design-system.md` tokens and the existing `web/src/components/ui` components (Button, Input, Badge,
  Tab) plus the shell's `PageHeader`. Missing primitives are small components in `web/src/components/admin/` (native `<dialog>`,
  `<table>`, `<select>`), tokens only (no raw colours, no arbitrary Tailwind values), and are listed in `docs/design/components.md` as
  "code-only, not in Figma". Figma screen 06 (Project settings) is a layout reference only.
- Server state is TanStack Query; every mutation invalidates the affected lists. problem+json `errors[field]` is shown next to the field,
  anything else as a form-level `detail`/`title`; 403 reads as "not allowed".
- Dialogs are native modal `<dialog>` (platform focus trap, Escape, inert page); focus returns to the opener.
- After `ChangeMyPassword` (204) the web drops its in-memory token and navigates fully to `/login?notice=password-changed`.
- No mock layer: the UI is checked by lint/typecheck/build and by WS4's `admin.spec.ts` against the real API (B8).

## Options considered

- A component library (Radix, Headless UI): rejected, ADR 0054 forbids new packages and the surface is small.
- Draw the screens in Figma first: rejected by the decision of U10 (no Figma screen for the admin area).

## Consequences

The primitives are not in Figma, so design and code can drift; they are few and documented as code-only. The user list is read with
all pages (limit 200) and filtered client-side; fine for a small-team installation. Team membership shown in the users table is derived
from `ListTeams`, because the contract's `User` carries no teams.
