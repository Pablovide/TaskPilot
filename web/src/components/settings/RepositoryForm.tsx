"use client";

import { useId, useRef, useState, type FormEvent } from "react";
import { FormMessage } from "@/components/common/FormMessage";
import { Button, Input } from "@/components/ui";
import { ApiError } from "@/lib/api/client";
import { describeWriteError, toProblemView, type ProblemView } from "@/lib/api/problem";
import type { RepositoryLink, RepositoryLinkRequest } from "@/lib/api/types";
import { checkRepositoryUrl } from "./repositoryUrl";

export const BRANCH_REQUIRED = "Enter the default branch.";
export const TOKEN_NOTE = "Stored encrypted, never shown again.";

/** Server field names, in focus order. */
const FIELDS = ["url", "defaultBranch", "credentials"] as const;
type Field = (typeof FIELDS)[number];

interface Values {
  url: string;
  defaultBranch: string;
  token: string;
  removeToken: boolean;
}

function validate(v: Values): Partial<Record<Field, string>> {
  const errors: Partial<Record<Field, string>> = {};
  const url = checkRepositoryUrl(v.url);
  if (!url.ok) errors.url = url.error;
  if (v.defaultBranch.trim() === "") errors.defaultBranch = BRANCH_REQUIRED;
  return errors;
}

/** An empty token is not sent: on update that keeps the stored one while the host stays. `null` removes it (projects.yaml). */
function toRequest(v: Values, editing: boolean): RepositoryLinkRequest {
  const base = { url: v.url.trim(), defaultBranch: v.defaultBranch.trim() };
  if (editing && v.removeToken) return { ...base, credentials: null };
  const token = v.token.trim();
  return token === "" ? base : { ...base, credentials: token };
}

/** Field errors of a 400. A repository or branch code that arrives without `errors` still lands on its field. */
function validationProblem(error: unknown): ProblemView | undefined {
  if (describeWriteError(error).kind !== "validation") return undefined;
  const view = toProblemView(error, FIELDS);
  if (Object.keys(view.fields).length === 0 && error instanceof ApiError) {
    const message = error.detail ?? error.title;
    if (error.code?.startsWith("Projects.Repository")) return { fields: { url: message } };
    if (error.code === "Common.BranchNameInvalid") return { fields: { defaultBranch: message } };
  }
  return view;
}

export interface RepositoryFormProps {
  /** The current link when editing; null for the Link form. */
  link: RepositoryLink | null;
  pending: boolean;
  /** The failed mutation's error, if any. */
  error: unknown;
  /** The caller runs the mutation and calls `onFailure` so the form can focus the first field the server refused. */
  onSubmit: (body: RepositoryLinkRequest, onFailure: (error: unknown) => void) => void;
  onCancel?: () => void;
}

/** One form for Link and Edit (G11). Client checks first, then the server's 400 on the same fields. */
export function RepositoryForm({ link, pending, error, onSubmit, onCancel }: RepositoryFormProps) {
  const editing = link !== null;
  const formRef = useRef<HTMLFormElement>(null);
  const tokenId = useId();
  const [values, setValues] = useState<Values>(() => ({
    url: link?.url ?? "",
    defaultBranch: link?.defaultBranch ?? "main",
    token: "",
    removeToken: false,
  }));
  const [clientErrors, setClientErrors] = useState<Partial<Record<Field, string>>>({});
  const [showToken, setShowToken] = useState(false);
  const set = <K extends keyof Values>(key: K, value: Values[K]) => setValues((v) => ({ ...v, [key]: value }));
  /** Edits a field and drops its client error, so the hint (the URL's host) is back while the user corrects it. */
  function edit(key: "url" | "defaultBranch", value: string) {
    set(key, value);
    setClientErrors((errors) => ({ ...errors, [key]: undefined }));
  }

  const problem = error ? validationProblem(error) : undefined;
  // DECISION: a failure that is not a validation problem (409, 404, network) is also shown in the form, next to the button.
  const formMessage = error ? (problem ? problem.form : describeWriteError(error).message) : undefined;
  const fieldError = (name: Field) => clientErrors[name] ?? problem?.fields[name];

  const typed = checkRepositoryUrl(values.url);
  const host = typed.ok ? typed.host : undefined;
  const stored = link ? checkRepositoryUrl(link.url) : undefined;
  // The server removes the stored token when the host or port changes (it is never sent elsewhere): say so before Save.
  const tokenRemovedFor =
    link?.hasCredentials && !values.removeToken && values.token.trim() === "" && host && stored?.ok && stored.host !== host
      ? host
      : undefined;
  const tokenHint = tokenRemovedFor
    ? `The stored token will be removed because the host changes. Enter a token for ${tokenRemovedFor} if the repository needs one.`
    : link?.hasCredentials
      ? `A token is stored. Leave this empty to keep it, or type a new one to replace it. Changing the host removes it. ${TOKEN_NOTE}`
      : `${TOKEN_NOTE} Leave empty for a public repository.`;

  function focusField(name: string | undefined) {
    if (name) formRef.current?.querySelector<HTMLElement>(`[name="${name}"]`)?.focus();
  }

  function submit(event: FormEvent) {
    event.preventDefault();
    if (pending) return;
    const errors = validate(values);
    setClientErrors(errors);
    const firstInvalid = FIELDS.find((name) => errors[name]);
    if (firstInvalid) {
      focusField(firstInvalid);
      return;
    }
    onSubmit(toRequest(values, editing), (failure) => {
      const fields = validationProblem(failure)?.fields;
      focusField(FIELDS.find((name) => fields?.[name]));
    });
  }

  return (
    <form
      ref={formRef}
      onSubmit={submit}
      noValidate
      aria-label={editing ? "Edit repository" : "Link repository"}
      className="flex flex-col gap-4"
    >
      <Input
        label="Repository URL"
        name="url"
        type="url"
        autoComplete="off"
        spellCheck={false}
        required
        maxLength={2048}
        placeholder="https://github.com/org/repository.git"
        className="w-full"
        readOnly={pending}
        value={values.url}
        onChange={(e) => edit("url", e.target.value)}
        error={fieldError("url")}
        hint={host ? `Host: ${host}` : "https only. The host must be allowed on this installation."}
      />
      <Input
        label="Default branch"
        name="defaultBranch"
        autoComplete="off"
        spellCheck={false}
        required
        maxLength={255}
        className="w-full"
        readOnly={pending}
        value={values.defaultBranch}
        onChange={(e) => edit("defaultBranch", e.target.value)}
        error={fieldError("defaultBranch")}
      />
      <div className="flex flex-col items-start gap-2">
        <Input
          id={tokenId}
          label="Access token (optional)"
          name="credentials"
          type={showToken ? "text" : "password"}
          autoComplete="new-password"
          spellCheck={false}
          maxLength={1024}
          className="w-full"
          readOnly={pending}
          disabled={values.removeToken}
          value={values.removeToken ? "" : values.token}
          onChange={(e) => set("token", e.target.value)}
          error={fieldError("credentials")}
          hint={tokenHint}
        />
        <Button variant="secondary" aria-controls={tokenId} disabled={values.removeToken} onClick={() => setShowToken((s) => !s)}>
          {showToken ? "Hide token" : "Show token"}
        </Button>
        {link?.hasCredentials ? (
          <label className="flex items-center gap-2 text-body-md text-text-primary">
            <input
              type="checkbox"
              className="focus-ring size-4"
              checked={values.removeToken}
              disabled={pending}
              onChange={(e) => set("removeToken", e.target.checked)}
            />
            Remove token
          </label>
        ) : null}
      </div>
      <FormMessage message={formMessage} />
      <div className="flex justify-end gap-2">
        {onCancel ? (
          <Button variant="secondary" onClick={onCancel}>
            Cancel
          </Button>
        ) : null}
        {/* aria-disabled, not disabled: a disabled button loses keyboard focus while saving; submit ignores repeats. */}
        <Button type="submit" aria-disabled={pending}>
          {editing ? (pending ? "Saving…" : "Save") : pending ? "Linking…" : "Link repository"}
        </Button>
      </div>
    </form>
  );
}
