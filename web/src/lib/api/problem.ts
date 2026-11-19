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
