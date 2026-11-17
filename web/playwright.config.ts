import { defineConfig, devices } from "@playwright/test";

// The stack (compose, or a local Api + `next start`) is started outside Playwright, so there is no webServer.
export default defineConfig({
  testDir: "./e2e",
  // One login per seeded user for the whole run (U9): see e2e/global-setup.ts.
  globalSetup: "./e2e/global-setup.ts",
  // Logins wait on the rate limit (429) and retry (default 10 per minute), so a test may take a while (U9).
  timeout: 150_000,
  fullyParallel: false,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  reporter: [["html", { outputFolder: "playwright-report", open: "never" }], ["list"]],
  use: {
    baseURL: process.env.BASE_URL ?? "http://localhost:3000",
    trace: "on-first-retry",
    viewport: { width: 1440, height: 900 },
  },
  projects: [{ name: "chromium", use: { ...devices["Desktop Chrome"], viewport: { width: 1440, height: 900 } } }],
});
