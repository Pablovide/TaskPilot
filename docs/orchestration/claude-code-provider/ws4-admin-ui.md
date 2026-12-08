# WS4 - Admin UI (agent: Claude Code)

Read `shared-rules.md`, `contract.md` (C7, C2 fields, A4, A5), `docs/ui-design-system.md`, `docs/design/components.md`, then
`web/src/components/admin/AiProviderTab.tsx`, `web/src/lib/api/**` (admin AI types and hooks) and the existing admin specs.
Branch from the integrated WS0. Report: `ws4-report.md`.

## Owns

- `web/src/components/admin/AiProviderTab.tsx` (and small new components under `web/src/components/admin/` if needed): kind
  options Ollama / "Claude Code (CLI)" / "Commercial API" (disabled, "Available in a later iteration"); for Claude Code: model
  input with a datalist (`sonnet`, `opus`, `haiku`, free text), credential type radio group ("Subscription token (claude
  setup-token)" / "Console API key"), write-only credential field with the stored state and "Stored encrypted, never shown
  again", optional "Max USD per call" (number > 0), max tokens per run; endpoint hidden for Claude Code; help text: how to get
  each credential and that task text, comments and repository context are sent to Anthropic while this provider is active.
  Field errors for the new 400 codes; Test connection shows the returned message.
- `web/src/lib/api/**` types and hooks for `credentialKind`, `maxUsdPerCall`, `ProviderKind` "ClaudeCodeCli".
- `docs/design/components.md` rows; ADR 0152 (admin form for ClaudeCodeCli).
- Logic tests in `web/e2e/logic.spec.ts` (owned lines only) for any pure helper you add (e.g. form -> request mapping):
  `claude code form maps credential kind and max usd`, `claude code form omits empty credential`,
  `claude code form hides endpoint`.

## Rules

Tokens only (no raw colours, no arbitrary values, no `style={}`), labels and `aria-describedby` for help and errors, radio group
with a legend, keyboard operable, live region for the test result. Raw-colour / arbitrary-value grep: zero in touched files.

## Done when

`npm run lint`, `npm run typecheck`, `npm run build`, logic.spec green; report lists the tests and the ADR.
