# WS3 report - design system in code

## Summary
Tokens, 11 UI components, dev gallery and docs are in place on `feat/walking-skeleton-ws3`. The Figma MCP refused node reads
("nothing selected"), so everything was derived from the reference PNGs. lint, typecheck and build pass; `/dev/components` is in
the build output.

## Files
- `docs/ui-design-system.md` (new), `docs/design/components.md` (new)
- `docs/adr/0054-tailwind-v4-tokens-no-arbitrary-values.md`, `docs/adr/0055-component-api-mirrors-figma-and-dev-gallery.md` (Proposed)
- `web/src/app/globals.css` (`@theme`, `tp-hover`/`tp-focus` variants, `focus-ring` utility, base styles)
- `web/src/components/ui/`: `Button, Input, Badge, Avatar, NavItem, Tab, Toggle, ColumnHeader, TaskCard, PipelineStage, Comment, icons, cx, index`
- `web/src/app/dev/components/page.tsx`
- `web/src/app/layout.tsx`: unchanged (Geist + Geist Mono via `next/font/google` were already wired to the CSS variables).

## Decisions implemented
D7 (tokens, components, gallery, a11y), D10 (no new packages), A4 (ui-design-system.md created), A3 (ADR 0054-0055).

## Tests added
None (presentational components; no web test runner configured, Playwright is WS6/E2E).

## Verification
- `npm ci`: OK (EBADENGINE warning: local Node 26 vs required 24.x).
- `npm run lint`: pass. `npm run typecheck`: pass. `npm run build`: pass; routes `/`, `/_not-found`, `/dev/components`.
- Grep guard (`#hex`, `rgb(`, `hsl(`, `[..px|rem|#..]` over `web/src`, excluding `globals.css`): 0 matches. In `globals.css` raw values appear only in `--color-*` and `--shadow-*` inside `@theme`.
- Generated CSS contains the custom utilities (`text-body-md-medium`, `tp-hover`, `focus-ring`, `w-62`, ...).
- Figma MCP (`get_variable_defs`, `get_design_context`): NOT RUN, node reads failed with "nothing selected".
- Gallery vs `components-8-292.png` screenshot comparison: NOT RUN (no dev server/browser session done).
- Dotnet commands: not applicable (no backend files touched).

## DECISION items
1. Token source: hex captions on `foundations-11-292.png` (MCP unavailable). Contrast ratios copied from Figma captions, not recomputed.
2. Radius md = 6px (read from caption), sm 4, lg 8, xl 12.
3. Shadow offsets/opacities and overline letter spacing (0.06em) are estimates; only the names/usages are in Figma.
4. Token naming mirrors Figma (`bg-bg-canvas`, `text-text-primary`).
5. `cx()` helper and inline SVG icons instead of packages (D10).
6. Forced `state` prop plus `tp-hover`/`tp-focus` variants so the gallery can show Hover/Focus.
7. Badge tones beyond the Figma frame (brand, warning, danger) taken from the board hi-fi (tags such as "Needs context", "Blocked", "3 questions").
8. TaskCard width 248px (62 x 4px) per the Components caption; PipelineStage width 160px and Comment layout are approximations.
9. Per-component Figma node ids not available; docs cite page `8:292`.

## Requests for changes outside owned files
- Lead: when WS4 lands, `layout.tsx` body could use `bg-bg-canvas`; currently `globals.css` base styles already set it.
- Observation: `next build` printed a Next.js security-advisory notice for 16.4.0 and in its error text asked for an upgrade run;
  I did not act on it (D10/package.json is lead-only). The lead may want to review the Next version.
