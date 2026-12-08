# WS4 - Admin UI report

## Summary

The admin "AI provider" tab now configures `ClaudeCodeCli`: kind option, model suggestions, credential type radios,
write-only credential, optional max USD per call, no endpoint, help and privacy text, field errors for the new 400 codes and
the server message in the test result. The UI was not exercised in a browser (see Verification).

## Files

- `web/src/components/admin/AiProviderTab.tsx`, `web/src/components/admin/CredentialKindField.tsx` (new)
- `web/src/lib/api/aiProvider.ts` (new, pure form mapping), `web/src/lib/api/types.ts` (hooks in `admin.ts` need no change)
- `web/e2e/logic.spec.ts` (one import, three tests)
- `docs/design/components.md`, `docs/adr/0152-admin-form-for-claude-code-cli.md`

## Decisions implemented

C7, C2 (fields in the web types), A4 (field errors), A5 (messages shown as returned).

## Tests added

`claude code form maps credential kind and max usd`, `claude code form omits empty credential`,
`claude code form hides endpoint`.

## ADRs written

0152.

## Verification

| Command | Result |
|---|---|
| web `npm run lint`, `npm run typecheck`, `npm run build` | pass |
| `playwright test logic.spec.ts` | 146 passed. Run with a temporary config without `global-setup.ts`, which needs a running stack |
| raw-colour / arbitrary-value / `style={` grep on touched source files | no matches |
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2380 passed; Api 818 passed, 14 skipped |
| Browser / UI E2E, keyboard and screen reader check | NOT RUN: no compose stack in this task |

## DECISION items

- A stored credential counts for Claude Code only when saved for that kind with the same credential type; otherwise the form
  requires one (rejected: trusting `hasApiKey`).
- A typed credential is cleared when the kind or credential type changes (rejected: carrying it over).
- Max USD per call is a text input with a decimal keypad (rejected: a number input, which turns unreadable text into "no cap").
- `maxUsdPerCall` and `credentialKind` are sent only for Claude Code, so saving another kind clears the cap (rejected:
  resending a hidden value).
- Subscription token is the default credential type.
- The credential field label is "Credential" (rejected: a label repeating a radio's text).

## Requests for changes outside owned files

- Lead (breaks an existing test): `web/e2e/admin-ai-provider.spec.ts` expects the option text
  `Commercial (Available in a later iteration)`; the brief renames it to `Commercial API (Available in a later iteration)`.
- Lead: add ADR 0152 to `docs/adr/README.md`.
- Lead / WS2: `docs/api/modules/admin.yaml` says the test `message` is present only when `ok` is false and lists a fixed enum;
  the WS2 brief appends a success message. The contract needs that case. The UI shows it either way.
- WS5: form labels are "Provider" (value `ClaudeCodeCli`), "Model", radios "Subscription token (claude setup-token)" /
  "Console API key", "Credential" (match exactly), "Max USD per call (optional)", "Max tokens per run".
