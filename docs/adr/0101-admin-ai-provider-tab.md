# ADR 0101 - Admin AI provider tab

- Status: Accepted
- Date: 2026-11-24
- Implements: O10, C15, C16, C17 of task 3.5a (`docs/orchestration/ai-provider-ollama/contract.md`)
- Relates to: [0078](0078-code-only-admin-ui-from-the-design-system.md), [0096](0096-activity-model-cost-and-pricing-port.md)

## Context

GetAiProvider, ConfigureAiProvider and TestAiProvider exist in the contract. The admin page had a disabled "AI provider" tab. No Figma
frame exists (ADR 0078: the admin UI is code-only, built from tokens and the existing components).

## Decision

- **States.** Loading; error with Retry; empty (404 `Agents.ProviderNotConfigured` resolves to `null`, never an error) showing the form
  prefilled for Ollama (`http://ollama:11434`) with "No provider configured yet"; saved (form filled, "Last saved ... by ..."). The form is
  keyed by `updatedAt`, so it resets to the stored values after each save.
- **Kind.** Ollama is enabled. Commercial is visible and disabled with "Available in a later iteration" (one constant flips it in phase 2;
  the write-only API key field and its "A key is stored" hint are already built behind the kind). A stored Commercial config stays selectable.
- **Validation.** Client-side: model required, max tokens a positive integer, endpoint absolute http/https with the text of
  `Agents.EndpointInvalid`. Server errors come back through `toProblemView` (fields) and the shared StatusMessage region (success, failures).
  An empty API key field is not sent, which keeps the stored key.
- **Test semantics.** "Test connection" runs TestAiProvider against the SAVED configuration (a hint says so) and is disabled until one
  exists. It is a mutation, never cached, and its result is cleared by a save. While it runs, the button is busy and a message explains a local
  model can take up to a minute. The result is inline in a `role="status"` / `aria-live="polite"` region: ok -> "Connected to <model> in <n> ms";
  `ok: false` -> the server's fixed sanitized `message` (never reworded); 429 -> the problem title.
- **No model listing.** Ollama exposes `/api/tags`, but a listing endpoint would add a second SSRF surface and a contract operation for phase 1;
  the model is a text input with examples (`qwen2.5:3b`, `qwen2.5:0.5b`, `llama3.2:3b`). Alternative rejected: a select filled from the server.
- **Timeline chip.** The agent chip shows `model · n tokens · cost`, each part only when present; cost 0 reads `local` (an Ollama call is free;
  "$0.0000" would look like a priced call), positive costs show four decimals, null or absent nothing.

## Consequences

Phase 2 enables Commercial by flipping one constant. The tab has no unit tests of its own; WS5 covers it end to end.
