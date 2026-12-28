# WS4 - Web (agent: Claude Code)

Read `docs/orchestration/git-delivery/shared-rules.md`, `contract.md` (G2, G3, G7, G8, C6, C9, C12) and `ws0-report.md` (fields, errors) first; they are part of this brief. Then `docs/ui-design-system.md`,
`docs/design/components.md`, ADRs 0078, 0111. No ADR.

## You OWN

- `web/src/**` except `globals.css`; `web/e2e/logic.spec.ts`; `docs/design/components.md`; `ws4-report.md`. Not the other specs, the fixtures or `web/e2e/support.ts` (WS5).

## Work

1. G8 in full. One text per failure code (C12) in one place; an unknown code gets a general sentence. Texts say what the user can do next.
2. Settings switch: which token permissions this host needs, the CI warning, disabled with the reason without a stored token. It is part of the repository form and is saved with it; the state after a URL
   change or a removed token matches the API (off).
3. Links to a pull request: only an https URL whose host is the link's host; anything else is shown as text. `target="_blank" rel="noopener noreferrer"`.
4. On the card the chip is a link inside a draggable card: it must not start a drag or open the task, and it needs a name for screen readers.
5. The `git apply` text only without a pushed commit; the download always.
6. Hand-over dialog: the sentence of G2 follows the branch the user types; the default branch is refused in the dialog too; the "syncing" refusal shows the state of the sync and refreshes.
7. With push off every screen is as before, except the switch in the settings.
8. Timeline lines for the two new types.

## Tests (in `logic.spec.ts`, named by behaviour)

Delivery line for each status and each failure code; unknown status and code; retry button visibility; polling stops on final states; `git apply` visibility; pull request link rules (http, other host, javascript:);
chip label; hand-over sentence for push on, push off, existing branch, default branch; settings help per host; timeline sentences; every existing case unchanged.
Check the settings, the panel, the card and the dialog once in a browser with mocked answers at 1440 and 1280 (throwaway script, no compose stack) and report what you saw.
