import { useId } from "react";
import { cx } from "@/components/ui";
import type { CredentialKind } from "@/lib/api/types";

const OPTIONS: ReadonlyArray<{ value: CredentialKind; label: string }> = [
  { value: "OAuthToken", label: "Subscription token (claude setup-token)" },
  { value: "ApiKey", label: "Console API key" },
];

interface CredentialKindFieldProps {
  value: CredentialKind;
  onChange: (value: CredentialKind) => void;
  error?: string;
}

/** Credential type of the Claude Code (CLI) provider: a native radio group with the help for both credentials (ADR 0152). */
export function CredentialKindField({ value, onChange, error }: CredentialKindFieldProps) {
  const id = useId();
  const helpId = `${id}-help`;
  const errorId = `${id}-error`;
  return (
    <fieldset aria-describedby={error ? `${errorId} ${helpId}` : helpId} className="flex min-w-0 max-w-md flex-col gap-2 border-0 p-0">
      <legend className="mb-1 text-caption-medium text-text-secondary">Credential type</legend>
      {OPTIONS.map((option) => (
        <label
          key={option.value}
          className={cx(
            "flex cursor-pointer items-center gap-2 rounded-md border px-3 py-2 text-body-md has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-border-focus",
            value === option.value ? "border-border-focus bg-bg-brand-subtle text-text-primary" : "border-border-strong text-text-secondary",
          )}
        >
          <input type="radio" name="credentialKind" value={option.value} checked={value === option.value} onChange={() => onChange(option.value)} />
          {option.label}
        </label>
      ))}
      {error ? (
        <p id={errorId} className="text-caption text-text-danger">
          {error}
        </p>
      ) : null}
      <div id={helpId} className="flex flex-col gap-1 text-caption text-text-muted">
        <p>
          Subscription token: run <code>claude setup-token</code> on a computer signed in to your Claude subscription and paste the token.
          Console API key: create one in the Anthropic Console (console.anthropic.com).
        </p>
        <p>While this provider is active, task text, comments and repository context are sent to Anthropic.</p>
      </div>
    </fieldset>
  );
}
