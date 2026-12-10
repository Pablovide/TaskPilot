import type { AiProvider, ConfigureAiProviderRequest, CredentialKind, ProviderKind } from "./types";

// Pure form -> contract mapping of the admin "AI provider" tab (ADR 0152). Type imports only, so e2e/logic.spec.ts can load it.

export interface AiProviderFormValues {
  kind: ProviderKind;
  model: string;
  endpoint: string;
  maxTokens: string;
  /** Write-only credential: API key or OAuth token. */
  apiKey: string;
  credentialKind: CredentialKind;
  /** Text of the optional "Max USD per call" field; empty means no cap. */
  maxUsd: string;
}

/** Only the CLI provider refuses an endpoint (`Agents.EndpointNotAllowed`). */
export const usesEndpoint = (kind: ProviderKind) => kind !== "ClaudeCodeCli";

/** A plain positive decimal (point as separator), or empty for "no cap". */
export function isValidMaxUsd(text: string): boolean {
  const raw = text.trim();
  return raw === "" || (/^(\d+(\.\d*)?|\.\d+)$/.test(raw) && Number(raw) > 0);
}

/**
 * Whether leaving the credential empty keeps one that fits the form's choice.
 * DECISION: for the CLI the stored credential counts only when it was saved for the CLI with the same credential type; a key of
 * another kind or type would reach the CLI under the wrong variable. Rejected: trusting `hasApiKey` alone.
 */
export function hasStoredCredential(provider: AiProvider | null, kind: ProviderKind, credentialKind: CredentialKind): boolean {
  if (!provider?.hasApiKey) return false;
  return kind !== "ClaudeCodeCli" || (provider.kind === kind && provider.credentialKind === credentialKind);
}

/** The body of ConfigureAiProvider for validated form values. */
export function toConfigureRequest(values: AiProviderFormValues): ConfigureAiProviderRequest {
  const endpoint = values.endpoint.trim();
  const maxUsd = values.maxUsd.trim();
  return {
    kind: values.kind,
    model: values.model.trim(),
    endpoint: usesEndpoint(values.kind) && endpoint !== "" ? endpoint : null,
    // Write-only: an empty field means "keep the stored one" (not sent). Never sent for Ollama.
    ...(values.kind !== "Ollama" && values.apiKey !== "" ? { apiKey: values.apiKey } : {}),
    maxTokensPerRun: Number(values.maxTokens),
    ...(values.kind === "ClaudeCodeCli"
      ? { credentialKind: values.credentialKind, maxUsdPerCall: maxUsd === "" ? null : Number(maxUsd) }
      : {}),
  };
}
