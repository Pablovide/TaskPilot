# WS3 - Design system in code (agent: Claude Code with Figma MCP)

Branch `feat/walking-skeleton-ws3` from `feat/walking-skeleton`. First read `docs/orchestration/walking-skeleton/contract.md` fully
(autonomy, D1-D11, A1-A7, shared rules, especially D7 and A4).

## You OWN (exclusive)

`docs/ui-design-system.md` (you CREATE it, A4), `web/src/app/globals.css`, fonts in `web/src/app/layout.tsx` (only the font wiring
and `<html>/<body>` classes; WS4 owns the rest of `app/**`), `web/src/components/ui/**`, `web/src/app/dev/components/**`,
`docs/design/components.md`, ADRs 0054-0055 (suggested: Tailwind v4 token strategy and no arbitrary values; component API mirrors
the Figma library; Dev-only component gallery), `docs/orchestration/walking-skeleton/ws3-report.md`.
You must NOT edit `web/package.json` (D10 packages are already installed; for icons and `cn`-style helpers use what exists, i.e.
write small inline SVG icon components and a tiny `cx()` helper; record a DECISION, no new package).

## Work

1. `create_session` (file key `FdNbFTbitQzgb2yh0j5qzQ`), load `figma:figma-design-to-code`, then read the Foundations page `11:292`
   (`get_variable_defs`, `get_design_context`, screenshot) and the Components page `8:292` (and `15:293` for in-context use). Write
   `docs/ui-design-system.md`: token table (colour with role + contrast ratios, type scale, spacing, radius, shadow, focus ring),
   the verbatim `@theme { ... }` block, and rules (agent always violet + sparkle, pipeline stages never assignees). If Figma is
   unavailable, derive from `docs/design/figma/foundations-11-292.png` and `components-8-292.png` and record NOT RUN for MCP.
2. `globals.css`: `@import "tailwindcss";` + the `@theme` block verbatim; base styles using tokens only; visible focus ring utility
   based on the focus token. Geist + Geist Mono via `next/font/google` (or `geist` is NOT allowed as a new package: use
   `next/font/google`) wired to CSS variables referenced from `@theme`.
3. Components in `web/src/components/ui/` (one file each, named exports, typed props with variants as string unions, `forwardRef`
   where an element is interactive): `Button` (Primary/Secondary/Ghost/Danger; states Default/Hover/Focus/Disabled; `aria-describedby`
   support for the "Available in a later iteration" hint), `Input` (label, hint, error), `Badge`, `Avatar` (Human/Agent/Unassigned x
   Sm/Md; agent = violet + sparkle), `NavItem`, `Tab`, `Toggle` (role=switch), `ColumnHeader` (title + count), `TaskCard`
   (Default/Agent/Blocked/Dragging), `PipelineStage`, `Comment`. Match name, variants, sizes, copy of the Figma library 1:1.
4. `web/src/app/dev/components/page.tsx`: renders every component and variant; 404 (`notFound()`) unless
   `process.env.NODE_ENV === "development"`. Because Next 16 has Cache Components enabled, keep the page statically valid
   (`npm run build` must pass).
5. `docs/design/components.md`: component table (name, props, variants, Figma node id, a11y notes).
6. Grep guard (run and put the result in the report): no `#[0-9a-f]{3,8}`, `rgb(`, `hsl(` or `\[[^\]]*(px|rem|#)[^\]]*\]` arbitrary
   Tailwind values in `web/src` (the `@theme` block itself in globals.css is the only place for raw values).

## Acceptance

`npm run lint`, `npm run typecheck`, `npm run build` pass from `web/`. Build output includes `/dev/components`. Components render
every variant listed in D7. Compare your gallery against `docs/design/figma/components-8-292.png` if a browser is available
(`npm run dev` + a screenshot via Playwright from `@playwright/test`, saved in your scratch space, not committed); otherwise state NOT RUN.
