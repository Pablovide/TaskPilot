import { ApiError } from "./client";

export interface ProblemView {
  /** Field name (as in `knownFields` of the caller) -> first message, shown next to the input. */
  fields: Record<string, string>;
  /** Message for the form as a whole; undefined when every message was placed on a field. */
  form?: string;
}

export const NOT_ALLOWED = "You are not allowed to do this.";

/** True for 403 (`Auth.AdminRequired`): the caller is known but the operation is for administrators. */
export const isForbidden = (error: unknown) => error instanceof ApiError && error.status === 403;

/**
 * problem+json -> UI: `errors[field]` goes inline next to the matching field; anything else (no `errors`, or a key the form has no
 * input for) becomes a form-level message from `detail`, then `title`. 403 reads as "not allowed".
 */
export function toProblemView(error: unknown, knownFields: readonly string[]): ProblemView {
  if (!(error instanceof ApiError)) return { fields: {}, form: "Something went wrong. Try again." };
  if (error.status === 403) return { fields: {}, form: NOT_ALLOWED };
  const fields: Record<string, string> = {};
  let orphan: string | undefined;
  for (const [key, messages] of Object.entries(error.errors ?? {})) {
    const message = messages[0];
    if (!message) continue;
    const known = knownFields.find((f) => f.toLowerCase() === key.toLowerCase());
    if (known) fields[known] ??= message;
    else orphan ??= message;
  }
  if (Object.keys(fields).length > 0 && !orphan) return { fields };
  return { fields, form: orphan ?? error.detail ?? error.title };
}

/** F8: the fixed sentence for 412 `Concurrency.PreconditionFailed`. */
export const PRECONDITION_MESSAGE = "This task changed since you opened it. Review the latest version and try again.";
export const AGENT_RUN_ACTIVE_MESSAGE = "Cancel the agent run first.";
export const NETWORK_MESSAGE = "Could not reach the server. Check your connection and try again.";
export const NOT_FOUND_MESSAGE = "This task or project was not found, or you no longer have access to it.";

export type WriteErrorKind = "precondition" | "conflict" | "notFound" | "validation" | "network" | "other";

export interface WriteError {
  kind: WriteErrorKind;
  /** Ready to show in a StatusMessage or a form-level message. */
  message: string;
  /** Field (camelCase, as the server sends it) -> first message. Only filled for `validation`. */
  fieldErrors: Record<string, string>;
}

/**
 * C9: one wording for every write failure. 412 -> fixed F8 sentence; 409 -> server `detail`; 404 -> not found; 400 -> field errors
 * (through `toProblemView`) and a form message; a `TypeError` (fetch failed) -> network with a retry hint; anything else -> `other`.
 */
export function describeWriteError(error: unknown): WriteError {
  if (error instanceof TypeError) return { kind: "network", message: NETWORK_MESSAGE, fieldErrors: {} };
  if (!(error instanceof ApiError)) return { kind: "other", message: "Something went wrong. Try again.", fieldErrors: {} };
  switch (error.status) {
    case 412:
      return { kind: "precondition", message: PRECONDITION_MESSAGE, fieldErrors: {} };
    case 409:
      // F3: a move (or reassignment) refused by an active run says what to do.
      if (error.code === "Tasks.AgentRunActive") return { kind: "conflict", message: AGENT_RUN_ACTIVE_MESSAGE, fieldErrors: {} };
      return { kind: "conflict", message: error.detail ?? error.title, fieldErrors: {} };
    case 404:
      return { kind: "notFound", message: NOT_FOUND_MESSAGE, fieldErrors: {} };
    case 400: {
      const view = toProblemView(error, Object.keys(error.errors ?? {}));
      const first = Object.values(view.fields)[0];
      return { kind: "validation", message: view.form ?? first ?? error.detail ?? error.title, fieldErrors: view.fields };
    }
    case 403:
      return { kind: "other", message: NOT_ALLOWED, fieldErrors: {} };
    case 428:
      return { kind: "other", message: PRECONDITION_MESSAGE, fieldErrors: {} };
    case 429:
      return { kind: "other", message: "Too many requests. Wait a moment and try again.", fieldErrors: {} };
    default:
      return { kind: "other", message: error.detail ?? error.title, fieldErrors: {} };
  }
}
