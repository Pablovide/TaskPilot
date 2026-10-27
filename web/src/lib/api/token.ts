// Access token lives in memory only (ADR 0056): never localStorage, sessionStorage or a JS-readable cookie.
let accessToken: string | null = null;

export function getAccessToken() {
  return accessToken;
}

export function setAccessToken(token: string | null) {
  accessToken = token;
}
