"use client";

import { useRef, useState, type FormEvent } from "react";
import { Button, Input } from "@/components/ui";
import { FormMessage } from "@/components/common/FormMessage";
import { Select } from "@/components/common/Select";
import { useStatusMessage } from "@/components/common/StatusMessage";
import { formatAbsoluteTime } from "@/lib/activity";
import { useAiProvider, useAiProviderMutations } from "@/lib/api/admin";
import { hasStoredCredential, isValidMaxUsd, toConfigureRequest, usesEndpoint, type AiProviderFormValues as Values } from "@/lib/api/aiProvider";
import { ApiError } from "@/lib/api/client";
import { describeWriteError, toProblemView } from "@/lib/api/problem";
import type { AiProvider, AiProviderTestResult, ProviderKind } from "@/lib/api/types";
import { CredentialKindField } from "./CredentialKindField";

export const DEFAULT_OLLAMA_ENDPOINT = "http://ollama:11434";
/** Same text as the server's `Agents.EndpointInvalid` (review 1, R1-01). */
export const ENDPOINT_INVALID = "The endpoint must be an absolute http or https URL without credentials, query or fragment.";
/** Same text as the server's `Agents.ModelInvalid` (R1-10). */
export const MODEL_INVALID = "The model name cannot contain control characters.";

// C0/C1 controls, DEL and the line/paragraph separators (the server refuses the same set).
const CONTROL_CHARS = /[\u0000-\u001f\u007f-\u009f\u2028\u2029]/;
export const MAX_TOKENS_INVALID = "Max tokens per run must be greater than zero.";
export const MODEL_REQUIRED = "The model name cannot be empty.";
export const COMMERCIAL_LATER = "Available in a later iteration";
/** Same texts as the server's `Agents.MaxUsdInvalid` and `Agents.ApiKeyRequired`. */
export const MAX_USD_INVALID = "Max USD per call must be greater than zero.";
export const CREDENTIAL_REQUIRED = "This provider requires a credential (an API key or token).";
const CLAUDE_MODELS = ["sonnet", "opus", "haiku"];

// DECISION: phase 1 flag. Phase 2 of task 3.5a flips this to true; the Commercial path (API key field) is already built behind the kind.
const COMMERCIAL_ENABLED = false;

/** Absolute http/https only (the same rule as the server). */
export function isValidEndpoint(value: string): boolean {
  const raw = value.trim();
  // Checked on the raw text: `new URL` drops tabs/newlines and an empty `?` or `#` (R1-01).
  if (CONTROL_CHARS.test(raw) || raw.includes("?") || raw.includes("#")) return false;
  try {
    const url = new URL(raw);
    if (url.username !== "" || url.password !== "") return false;
    return url.protocol === "http:" || url.protocol === "https:";
  } catch {
    return false;
  }
}

const FIELDS = ["kind", "model", "endpoint", "credentialKind", "apiKey", "maxUsdPerCall", "maxTokensPerRun"] as const;

function initialValues(provider: AiProvider | null): Values {
  if (!provider) {
    return { kind: "Ollama", model: "", endpoint: DEFAULT_OLLAMA_ENDPOINT, maxTokens: "100000", apiKey: "", credentialKind: "OAuthToken", maxUsd: "" };
  }
  return {
    kind: provider.kind,
    model: provider.model,
    // The CLI provider has no endpoint: switching back to Ollama starts from the default.
    endpoint: provider.endpoint ?? (provider.kind === "Commercial" ? "" : DEFAULT_OLLAMA_ENDPOINT),
    maxTokens: String(provider.maxTokensPerRun),
    apiKey: "",
    credentialKind: provider.credentialKind ?? "OAuthToken",
    maxUsd: provider.maxUsdPerCall == null ? "" : String(provider.maxUsdPerCall),
  };
}

function validate(v: Values, credentialStored: boolean): Record<string, string> {
  const errors: Record<string, string> = {};
  if (v.model.trim() === "") errors.model = MODEL_REQUIRED;
  else if (CONTROL_CHARS.test(v.model)) errors.model = MODEL_INVALID;
  const tokens = Number(v.maxTokens);
  if (v.maxTokens.trim() === "" || !Number.isInteger(tokens) || tokens <= 0) errors.maxTokensPerRun = MAX_TOKENS_INVALID;
  if (v.kind === "Ollama" && v.endpoint.trim() === "") errors.endpoint = ENDPOINT_INVALID;
  else if (usesEndpoint(v.kind) && v.endpoint.trim() !== "" && !isValidEndpoint(v.endpoint)) errors.endpoint = ENDPOINT_INVALID;
  if (v.kind === "ClaudeCodeCli") {
    if (v.apiKey.trim() === "" && !credentialStored) errors.apiKey = CREDENTIAL_REQUIRED;
    if (!isValidMaxUsd(v.maxUsd)) errors.maxUsdPerCall = MAX_USD_INVALID;
  }
  return errors;
}

function TestResult({ result, error }: { result?: AiProviderTestResult; error?: string }) {
  if (error) return <p className="text-body-md text-text-danger">{error}</p>;
  if (!result) return null;
  return result.ok ? (
    <>
      <p className="text-body-md text-text-success">
        Connected to {result.model} in {result.latencyMs} ms
      </p>
      {result.message ? <p className="text-body-md text-text-muted">{result.message}</p> : null}
    </>
  ) : (
    <p className="text-body-md text-text-danger">{result.message ?? "The connection test failed."}</p>
  );
}

function ProviderForm({ provider }: { provider: AiProvider | null }) {
  const { configure, test } = useAiProviderMutations();
  const status = useStatusMessage();
  const formRef = useRef<HTMLFormElement>(null);
  const [values, setValues] = useState<Values>(() => initialValues(provider));
  // The stored configuration the fields were built from (R1-06): a newer one saved elsewhere resets a clean form, or is flagged on a
  // dirty one, instead of being silently overwritten by the next Save.
  const [base, setBase] = useState(() => ({ updatedAt: provider?.updatedAt ?? null, values: initialValues(provider) }));
  const [changedElsewhere, setChangedElsewhere] = useState(false);
  const [clientErrors, setClientErrors] = useState<Record<string, string>>({});
  const set = <K extends keyof Values>(key: K, value: Values[K]) => setValues((v) => ({ ...v, [key]: value }));

  const storedAt = provider?.updatedAt ?? null;
  if (storedAt !== base.updatedAt && !configure.isPending) {
    // State adjustment during render (no effect, no paint with stale fields). Our own save updates `base` in its onSuccess.
    const dirty = JSON.stringify(values) !== JSON.stringify(base.values);
    const next = initialValues(provider);
    setBase({ updatedAt: storedAt, values: next });
    if (dirty) setChangedElsewhere(true);
    else setValues(next);
  }

  function reloadStored() {
    setValues(base.values);
    setClientErrors({});
    setChangedElsewhere(false);
  }

  // A validation problem shows in the form; any other failure only in the toast (R1-11b: announced once).
  const serverProblem =
    configure.isError && describeWriteError(configure.error).kind === "validation" ? toProblemView(configure.error, FIELDS) : undefined;
  const saving = configure.isPending;
  const fieldError = (name: string) => clientErrors[name] ?? serverProblem?.fields[name];
  const isOllama = values.kind === "Ollama";
  const isClaude = values.kind === "ClaudeCodeCli";
  const keyStored = hasStoredCredential(provider, values.kind, values.credentialKind);

  function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (configure.isPending) return;
    const errors = validate(values, keyStored);
    setClientErrors(errors);
    const firstInvalid = FIELDS.find((name) => errors[name]);
    if (firstInvalid) {
      // R1-11a: focus the first invalid field so its error is announced.
      formRef.current?.querySelector<HTMLElement>(`[name="${firstInvalid}"]`)?.focus();
      return;
    }
    configure.mutate(
      toConfigureRequest(values),
      {
        onSuccess: ({ created, provider: saved }) => {
          test.reset();
          // The form stays mounted (focus and this callback survive the save, F2/F3): reset it to the stored values here.
          const next = initialValues(saved);
          setValues(next);
          setBase({ updatedAt: saved.updatedAt, values: next });
          setChangedElsewhere(false);
          setClientErrors({});
          status.show(created ? "AI provider configured." : "AI provider updated.", { tone: "success" });
        },
        onError: (error) => {
          const w = describeWriteError(error);
          if (w.kind !== "validation") status.show(w.message, { tone: "danger" });
        },
      },
    );
  }

  const testError = test.isError
    ? test.error instanceof ApiError && test.error.status === 429
      ? test.error.title
      : describeWriteError(test.error).message
    : undefined;

  return (
    <div className="flex max-w-xl flex-col gap-6">
      <form ref={formRef} onSubmit={onSubmit} noValidate className="flex flex-col gap-4" aria-label="AI provider settings">
        {provider ? (
          <p className="text-caption text-text-muted">
            {/* R1-15: no "by <user id>" until the contract carries the author's display name. */}
            Last saved {formatAbsoluteTime(provider.updatedAt)}.
          </p>
        ) : (
          <p className="text-body-md text-text-muted">No provider configured yet</p>
        )}
        {changedElsewhere ? (
          <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
            <span>The AI provider was changed elsewhere. Reload to see the saved values before saving.</span>
            <Button variant="secondary" onClick={reloadStored}>
              Reload
            </Button>
          </div>
        ) : null}
        <Select
          label="Provider"
          name="kind"
          className="max-w-md"
          value={values.kind}
          // A typed credential never follows a change of provider.
          onChange={(e) => setValues((v) => ({ ...v, kind: e.target.value as ProviderKind, apiKey: "" }))}
          error={fieldError("kind")}
          hint={COMMERCIAL_ENABLED ? undefined : `Commercial API: ${COMMERCIAL_LATER}.`}
        >
          <option value="Ollama">Ollama (local)</option>
          <option value="ClaudeCodeCli">Claude Code (CLI)</option>
          <option value="Commercial" disabled={!COMMERCIAL_ENABLED && values.kind !== "Commercial"}>
            {COMMERCIAL_ENABLED || values.kind === "Commercial" ? "Commercial API" : `Commercial API (${COMMERCIAL_LATER})`}
          </option>
        </Select>
        <Input
          label="Model"
          name="model"
          autoComplete="off"
          required
          maxLength={200}
          className="w-full max-w-md"
          readOnly={saving}
          value={values.model}
          onChange={(e) => set("model", e.target.value)}
          error={fieldError("model")}
          list={isClaude ? "ai-provider-claude-models" : undefined}
          hint={
            isClaude
              ? "An alias (sonnet, opus, haiku) or a full model name."
              : "The model name on the provider, for example qwen2.5:3b, qwen2.5:0.5b or llama3.2:3b. It must already be pulled on the server."
          }
        />
        {isClaude ? (
          <>
            <datalist id="ai-provider-claude-models">
              {CLAUDE_MODELS.map((name) => (
                <option key={name} value={name} />
              ))}
            </datalist>
            <CredentialKindField
              value={values.credentialKind}
              onChange={(credentialKind) => {
                if (!saving) setValues((v) => ({ ...v, credentialKind, apiKey: "" }));
              }}
              error={fieldError("credentialKind")}
            />
          </>
        ) : null}
        {usesEndpoint(values.kind) ? (
          <Input
            label={isOllama ? "Endpoint" : "Endpoint (optional)"}
            name="endpoint"
            type="url"
            autoComplete="off"
            required={isOllama}
            maxLength={2048}
            className="w-full max-w-md"
            readOnly={saving}
            value={values.endpoint}
            onChange={(e) => set("endpoint", e.target.value)}
            error={fieldError("endpoint")}
            hint={isOllama ? "Absolute http or https URL of the Ollama server. In Docker Compose: http://ollama:11434." : undefined}
          />
        ) : null}
        {isOllama ? null : (
          <Input
            label={isClaude ? "Credential" : "API key"}
            name="apiKey"
            type="password"
            autoComplete="new-password"
            maxLength={2000}
            className="w-full max-w-md"
            readOnly={saving}
            value={values.apiKey}
            onChange={(e) => set("apiKey", e.target.value)}
            error={fieldError("apiKey")}
            hint={
              isClaude
                ? keyStored
                  ? "A credential is stored. Leave this empty to keep it, or type a new one to replace it. Stored encrypted, never shown again."
                  : "Required. Stored encrypted, never shown again."
                : keyStored
                  ? "A key is stored. Leave this empty to keep it, or type a new one to replace it."
                  : "Required the first time. Stored encrypted and never shown again."
            }
          />
        )}
        {isClaude ? (
          // DECISION: a text input with a decimal keypad. A number input reports "" for unreadable text, which would silently drop the cap.
          <Input
            label="Max USD per call (optional)"
            name="maxUsdPerCall"
            inputMode="decimal"
            autoComplete="off"
            className="w-full max-w-md"
            readOnly={saving}
            value={values.maxUsd}
            onChange={(e) => set("maxUsd", e.target.value)}
            error={fieldError("maxUsdPerCall")}
            hint="Stops a single call that would cost more. Use a point for decimals; leave empty for no cap."
          />
        ) : null}
        <Input
          label="Max tokens per run"
          name="maxTokensPerRun"
          type="number"
          inputMode="numeric"
          min={1}
          step={1}
          required
          className="w-full max-w-md"
          readOnly={saving}
          value={values.maxTokens}
          onChange={(e) => set("maxTokens", e.target.value)}
          error={fieldError("maxTokensPerRun")}
          hint="Token budget of a single agent run. Must be greater than zero."
        />
        <FormMessage message={serverProblem?.form} />
        <div>
          {/* aria-disabled, not disabled: a disabled button loses keyboard focus while saving (F3); onSubmit ignores repeats. */}
          <Button type="submit" aria-disabled={saving}>
            {saving ? "Saving…" : "Save"}
          </Button>
        </div>
      </form>

      <section aria-labelledby="ai-provider-test-heading" className="flex flex-col gap-2 border-t border-border-default pt-4">
        <h3 id="ai-provider-test-heading" className="text-heading-sm text-text-primary">
          Test connection
        </h3>
        <p id="ai-provider-test-hint" className="text-caption text-text-muted">
          Tests the saved configuration, not unsaved edits. Save first. {provider?.kind === "ClaudeCodeCli" ? "It" : "A local model"} can take up to a
          minute to answer.
        </p>
        <div>
          {/* R1-07: aria-disabled while testing keeps keyboard focus on the button (as Save, F3). */}
          <Button
            variant="secondary"
            aria-describedby="ai-provider-test-hint"
            disabled={!provider}
            aria-disabled={test.isPending}
            onClick={() => {
              if (!test.isPending) test.mutate();
            }}
          >
            {test.isPending ? "Testing…" : "Test connection"}
          </Button>
        </div>
        <div role="status" aria-live="polite" aria-atomic="true" className="min-h-6">
          {test.isPending ? (
            <p className="text-body-md text-text-muted">
              Testing the connection. {provider?.kind === "ClaudeCodeCli" ? "This" : "A local model"} can take up to a minute, please wait…
            </p>
          ) : (
            <TestResult result={test.data} error={testError} />
          )}
        </div>
      </section>
    </div>
  );
}

/** Admin "AI provider" tab (O10): configure the installation-wide provider and test the saved configuration. */
export function AiProviderTab() {
  const { data, isPending, error, refetch } = useAiProvider();
  if (isPending) {
    return (
      <p role="status" className="text-body-md text-text-muted">
        Loading AI provider…
      </p>
    );
  }
  if (error) {
    return (
      <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
        <span>Could not load the AI provider.</span>
        <Button variant="secondary" onClick={() => void refetch()}>
          Retry
        </Button>
      </div>
    );
  }
  // Not keyed by the saved timestamp: a remount on save dropped the success message and the focus (review of WS5, F2/F3).
  return <ProviderForm provider={data} />;
}
