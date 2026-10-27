# ADR 0054 - Tailwind v4 token strategy and no arbitrary values

- Status: Proposed
- Date: 2026-10-27

## Context
The web app needs one visual language taken from the Figma library (D7). Tailwind v4 reads design tokens from a CSS `@theme`
block. The Figma MCP could not read node data, so the values come from the Foundations render.

## Decision
- All raw colour, type, radius and shadow values live only in the `@theme` block of `web/src/app/globals.css`, documented in
  `docs/ui-design-system.md`. Components use utilities generated from those tokens and never raw hex/rgb or arbitrary `[...]`
  values; a missing value becomes a new token.
- Token names mirror Figma (`bg/canvas` -> `--color-bg-canvas`, utility `bg-bg-canvas`); the doubled prefix is accepted for a 1:1 mapping.
- Interaction states use custom variants `tp-hover` / `tp-focus` (real pseudo-class or `data-state`), and a `focus-ring` utility.
- Fonts: Geist and Geist Mono through `next/font/google`, no font package.
- No `clsx` / icon packages (D10): a 3-line `cx()` helper and inline SVG icons.
- Estimated values (shadow offsets and opacities, overline letter spacing) are recorded as such.

## Options considered
- Arbitrary values per component: rejected, drifts from the design.
- A `tailwind.config` file: rejected, v4 is CSS-first.
- `clsx` + `lucide-react`: rejected, D10 forbids new packages.

## Consequences
Re-verify estimated tokens when Figma node reads work. A grep guard over `web/src` enforces the rule.
