// Client pre-check of a repository address (G11). Mirrors the syntax rules of the domain `RepositoryUrl`; the server is the
// authority (it also checks the host allow-list, which the client does not know).

/** Same texts as the server's `Projects.RepositoryUrlInvalid` and `Projects.RepositoryUrlSchemeNotAllowed`. */
export const URL_INVALID = "Repository URL must be an absolute https URL without user information, query or fragment.";
export const URL_SCHEME = "Repository URL must use https.";
export const URL_REQUIRED = "Enter the repository URL.";

const SCP_LIKE = /^[A-Za-z0-9._-]+@[A-Za-z0-9._[\]-]+:/;
// Looked for in the typed text too: `URL` reports an empty user ("https://@host") as absent.
const USER_INFO = /^[A-Za-z]+:[/\\]*[^/\\?#]*@/;

export type UrlCheck = { ok: true; host: string } | { ok: false; error: string };

export function checkRepositoryUrl(text: string): UrlCheck {
  const value = text.trim();
  const fail = (error: string): UrlCheck => ({ ok: false, error });
  if (value === "") return fail(URL_REQUIRED);
  if (SCP_LIKE.test(value)) return fail(URL_SCHEME);
  let url: URL;
  try {
    url = new URL(value);
  } catch {
    return fail(URL_INVALID);
  }
  if (url.protocol !== "https:") return fail(URL_SCHEME);
  // `new URL` repairs "https:host" and drops tabs and newlines: judge the typed text.
  if (!/^https:\/\/\S+$/i.test(value) || USER_INFO.test(value) || /[?#]/.test(value)) return fail(URL_INVALID);
  return { ok: true, host: url.host };
}
