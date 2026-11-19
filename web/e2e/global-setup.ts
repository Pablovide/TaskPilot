import fs from "node:fs";
import path from "node:path";
import { request, type FullConfig } from "@playwright/test";
import { SEEDED, SESSIONS_FILE, apiLogin, type ApiSession, type SeededUser } from "./support";

// Logs in once per seeded user (4 logins, under the default limit of 10 per minute) and stores the access tokens for the API
// specs (sharedSession). Only access tokens are shared: refresh tokens rotate, and reusing a rotated one revokes the whole
// family, so a shared browser storage state would break the session of the next test (U9).
export default async function globalSetup(config: FullConfig) {
  const baseURL = config.projects[0]?.use.baseURL ?? process.env.BASE_URL ?? "http://localhost:3000";
  const ctx = await request.newContext({ baseURL });
  const sessions: Partial<Record<SeededUser, ApiSession>> = {};
  try {
    for (const who of Object.keys(SEEDED) as SeededUser[]) {
      const { email, password } = SEEDED[who]();
      sessions[who] = await apiLogin(ctx, email, password);
    }
  } finally {
    await ctx.dispose();
  }
  fs.mkdirSync(path.dirname(SESSIONS_FILE), { recursive: true });
  fs.writeFileSync(SESSIONS_FILE, JSON.stringify(sessions));
}
