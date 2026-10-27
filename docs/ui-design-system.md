# UI design system

Source: Figma file `FdNbFTbitQzgb2yh0j5qzQ`, Foundations page `11:292`, Components page `8:292`, Board hi-fi `15:293`.
Reference renders: `docs/design/figma/foundations-11-292.png`, `components-8-292.png`, `board-hifi-15-293.png`.

> Provenance: the Figma MCP was reachable but refused node reads ("nothing selected", it needs a desktop selection), so
> `get_variable_defs` / `get_design_context` were NOT RUN. Values below were transcribed from the hex captions printed on the
> Foundations render (they equal the Tailwind zinc / indigo / violet / emerald / amber / red palette steps). Contrast ratios are
> the ones printed in Figma. Re-verify against Figma when the MCP works.

Font: Geist (sans) + Geist Mono through `next/font/google`, exposed as `--font-geist-sans` / `--font-geist-mono` and mapped in
`@theme` to `--font-sans` / `--font-mono`. No extra font package.

## Colour

Utility names follow the Figma token names: `bg/canvas` -> `bg-bg-canvas`, `text/primary` -> `text-text-primary`,
`border/default` -> `border-border-default`.

| Token | Value | Role | Contrast |
| --- | --- | --- | --- |
| `bg/brand` | `#4F46E5` | Primary action fill | white 6.3:1 |
| `bg/brand-hover` | `#4338CA` | Primary hover | - |
| `bg/brand-subtle` | `#EEF2FF` | Selected nav, brand badge | - |
| `text/brand` | `#4338CA` | Brand text on light | 7.0:1 on white |
| `border/focus` | `#6366F1` | Focus ring, dragging card border | - |
| `bg/agent` | `#7C3AED` | AI Agent avatar fill | white 5.7:1 |
| `bg/agent-subtle` | `#F5F3FF` | Agent badge, agent comment | - |
| `text/agent` | `#6D28D9` | Agent text | 7.1:1 on white |
| `border/agent` | `#DDD6FE` | Agent badge/comment border | - |
| `bg/canvas` | `#FAFAFA` | Page background | - |
| `bg/surface` | `#FFFFFF` | Cards, inputs | - |
| `bg/subtle` | `#F4F4F5` | Hover, disabled, neutral badge | - |
| `bg/muted` | `#E4E4E7` | Human avatar, count pill, off toggle | - |
| `bg/inverse` | `#18181B` | Inverse surface | - |
| `text/primary` | `#18181B` | Body text | 17.7:1 on white |
| `text/secondary` | `#52525B` | Secondary text | 7.7:1 |
| `text/muted` | `#71717A` | Hints, keys | 4.8:1 |
| `text/disabled` | `#A1A1AA` | Disabled only | 2.6:1 (exempt: disabled) |
| `text/inverse` | `#FFFFFF` | Text on brand/danger/agent fill | - |
| `border/default` | `#E4E4E7` | Card, divider | - |
| `border/strong` | `#D4D4D8` | Input, secondary button | - |
| `bg/success-subtle` | `#ECFDF5` | Done tag | - |
| `text/success` | `#047857` | Done text | 5.3:1 |
| `bg/warning-subtle` | `#FFFBEB` | "Needs context" tag | - |
| `text/warning` | `#B45309` | Warning text | 5.0:1 |
| `bg/danger` | `#DC2626` | Danger fill, blocked border, error border | white 4.8:1 |
| `bg/danger-subtle` | `#FEF2F2` | Blocked tag | - |
| `text/danger` | `#B91C1C` | Danger text, danger hover fill | 6.5:1 |

## Typography (Geist / Geist Mono)

| Token (utility `text-*`) | Size / line | Weight |
| --- | --- | --- |
| `heading-xl` | 28 / 32 | 600 |
| `heading-lg` | 20 / 28 | 600 |
| `heading-md` | 18 / 24 | 600 |
| `heading-sm` | 14 / 20 | 600 |
| `body-md` | 14 / 20 | 400 |
| `body-md-medium` | 14 / 20 | 500 |
| `body-sm` | 13 / 18 | 400 |
| `caption` | 12 / 16 | 400 |
| `caption-medium` | 12 / 16 | 500 |
| `overline` | 11 / 16, uppercase (add `uppercase`), tracking 0.06em | 600 |
| `mono-sm` (Geist Mono, add `font-mono`) | 12 / 16 | 400 |
| `mono-sm-medium` | 12 / 16 | 500 |

`mono-*` tokens are for task keys and branch names; apply with `font-mono text-mono-sm`.

## Spacing and radius

Spacing is the Tailwind 4px scale (`--spacing: 0.25rem`): space/1 = 4, 2 = 8, 3 = 12, 4 = 16, 5 = 20, 6 = 24, 8 = 32, 10 = 40.

| Radius | px | Use |
| --- | --- | --- |
| `sm` | 4 | badges |
| `md` | 6 | buttons, inputs, nav items |
| `lg` | 8 | cards, comment bubbles |
| `xl` | 12 | modals |
| `full` | - | avatars, toggles, pills |

## Elevation and focus

| Token | Use |
| --- | --- |
| `shadow-sm` | cards at rest |
| `shadow-md` | dragged card, popovers |
| `shadow-lg` | modals, message dialogs |
| `focus-ring` (utility) | `border/focus` 2px outline, 2px offset, on `:focus-visible` of every interactive element |

State helpers: `tp-hover:` and `tp-focus:` variants match the real pseudo-class or `data-state="hover|focus"` (used by the
gallery to show forced states).

## `@theme` block (verbatim in `web/src/app/globals.css`)

```css
@theme {
  --font-sans: var(--font-geist-sans), ui-sans-serif, system-ui, sans-serif;
  --font-mono: var(--font-geist-mono), ui-monospace, monospace;

  --color-bg-brand: #4f46e5;
  --color-bg-brand-hover: #4338ca;
  --color-bg-brand-subtle: #eef2ff;
  --color-text-brand: #4338ca;
  --color-border-focus: #6366f1;

  --color-bg-agent: #7c3aed;
  --color-bg-agent-subtle: #f5f3ff;
  --color-text-agent: #6d28d9;
  --color-border-agent: #ddd6fe;

  --color-bg-canvas: #fafafa;
  --color-bg-surface: #ffffff;
  --color-bg-subtle: #f4f4f5;
  --color-bg-muted: #e4e4e7;
  --color-bg-inverse: #18181b;

  --color-text-primary: #18181b;
  --color-text-secondary: #52525b;
  --color-text-muted: #71717a;
  --color-text-disabled: #a1a1aa;
  --color-text-inverse: #ffffff;

  --color-border-default: #e4e4e7;
  --color-border-strong: #d4d4d8;

  --color-bg-success-subtle: #ecfdf5;
  --color-text-success: #047857;
  --color-bg-warning-subtle: #fffbeb;
  --color-text-warning: #b45309;
  --color-bg-danger: #dc2626;
  --color-bg-danger-subtle: #fef2f2;
  --color-text-danger: #b91c1c;

  /* type: see the table above; one --text-<name> triple (size, --line-height, --font-weight) per row */
  --spacing: 0.25rem;

  --radius-sm: 0.25rem;
  --radius-md: 0.375rem;
  --radius-lg: 0.5rem;
  --radius-xl: 0.75rem;
  --radius-full: 9999px;

  --shadow-sm: 0 1px 2px 0 rgb(24 24 27 / 0.06);
  --shadow-md: 0 4px 12px 0 rgb(24 24 27 / 0.1);
  --shadow-lg: 0 12px 32px 0 rgb(24 24 27 / 0.16);
}
```

The type triples are abbreviated above for readability; `globals.css` is the complete, authoritative block.
Shadow offsets/opacities and overline tracking are estimates (Figma caption gives names only): DECISION, see ADR 0054.

## Rules

- No raw hex/rgb/hsl and no arbitrary Tailwind values (`[...]`) for colour, spacing, radius, type or shadow outside `@theme`.
  Missing value: add a token to `@theme` and record a DECISION.
- The AI Agent is always violet (`bg/agent`, `text/agent`) with the sparkle avatar. Never a human-style avatar.
- Pipeline stages (Planner, Architect, Implementer, Reviewer, Tester) are never assignees: they render as `PipelineStage`
  (status only), never as `Avatar`.
- Visible focus ring on every interactive element; inputs always have a label; `text/disabled` only on disabled controls.
- Viewport target 1440x900, must not break at 1280.
