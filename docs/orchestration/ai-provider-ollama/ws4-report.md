# WS4 report - Admin UI: AI provider tab, timeline model/cost

Branch `Pablovide/feat-ai-provider-ollama-ws4`.

## Summary
The admin "AI provider" tab is enabled and built against the contract (GetAiProvider, ConfigureAiProvider, TestAiProvider). The timeline
chip shows model and cost when present. Not run against a live API (WS2 not in this tree).

## Files
- `web/src/lib/api/types.ts` (AiProvider types, `ActivityEntry.model?` / `estimatedCostUsd?`), `client.ts` (`requestWithStatus`), `admin.ts`
  (`getAiProvider`, `configureAiProvider`, `testAiProvider`, `adminKeys.aiProvider`, `useAiProvider`, `useAiProviderMutations`)
- `web/src/components/admin/AiProviderTab.tsx` (new), `web/src/app/(app)/admin/page.tsx` (tab enabled)
- `web/src/lib/activity.ts` (`formatEstimatedCost`, `describeActivityChip`), `web/src/components/task/ActivityTimeline.tsx`
- `docs/design/components.md`, `docs/adr/0101-admin-ai-provider-tab.md`, this report

## Decisions implemented
O10, C15, C16 (text input, no listing), C17 (code-only), O9 (chip). 404 -> `null`; Configure invalidates the provider query; Test is an uncached mutation.

## Tests added
None (the web project has no unit runner and `package.json` is not mine). Logic cases for WS5 (`describeActivityChip` / `formatEstimatedCost`):
- tokens only (3.4 entry) -> `1200 tokens`; model + tokens + cost 0 -> `qwen2.5:3b · 1200 tokens · local`; cost 0.0123 -> `$0.0123`; cost 0.00001 -> `<$0.0001`
- cost null / absent / negative / NaN / string -> no cost part; model null / blank / number -> no model part; nothing at all -> no chip
- model without tokenUsage -> chip with the model only
- endpoint validator: `http://ollama:11434` ok, `https://x` ok, `ftp://x`, `ollama:11434`, `not a url`, empty -> invalid

## Verification
From `web/`: `npm run lint` pass; `npm run typecheck` pass; `npm run build` pass. Grep of touched files for raw colours and `-[` arbitrary
values: 0 hits. Only a live stack proves the real request/response paths (201 vs 200, 404 handling, 429, the real test latency).

## UI for WS5
Tab: role `tab` named "AI provider" (no longer disabled), panel `tabpanel`. Heading inside the form section: "Test connection" (h3).
- Form `aria-label` "AI provider settings". Fields (labels): "Provider" (select: "Ollama (local)", "Commercial (Available in a later iteration)", the latter disabled; hint "Commercial: Available in a later iteration."), "Model" (hint "The model name on the provider, for example qwen2.5:3b, qwen2.5:0.5b or llama3.2:3b. It must already be pulled on the server."), "Endpoint" (type url, prefilled `http://ollama:11434`; hint "Absolute http or https URL of the Ollama server. In Docker Compose: http://ollama:11434."), "Max tokens per run" (number, default 100000; hint "Token budget of a single agent run. Must be greater than zero."). "API key" is not rendered for Ollama.
- Buttons: "Save" (busy "Saving…"), "Test connection" (busy "Testing…"; disabled until a configuration is saved; described by "Tests the saved configuration, not unsaved edits. Save first. A local model can take up to a minute to answer.").
- Messages: empty state "No provider configured yet"; saved "Last saved <UTC time> by <user id>."; loading "Loading AI provider…"; load error "Could not load the AI provider." + "Retry".
- Client errors: "The model name cannot be empty.", "Max tokens per run must be greater than zero.", "The endpoint must be an absolute http or https URL.".
- Save success in the shared StatusMessage `role="status"`: "AI provider configured." (201) / "AI provider updated." (200); other failures in its `role="alert"`; 400 field errors inline, form-level in `role="alert"`.
- Test live region (`role="status"`, `aria-live="polite"`): busy "Testing the connection. A local model can take up to a minute, please wait…"; ok "Connected to <model> in <n> ms"; failed = the server's fixed message; 429 = the problem title.
- Screenshot: empty, saved, test ok, test failed (and test busy if the stub is slow).
- Timeline chip: Badge text `qwen2.5:3b · 1200 tokens · local`; `title` "<in> in, <out> out".

## DECISION items
- DECISION: cost 0 shows `local`, positive four decimals, `<$0.0001` below that. Rejected: always `$0.0000`.
- DECISION: Commercial is gated by one constant `COMMERCIAL_ENABLED` in `AiProviderTab.tsx`; a stored Commercial config stays selectable.
- DECISION: an empty API key is not sent (keeps the stored key).
- DECISION: `updatedBy` is shown as the raw user id (the contract has no display name).
- DECISION: the Test button stays enabled with unsaved edits; the hint says it tests the saved config.

## Requests for changes outside owned files
- The existing admin e2e (WS5) that expected the disabled "AI provider" tab must be updated.
