import path from "node:path";
import { expect, test, type Locator, type Page } from "@playwright/test";
import {
  AI_PROVIDER_PATH, CC_AUTH_MESSAGE, CC_VERSION_MESSAGE, STUB_PROVIDER, createThrowawayAdmin, deactivateUser, fakeClaudeApiKey,
  fakeClaudeToken, gotoApp, putAiProvider, reloadApp, restoreOllamaProvider, sharedSession, signIn,
  type Json, type ThrowawayAdmin,
} from "./support";

// UI E2E of the Claude Code (CLI) form of the admin "AI provider" tab (contract C7, C10) against the e2e stack with the fake CLI.
// Screenshots (1440x900) go to docs/orchestration/claude-code-provider/screens (or SCREENSHOT_DIR).
const shots = process.env.SCREENSHOT_DIR
  ? path.resolve(process.env.SCREENSHOT_DIR)
  : path.resolve(__dirname, "../../docs/orchestration/claude-code-provider/screens");

const token = fakeClaudeToken();

function form(page: Page) {
  const root = page.getByRole("form", { name: "AI provider settings" });
  return {
    root,
    provider: root.getByLabel("Provider"),
    model: root.getByLabel("Model", { exact: true }),
    endpoint: root.getByLabel("Endpoint"),
    oauth: root.getByRole("radio", { name: "Subscription token (claude setup-token)" }),
    apiKeyKind: root.getByRole("radio", { name: "Console API key" }),
    credential: root.getByLabel("Credential", { exact: true }),
    maxUsd: root.getByLabel("Max USD per call (optional)"),
    maxTokens: root.getByLabel("Max tokens per run"),
    save: root.getByRole("button", { name: "Save" }),
  };
}

function connection(page: Page) {
  const root = page.getByRole("region", { name: "Test connection" });
  return { button: root.getByRole("button", { name: "Test connection" }), result: root.getByRole("status") };
}

async function openTab(page: Page, admin: ThrowawayAdmin) {
  await signIn(page, admin.email, admin.password);
  await gotoApp(page, "/admin");
  await page.getByRole("tab", { name: "AI provider" }).click();
  await expect(form(page).root).toBeVisible();
}

async function saveAndWait(page: Page, save: () => Promise<unknown>) {
  const [put] = await Promise.all([
    page.waitForResponse((r) => r.url().endsWith(AI_PROVIDER_PATH) && r.request().method() === "PUT"),
    save(),
  ]);
  const text = await put.text();
  expect([200, 201], text).toContain(put.status());
  await expect(page.getByText("A credential is stored.")).toBeVisible();
  return { text, body: JSON.parse(text) as Json };
}

/** The secret is neither in the DOM nor in any input value. */
async function expectNoSecret(page: Page, secret: string) {
  expect(await page.content()).not.toContain(secret);
  expect(await page.locator("input").evaluateAll((inputs) => inputs.map((i) => (i as HTMLInputElement).value))).not.toContain(secret);
}

async function tabInto(page: Page, targets: Locator[]) {
  for (const target of targets) {
    await page.keyboard.press("Tab");
    await expect(target).toBeFocused();
  }
}

test.describe("Claude Code CLI provider admin UI", () => {
  test.describe.configure({ mode: "serial" });

  let own: ThrowawayAdmin; // its own TestAiProvider rate limit window (2 calls)
  let previous: Json | null = null;

  test.beforeAll(async ({ playwright }, info) => {
    const request = await playwright.request.newContext({ baseURL: info.project.use.baseURL });
    try {
      const admin = await sharedSession(request, "admin");
      const got = await request.get(AI_PROVIDER_PATH, { headers: admin.headers });
      previous = got.ok() ? ((await got.json()) as Json) : null;
      // A known non-CLI configuration first, so the form asks for a new credential.
      await putAiProvider(request, admin, STUB_PROVIDER);
      own = await createThrowawayAdmin(request, admin, "E2E CC Admin");
    } finally {
      await request.dispose();
    }
  });

  test.afterAll(async ({ playwright }, info) => {
    const request = await playwright.request.newContext({ baseURL: info.project.use.baseURL });
    try {
      const admin = await sharedSession(request, "admin");
      await restoreOllamaProvider(request, admin, previous);
      if (own) await deactivateUser(request, admin, own.session.userId);
    } finally {
      await request.dispose();
    }
  });

  test("configure claude code through the form", async ({ page }) => {
    // DECISION: the singleton cannot be deleted, so the empty form comes from an intercepted 404 (removed before saving).
    const route = `**${AI_PROVIDER_PATH}`;
    await page.route(route, (r) =>
      r.request().method() === "GET"
        ? r.fulfill({
            status: 404,
            contentType: "application/problem+json",
            body: JSON.stringify({ type: "about:blank", title: "No AI provider has been configured yet.", status: 404, code: "Agents.ProviderNotConfigured" }),
          })
        : r.continue(),
    );
    await openTab(page, own);
    const f = form(page);
    await f.provider.selectOption("ClaudeCodeCli");
    await expect(f.model).toHaveValue("");
    await expect(f.credential).toHaveValue("");
    await expect(f.oauth).toBeChecked();
    await page.screenshot({ path: path.join(shots, "form-empty.png") });
    await page.unroute(route);

    await f.model.fill("sonnet");
    await f.credential.fill(token);
    await f.maxUsd.fill("0.50");
    const saved = await saveAndWait(page, () => f.save.click());
    expect(saved.text).not.toContain(token);
    expect(saved.body).toMatchObject({ kind: "ClaudeCodeCli", model: "sonnet", credentialKind: "OAuthToken", hasApiKey: true, maxUsdPerCall: 0.5 });
    await expect(page.getByText("AI provider updated.", { exact: true })).toBeVisible();
    await page.screenshot({ path: path.join(shots, "form-saved.png") });
  });

  test("credential field shows the stored state and never the secret", async ({ page }) => {
    await openTab(page, own);
    await reloadApp(page);
    await page.getByRole("tab", { name: "AI provider" }).click();
    const f = form(page);
    await expect(f.provider).toHaveValue("ClaudeCodeCli");
    await expect(f.credential).toHaveValue("");
    await expect(f.credential).toHaveAttribute("type", "password");
    await expect(f.root.getByText("A credential is stored.")).toContainText("Stored encrypted, never shown again.");
    await expectNoSecret(page, token);
  });

  test("test connection shows ok with the cli version", async ({ page }) => {
    await openTab(page, own);
    const c = connection(page);
    await c.button.click();
    await expect(c.result).toContainText(/Connected to sonnet in \d+ ms/, { timeout: 70_000 });
    await expect(c.result).toContainText(CC_VERSION_MESSAGE);
    await c.result.scrollIntoViewIfNeeded();
    await page.screenshot({ path: path.join(shots, "test-ok.png") });
  });

  test("test connection shows the auth failure", async ({ page }) => {
    await openTab(page, own);
    const f = form(page);
    const c = connection(page);
    await f.model.fill("[stub:cc-auth]");
    await saveAndWait(page, () => f.save.click());
    await c.button.click();
    await expect(c.result).toHaveText(CC_AUTH_MESSAGE, { timeout: 70_000 });
    await expectNoSecret(page, token);
    await c.result.scrollIntoViewIfNeeded();
    await page.screenshot({ path: path.join(shots, "test-failed.png") });
  });

  test("endpoint is hidden for claude code", async ({ page }) => {
    await openTab(page, own);
    const f = form(page);
    await expect(f.provider).toHaveValue("ClaudeCodeCli");
    await expect(f.endpoint).toHaveCount(0);
    await f.provider.selectOption("Ollama");
    await expect(f.endpoint).toBeVisible();
    await expect(f.credential).toHaveCount(0);
    await f.provider.selectOption("ClaudeCodeCli");
    await expect(f.endpoint).toHaveCount(0);
  });

  test("keyboard walk of the claude code form", async ({ page }) => {
    const apiKey = fakeClaudeApiKey();
    await openTab(page, own);
    const f = form(page);
    const c = connection(page);
    const tab = page.getByRole("tab", { name: "AI provider", selected: true });
    await tab.focus();
    await tabInto(page, [page.getByRole("tabpanel"), f.provider, f.model]);
    await page.keyboard.press("ControlOrMeta+a");
    await page.keyboard.type("haiku");
    await tabInto(page, [f.oauth]);
    await page.keyboard.press("ArrowDown");
    await expect(f.apiKeyKind).toBeFocused();
    await expect(f.apiKeyKind).toBeChecked();
    await tabInto(page, [f.credential]);
    await page.keyboard.type(apiKey);
    await tabInto(page, [f.maxUsd]);
    await page.keyboard.press("ControlOrMeta+a");
    await page.keyboard.type("0.25");
    await tabInto(page, [f.maxTokens, f.save]);
    const saved = await saveAndWait(page, () => page.keyboard.press("Enter"));
    expect(saved.text).not.toContain(apiKey);
    expect(saved.body).toMatchObject({ model: "haiku", credentialKind: "ApiKey", maxUsdPerCall: 0.25 });
    await expect(f.save).toBeFocused();
    await expect(f.credential).toHaveValue("");
    await expectNoSecret(page, apiKey);
    await tabInto(page, [c.button]);
  });
});
