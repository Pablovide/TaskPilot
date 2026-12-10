import path from "node:path";
import { expect, test, type Locator, type Page } from "@playwright/test";
import { formatAbsoluteTime } from "../src/lib/activity";
import {
  AI_ENABLED,
  AI_ENDPOINT,
  AI_MODEL,
  AI_PROVIDER_PATH,
  AI_SKIP_REASON,
  AI_WRONG_MODEL,
  createThrowawayAdmin,
  deactivateUser,
  gotoApp,
  putAiProvider,
  sharedSession,
  signIn,
  workingOllama,
  type ApiSession,
  type Json,
  type ThrowawayAdmin,
} from "./support";

// UI E2E of the admin "AI provider" tab (task 3.5a O10/O13, ADR 0101 / 0102) against the compose stack with profile `ai`.
// Screenshots (1440x900) go to docs/orchestration/ai-provider-ollama/screens (or SCREENSHOT_DIR).
const shots = process.env.SCREENSHOT_DIR
  ? path.resolve(process.env.SCREENSHOT_DIR)
  : path.resolve(__dirname, "../../docs/orchestration/ai-provider-ollama/screens");

const MODEL_NOT_AVAILABLE = "The configured model is not available on the AI provider.";
const CONNECTED = new RegExp(`^Connected to ${AI_MODEL.replace(/[.]/g, "\\.")} in \\d+ ms$`);
// The server caps TestAiProvider at 60 s; a cold model on CPU may need a good part of it.
const TEST_TIMEOUT_MS = 70_000;

function form(page: Page) {
  const root = page.getByRole("form", { name: "AI provider settings" });
  return {
    root,
    provider: root.getByLabel("Provider"),
    model: root.getByLabel("Model"),
    endpoint: root.getByLabel("Endpoint"),
    maxTokens: root.getByLabel("Max tokens per run"),
    save: root.getByRole("button", { name: "Save" }),
  };
}

function connection(page: Page) {
  const root = page.getByRole("region", { name: "Test connection" });
  return { button: root.getByRole("button", { name: "Test connection" }), result: root.getByRole("status") };
}

async function openAiProviderTab(page: Page) {
  await gotoApp(page, "/admin");
  await expect(page.getByRole("heading", { level: 1, name: "Admin" })).toBeVisible();
  await page.getByRole("tab", { name: "AI provider" }).click();
  await expect(page.getByRole("tab", { name: "AI provider", selected: true })).toBeVisible();
  await expect(form(page).root).toBeVisible();
}

/**
 * Saves and waits for the PUT and the refetch that follows it, after which the form shows the stored values and is stable. The
 * success toast is not awaited here; its own test below covers it (finding F2, fixed by the lead, M14).
 */
async function saveAndWait(page: Page, status: 200 | 201, save: () => Promise<unknown>) {
  const exchange = (method: string) => page.waitForResponse((r) => r.url().endsWith(AI_PROVIDER_PATH) && r.request().method() === method);
  const [put, read] = await Promise.all([exchange("PUT"), exchange("GET"), save()]);
  expect(put.status()).toBe(status);
  expect(read.status()).toBe(200);
  const stored = (await put.json()) as Json;
  // R1-15: the line names no author (no display name in the contract), only the stored time.
  await expect(page.getByText(`Last saved ${formatAbsoluteTime(stored.updatedAt)}.`, { exact: true })).toBeVisible();
  await expect(form(page).model).toHaveValue(stored.model);
  return stored;
}

async function expectTestResult(result: Locator, expected: string | RegExp) {
  await expect(result).toHaveText(expected, { timeout: TEST_TIMEOUT_MS });
}

/** Tab from the selected "AI provider" tab: panel, provider, model, endpoint, max tokens, Save. No pointer involved. */
async function tabInto(page: Page, targets: Locator[]) {
  for (const target of targets) {
    await page.keyboard.press("Tab");
    await expect(target).toBeFocused();
  }
}

test.describe("AI provider admin UI", () => {
  test.skip(!AI_ENABLED, AI_SKIP_REASON);
  test.describe.configure({ mode: "serial" });

  let admin: ApiSession;
  let own: ThrowawayAdmin; // its own TestAiProvider window (this file makes 3 calls; the limit is 5 per minute per admin)

  test.beforeAll(async ({ playwright }, info) => {
    const request = await playwright.request.newContext({ baseURL: info.project.use.baseURL });
    try {
      admin = await sharedSession(request, "admin");
      own = await createThrowawayAdmin(request, admin, "E2E AI Admin");
    } finally {
      await request.dispose();
    }
  });

  test.afterAll(async ({ playwright }, info) => {
    const request = await playwright.request.newContext({ baseURL: info.project.use.baseURL });
    try {
      const s = await sharedSession(request, "admin");
      await putAiProvider(request, s, workingOllama());
      if (own) await deactivateUser(request, s, own.session.userId);
    } finally {
      await request.dispose();
    }
  });

  test("the empty state, then configure Ollama, save and test the connection through the UI", async ({ page, request }) => {
    const current = await request.get(AI_PROVIDER_PATH, { headers: admin.headers });
    const clean = current.status() === 404;
    if (clean) expect(((await current.json()) as Json).code).toBe("Agents.ProviderNotConfigured");
    // DECISION: the singleton cannot be deleted, so on a configured stack the empty state is produced by answering the page's GET
    // with the contract's 404 problem (removed before saving). On a clean stack nothing is intercepted. Rejected: skipping the
    // empty state and its screenshot on every run after the first.
    const emptyRoute = `**${AI_PROVIDER_PATH}`;
    if (!clean) {
      await page.route(emptyRoute, (route) =>
        route.request().method() === "GET"
          ? route.fulfill({
              status: 404,
              contentType: "application/problem+json",
              body: JSON.stringify({ type: "about:blank", title: "No AI provider has been configured yet.", status: 404, code: "Agents.ProviderNotConfigured" }),
            })
          : route.continue(),
      );
    }
    test.info().annotations.push({ type: "ai", description: clean ? "empty state from the real API (clean stack)" : "empty state from an intercepted 404 (stack already configured)" });

    await signIn(page, own.email, own.password);
    await openAiProviderTab(page);
    const f = form(page);
    const c = connection(page);
    await expect(page.getByText("No provider configured yet")).toBeVisible();
    await expect(f.provider).toHaveValue("Ollama");
    await expect(f.provider.locator("option[value=Commercial]")).toBeDisabled();
    await expect(f.provider.locator("option[value=Commercial]")).toHaveText("Commercial API (Available in a later iteration)");
    await expect(f.model).toHaveValue("");
    await expect(f.endpoint).toHaveValue("http://ollama:11434");
    await expect(f.maxTokens).toHaveValue("100000");
    await expect(page.getByLabel("API key")).toHaveCount(0);
    await expect(c.button).toBeDisabled();
    await page.screenshot({ path: path.join(shots, "ai-provider-empty.png") });
    if (!clean) await page.unroute(emptyRoute);

    await f.model.fill(AI_MODEL);
    await f.endpoint.fill(AI_ENDPOINT);
    await saveAndWait(page, clean ? 201 : 200, () => f.save.click());
    await expect(page.getByText("No provider configured yet")).toHaveCount(0);
    await expect(f.model).toHaveValue(AI_MODEL);
    await expect(c.button).toBeEnabled();
    await page.screenshot({ path: path.join(shots, "ai-provider-saved.png") });

    const started = Date.now();
    await c.button.click();
    await expectTestResult(c.result, CONNECTED);
    console.log(`    [ai] UI test connection answered in ${Date.now() - started} ms: ${await c.result.innerText()}`);
    await page.screenshot({ path: path.join(shots, "ai-provider-test-ok.png") });
  });

  test("a wrong model shows the sanitized message", async ({ page }) => {
    await signIn(page, own.email, own.password);
    await openAiProviderTab(page);
    const f = form(page);
    const c = connection(page);
    await f.model.fill(AI_WRONG_MODEL);
    await saveAndWait(page, 200, () => f.save.click());
    await c.button.click();
    await expectTestResult(c.result, MODEL_NOT_AVAILABLE);
    await expect(c.result).not.toContainText("11434");
    await page.screenshot({ path: path.join(shots, "ai-provider-test-failed.png") });
  });

  test("client validation marks the fields and sends nothing", async ({ page }) => {
    await signIn(page, own.email, own.password);
    await openAiProviderTab(page);
    const f = form(page);
    const writes: string[] = [];
    page.on("request", (r) => {
      if (r.method() !== "GET" && r.url().includes(AI_PROVIDER_PATH)) writes.push(`${r.method()} ${r.url()}`);
    });
    await f.model.fill("   ");
    await f.endpoint.fill("ftp://ollama:11434");
    await f.maxTokens.fill("0");
    await f.save.click();
    await expect(f.root.getByText("The model name cannot be empty.")).toBeVisible();
    await expect(
      f.root.getByText("The endpoint must be an absolute http or https URL without credentials, query or fragment."),
    ).toBeVisible();
    // R1-01: credentials in the endpoint are refused before any request.
    await f.endpoint.fill("http://user:secret@ollama:11434");
    await f.save.click();
    await expect(f.endpoint).toHaveAttribute("aria-invalid", "true");
    await expect(f.root.getByText("Max tokens per run must be greater than zero.")).toBeVisible();
    for (const field of [f.model, f.endpoint, f.maxTokens]) await expect(field).toHaveAttribute("aria-invalid", "true");
    expect(writes).toEqual([]);
  });

  test("the form and the connection test work with the keyboard only", async ({ page }) => {
    await signIn(page, own.email, own.password);
    await gotoApp(page, "/admin");
    const f = form(page);
    const c = connection(page);
    // Start on the tablist (focus only, no click); End moves to the last tab and selects it.
    await page.getByRole("tab", { name: "Users" }).focus();
    await page.keyboard.press("End");
    const tab = page.getByRole("tab", { name: "AI provider", selected: true });
    await expect(tab).toBeFocused();
    await expect(f.root).toBeVisible();

    await tabInto(page, [page.getByRole("tabpanel"), f.provider, f.model]);
    await page.keyboard.press("ControlOrMeta+a");
    await page.keyboard.type(AI_MODEL);
    await tabInto(page, [f.endpoint]);
    await page.keyboard.press("ControlOrMeta+a");
    await page.keyboard.type(AI_ENDPOINT);
    await tabInto(page, [f.maxTokens]);
    await page.keyboard.press("ControlOrMeta+a");
    await page.keyboard.type("90000");
    await tabInto(page, [f.save]);
    const saved = await saveAndWait(page, 200, () => page.keyboard.press("Enter"));
    expect(saved).toMatchObject({ model: AI_MODEL, endpoint: AI_ENDPOINT, maxTokensPerRun: 90_000 });
    await expect(f.maxTokens).toHaveValue("90000");

    // From the tab again: through the form to "Test connection".
    await tab.focus();
    await tabInto(page, [page.getByRole("tabpanel"), f.provider, f.model, f.endpoint, f.maxTokens, f.save, c.button]);
    await page.keyboard.press("Enter");
    // R1-07: focus stays on the button while testing and after the result.
    await expect(c.button).toBeFocused();
    await expectTestResult(c.result, CONNECTED);
    await expect(c.button).toBeFocused();
  });

  // FINDING F2 (ws5-report.md, fixed by the lead, M14): a successful save never showed "AI provider configured." / "AI provider updated.". The mutation
  // puts the saved provider into the query cache, `key={data.updatedAt}` remounts ProviderForm, and the `onSuccess` passed to
  // `configure.mutate` is not called for an unmounted component, so `status.show` never runs. Fix: show the message from a
  // callback that survives the remount (hook-level onSuccess, or `mutateAsync`), or stop remounting the form.
  test("a successful save shows the success message", async ({ page }) => {
    await signIn(page, own.email, own.password);
    await openAiProviderTab(page);
    await saveAndWait(page, 200, () => form(page).save.click());
    await expect(page.getByText("AI provider updated.", { exact: true })).toBeVisible();
  });

  // FINDING F3 (ws5-report.md, fixed by the lead, M14): the same remount destroys the focused Save button, so keyboard focus falls back to <body> after a
  // save. Fix: keep the form mounted and reset its values from the saved configuration, or move focus back to Save.
  test("keyboard focus stays on Save after a successful save", async ({ page }) => {
    await signIn(page, own.email, own.password);
    await openAiProviderTab(page);
    const f = form(page);
    await f.save.focus();
    await saveAndWait(page, 200, () => page.keyboard.press("Enter"));
    await expect(f.save).toBeFocused();
  });

  // R1-06 (review 1): reopening the tab after another admin saved must show the stored values, not the stale cached ones (the form
  // is first built from the cache, then the stale query refetches on mount). Staleness (30 s) is reached with the page clock. The
  // dirty-form branch ("changed elsewhere" + Reload) has no browser trigger here: the app does not refetch on focus.
  test("reopening the tab after a change elsewhere shows the stored values", async ({ page, request }) => {
    await page.clock.install();
    await signIn(page, own.email, own.password);
    await openAiProviderTab(page);
    const f = form(page);
    await expect(f.maxTokens).not.toHaveValue("77777");
    await page.getByRole("tab", { name: "Users" }).click();
    await putAiProvider(request, admin, { ...workingOllama(), maxTokensPerRun: 77_777 });
    await page.clock.fastForward("00:45");
    const refetch = page.waitForResponse((r) => r.url().endsWith(AI_PROVIDER_PATH) && r.request().method() === "GET");
    await page.getByRole("tab", { name: "AI provider" }).click();
    expect((await refetch).status()).toBe(200);
    await expect(f.maxTokens).toHaveValue("77777");
    await expect(f.root.getByRole("alert")).toHaveCount(0);
  });
});
