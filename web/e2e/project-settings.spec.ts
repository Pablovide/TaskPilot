import path from "node:path";
import { expect, test, type Locator, type Page } from "@playwright/test";
import {
  ADA_EMAIL,
  API,
  MEMBER_PASSWORD,
  MISSING_REPO_URL,
  PUBLIC_REPO_BRANCHES,
  PUBLIC_REPO_URL,
  SYNC_TIMEOUT_MS,
  archiveProject,
  createThrowawayProject,
  fakeRepositoryToken,
  gotoApp,
  kanbanSessions,
  openProjectBoard,
  outboundSkipReason,
  repositoryPath,
  signIn,
  type Json,
  type KanbanSessions,
  type ThrowawayProject,
} from "./support";

// UI E2E of screen 06, Project settings (task 3.5b G11/G12, ADR 0111 / 0112) against the compose stack. Each test that links a
// repository has a throwaway project of its own. Screenshots (1440x900) go to docs/orchestration/git-repositories/screens
// (or SCREENSHOT_DIR).
const shots = process.env.SCREENSHOT_DIR
  ? path.resolve(process.env.SCREENSHOT_DIR)
  : path.resolve(__dirname, "../../docs/orchestration/git-repositories/screens");

let s: KanbanSessions;
let noNetwork: string | null = null;
const projects: ThrowawayProject[] = [];

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(150_000);
  const ctx = await playwright.request.newContext({ baseURL });
  s = await kanbanSessions(ctx);
  noNetwork = await outboundSkipReason(ctx);
  await ctx.dispose();
});

test.afterAll(async ({ playwright, baseURL }) => {
  const ctx = await playwright.request.newContext({ baseURL });
  for (const p of projects) await archiveProject(ctx, s.admin, p.id);
  await ctx.dispose();
});

async function newProject(page: Page) {
  const project = await createThrowawayProject(page.request, s.admin, [s.ada, s.grace]);
  projects.push(project);
  return project;
}

const section = (page: Page) => page.getByRole("region", { name: "Repository", exact: true });
const heading = (page: Page) => page.getByRole("heading", { level: 2, name: "Repository", exact: true });
/** The value next to a term of the linked repository's description list. */
const detail = (page: Page, term: string) =>
  section(page).locator("dl > div").filter({ has: page.getByText(term, { exact: true }) }).locator("dd");
const announcement = (page: Page) => page.getByRole("status", { name: "Repository sync status" });
const branchList = (page: Page) => page.getByRole("list", { name: "Branches" });
const button = (scope: Page | Locator, name: string) => scope.getByRole("button", { name, exact: true });

function formFields(form: Locator) {
  return {
    url: form.getByLabel("Repository URL"),
    branch: form.getByLabel("Default branch"),
    token: form.getByLabel("Access token (optional)"),
  };
}

async function openSettings(page: Page, projectId: string) {
  await gotoApp(page, `/projects/${projectId}/settings`);
  await expect(page.getByRole("heading", { level: 1, name: "Project settings" })).toBeVisible();
  await expect(heading(page)).toBeVisible();
}

async function expectStatus(page: Page, label: "Succeeded" | "Failed") {
  await expect(detail(page, "Sync status")).toContainText(label, { timeout: SYNC_TIMEOUT_MS });
}

/** Tab from the focused control through `targets`, in order. No pointer involved. */
async function tabThrough(page: Page, targets: Locator[]) {
  for (const target of targets) {
    await page.keyboard.press("Tab");
    await expect(target).toBeFocused();
  }
}

/** A 1440x900 picture with the Repository section at the top of the scrolled shell. */
async function shoot(page: Page, name: string) {
  await heading(page).evaluate((h) => h.closest("section")!.scrollIntoView({ block: "start" }));
  await page.mouse.move(0, 0);
  await page.screenshot({ path: path.join(shots, `${name}.png`) });
}

/** The method and body of the repository writes the page sends, and every API response body, to search for the token. */
function trackRepositoryTraffic(page: Page) {
  const writes: { method: string; url: string; body: Json | null }[] = [];
  const bodies: Promise<string>[] = [];
  page.on("request", (r) => {
    if (r.method() !== "GET" && r.url().includes("/repository")) writes.push({ method: r.method(), url: r.url(), body: r.postDataJSON() });
  });
  page.on("response", (r) => {
    if (r.url().includes(`${API}/`)) bodies.push(r.text().catch(() => ""));
  });
  return {
    writes,
    last: (method: string) => writes.filter((w) => w.method === method).at(-1),
    responses: () => Promise.all(bodies),
  };
}

test.describe("navigation and members", () => {
  test("the board Settings button and the sidebar entry lead to the page; /settings redirects", async ({ page }) => {
    const p = await newProject(page);
    await signIn(page, ADA_EMAIL, MEMBER_PASSWORD);
    const nav = page.getByRole("navigation", { name: "Main" });
    const entry = nav.getByRole("link", { name: "Project settings" });
    await expect(entry).toHaveCount(0); // no project selected

    await openProjectBoard(page, p.id);
    await expect(entry).toHaveAttribute("href", `/projects/${p.id}/settings`);
    await button(page, "Settings").click();
    await expect(page).toHaveURL(new RegExp(`/projects/${p.id}/settings$`));
    await expect(page.getByRole("heading", { level: 1, name: "Project settings" })).toBeVisible();
    await expect(entry).toHaveAttribute("aria-current", "page");

    await nav.getByRole("link", { name: p.name, exact: true }).click();
    await expect(page.getByRole("region", { name: "Backlog", exact: true })).toBeVisible();
    await entry.focus();
    await page.keyboard.press("Enter");
    await expect(page).toHaveURL(new RegExp(`/projects/${p.id}/settings$`));

    await gotoApp(page, "/settings");
    await expect(page).toHaveURL(/\/projects$/);
    await expect(entry).toHaveCount(0);
  });

  test("teams and members are listed read-only; only administrators get the Admin link", async ({ page }) => {
    const p = await newProject(page);
    const team = (await (await page.request.get(`${API}/teams/${p.teamId}`, { headers: s.admin.headers })).json()) as Json;
    const members = ((await (await page.request.get(`${API}/projects/${p.id}/members`, { headers: s.admin.headers })).json()) as Json).items as Json[];
    expect(members).toHaveLength(2);

    await signIn(page, ADA_EMAIL, MEMBER_PASSWORD);
    await openSettings(page, p.id);
    const teams = page.getByRole("list", { name: "Teams with access" });
    await expect(teams.getByRole("listitem")).toHaveCount(1);
    await expect(teams).toContainText(team.name);
    const list = page.getByRole("list", { name: "Members", exact: true });
    await expect(list.getByRole("listitem")).toHaveCount(2);
    for (const m of members) await expect(list).toContainText(m.displayName);
    const access = page.getByRole("region", { name: "Members and access" });
    await expect(access.getByRole("button")).toHaveCount(0);
    await expect(page.getByRole("link", { name: "Manage in Admin" })).toHaveCount(0);

    await signIn(page);
    await openSettings(page, p.id);
    const manage = page.getByRole("link", { name: "Manage in Admin" });
    await expect(manage).toHaveAttribute("href", "/admin?tab=projects");
    await manage.click();
    await expect(page.getByRole("tab", { name: "Projects", selected: true })).toBeVisible();
  });

  test("a project without access shows Project not found", async ({ page }) => {
    const p = await createThrowawayProject(page.request, s.admin, [s.grace]);
    projects.push(p);
    await signIn(page, ADA_EMAIL, MEMBER_PASSWORD);
    await gotoApp(page, `/projects/${p.id}/settings`);
    await expect(page.getByRole("heading", { level: 1, name: "Project not found" })).toBeVisible();
    await expect(heading(page)).toHaveCount(0);
  });
});

test.describe("repository form", () => {
  test("client and server address errors land on their field", async ({ page }) => {
    const p = await newProject(page);
    const traffic = trackRepositoryTraffic(page);
    await signIn(page, ADA_EMAIL, MEMBER_PASSWORD);
    await openSettings(page, p.id);
    const form = page.getByRole("form", { name: "Link repository" });
    const f = formFields(form);

    await f.url.focus();
    await page.keyboard.press("Enter");
    await expect(form.getByText("Enter the repository URL.")).toBeVisible();
    await expect(f.url).toBeFocused();

    await f.url.fill("http://github.com/octocat/Hello-World");
    await page.keyboard.press("Enter");
    await expect(form.getByText("Repository URL must use https.")).toBeVisible();
    await expect(f.url).toHaveAttribute("aria-invalid", "true");
    expect(traffic.writes, "the client check sends nothing").toHaveLength(0);

    await f.url.fill("https://git.example.org/octocat/Hello-World");
    await expect(form.getByText("Host: git.example.org")).toBeVisible();
    await page.keyboard.press("Enter");
    await expect(form.getByText("The repository host is not allowed on this installation.")).toBeVisible();
    await expect(f.url).toBeFocused();
    await expect(f.url).toHaveAttribute("aria-invalid", "true");
    expect(traffic.writes).toHaveLength(1);
  });
});

test.describe("repository lifecycle (needs outbound network)", () => {
  test.beforeEach(() => {
    test.skip(noNetwork !== null, noNetwork ?? "");
  });

  test("link by keyboard, watch it succeed, edit keeping and removing the token, sync, unlink", async ({ page }) => {
    test.setTimeout(4 * SYNC_TIMEOUT_MS);
    const p = await newProject(page);
    const token = fakeRepositoryToken();
    const traffic = trackRepositoryTraffic(page);
    await signIn(page, ADA_EMAIL, MEMBER_PASSWORD);
    await openSettings(page, p.id);

    const form = page.getByRole("form", { name: "Link repository" });
    const f = formFields(form);
    await expect(form).toBeVisible();
    await expect(f.branch).toHaveValue("main");
    await shoot(page, "settings-repository-empty");

    // DECISION: a public repository this small syncs faster than a picture can be taken reliably, so the "syncing" state is
    // held by rewriting the page's own polls to Syncing; the link, the sync and the later polls are real. Rejected: pausing the
    // worker container (the suite only talks to the web origin) and racing the real status.
    const pollPattern = `**${repositoryPath(p.id)}`;
    await page.route(pollPattern, async (route) => {
      if (route.request().method() !== "GET") return route.continue();
      const response = await route.fetch();
      if (response.status() !== 200) return route.fulfill({ response });
      const body = (await response.json()) as Json;
      await route.fulfill({
        response,
        json: { ...body, syncStatus: "Syncing", lastSyncedAt: null, lastSyncError: null, headCommit: null, repositorySizeBytes: null },
      });
    });

    // The whole form by keyboard: URL, branch, token, show / hide, submit.
    await f.url.focus();
    await page.keyboard.type(PUBLIC_REPO_URL);
    await tabThrough(page, [f.branch]);
    await page.keyboard.press("ControlOrMeta+a");
    await page.keyboard.type("master");
    await tabThrough(page, [f.token]);
    await page.keyboard.type(token);
    await expect(f.token).toHaveAttribute("type", "password");
    const show = form.getByRole("button", { name: /^(Show|Hide) token$/ });
    await tabThrough(page, [show]);
    await page.keyboard.press("Enter");
    await expect(f.token).toHaveAttribute("type", "text");
    await page.keyboard.press("Enter");
    await expect(f.token).toHaveAttribute("type", "password");
    // With a token typed the switch for agent pushes can be used, so it is a stop of its own; it stays off.
    const push = form.getByRole("switch", { name: "Allow agents to push" });
    await tabThrough(page, [push, button(form, "Link repository")]);
    await expect(push).not.toBeChecked();
    const [linked] = await Promise.all([
      page.waitForResponse((r) => r.url().endsWith(repositoryPath(p.id)) && r.request().method() === "POST"),
      page.keyboard.press("Enter"),
    ]);
    expect(linked.status()).toBe(201);
    expect(traffic.last("POST")?.body).toEqual({ url: PUBLIC_REPO_URL, defaultBranch: "master", credentials: token });

    await expect(heading(page)).toBeFocused();
    await expect(detail(page, "Sync status")).toHaveText("Syncing", { timeout: 15_000 });
    await expect(button(section(page), "Sync now")).toHaveAttribute("aria-disabled", "true");
    await expect(announcement(page)).toHaveText("Syncing the repository.");
    await expect(page.getByText("Branches appear after the first successful sync.")).toBeVisible();
    await shoot(page, "settings-repository-syncing");
    await page.unroute(pollPattern);

    // The page polls until the sync is over.
    await expectStatus(page, "Succeeded");
    await expect(announcement(page)).toHaveText("Repository sync succeeded.");
    await expect(detail(page, "Repository URL")).toHaveText(PUBLIC_REPO_URL);
    await expect(detail(page, "Default branch")).toHaveText("master");
    await expect(detail(page, "Access")).toHaveText("Token stored");
    await expect(detail(page, "Head commit")).toHaveText(/^[0-9a-f]{7}$/);
    await expect(detail(page, "Last synced")).not.toHaveText("Never");
    await expect(detail(page, "Size")).not.toHaveText("Not available");
    await expect(branchList(page).getByRole("listitem")).toHaveCount(PUBLIC_REPO_BRANCHES.length);
    await expect(branchList(page).getByRole("listitem").first()).toContainText("master");
    await expect(branchList(page).getByRole("listitem").first()).toContainText("Default");
    // Wait for the "linked" toast to go, so it does not cover the branch list.
    await expect(page.getByText("Repository linked.")).toBeHidden({ timeout: 15_000 });
    await shoot(page, "settings-repository-succeeded");

    // Edit with the token field left empty: the request omits it and the token stays. Escape first gives focus back.
    const edit = button(section(page), "Edit");
    const dialog = page.getByRole("dialog", { name: "Edit repository" });
    await edit.focus();
    await page.keyboard.press("Enter");
    await expect(dialog).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(dialog).toBeHidden();
    await expect(edit).toBeFocused();
    await edit.click();
    const e = formFields(dialog.getByRole("form", { name: "Edit repository" }));
    await expect(e.url).toHaveValue(PUBLIC_REPO_URL);
    await expect(e.token).toHaveValue("");
    await e.branch.fill("test");
    await button(dialog, "Save").click();
    await expect(dialog).toBeHidden();
    expect(traffic.last("PUT")?.body).toEqual({ url: PUBLIC_REPO_URL, defaultBranch: "test" });
    await expect(detail(page, "Default branch")).toHaveText("test");
    await expectStatus(page, "Succeeded");
    await expect(detail(page, "Access")).toHaveText("Token stored");
    await expect(branchList(page).getByRole("listitem").first()).toContainText("test");
    await expect(branchList(page).getByRole("listitem").first()).toContainText("Default");

    // Remove token.
    await edit.click();
    const remove = dialog.getByLabel("Remove token");
    await remove.check();
    await expect(dialog.getByLabel("Access token (optional)")).toBeDisabled();
    await button(dialog, "Save").click();
    await expect(dialog).toBeHidden();
    expect(traffic.last("PUT")?.body).toEqual({ url: PUBLIC_REPO_URL, defaultBranch: "test", credentials: null });
    await expect(detail(page, "Access")).toHaveText("No token");
    await expectStatus(page, "Succeeded");
    await edit.click();
    await expect(dialog.getByLabel("Remove token")).toHaveCount(0);
    await button(dialog, "Cancel").click();
    await expect(dialog).toBeHidden();
    await expect(edit).toBeFocused(); // the dialog hands focus back after it closes
    // The browser gives the focus back at once and the dialog's close event does it again a moment later: let that pass first.
    await page.evaluate(() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(resolve))));

    // Sync now, by keyboard: the focus stays on the button.
    const sync = button(section(page), "Sync now");
    await expect(sync).toHaveAttribute("aria-disabled", "false");
    const before = await detail(page, "Last synced").locator("time").getAttribute("datetime");
    await sync.focus();
    await expect(sync).toBeFocused();
    const [synced] = await Promise.all([
      page.waitForResponse((r) => r.url().endsWith(`${repositoryPath(p.id)}/sync`) && r.request().method() === "POST"),
      page.keyboard.press("Enter"),
    ]);
    expect(synced.status()).toBe(202);
    await expect(sync).toBeFocused();
    await expect(detail(page, "Last synced").locator("time")).not.toHaveAttribute("datetime", before!, { timeout: SYNC_TIMEOUT_MS });
    await expectStatus(page, "Succeeded");

    // Unlink asks first; Cancel (focused) keeps the link.
    const unlink = button(section(page), "Unlink");
    const confirm = page.getByRole("dialog", { name: "Unlink repository" });
    await unlink.click();
    await expect(button(confirm, "Cancel")).toBeFocused();
    await page.keyboard.press("Enter");
    await expect(confirm).toBeHidden();
    await expect(detail(page, "Repository URL")).toHaveText(PUBLIC_REPO_URL);
    expect(traffic.last("DELETE")).toBeUndefined();
    await unlink.click();
    await button(confirm, "Unlink repository").click();
    await expect(confirm).toBeHidden();
    await expect(form).toBeVisible();
    await expect(heading(page)).toBeFocused();
    await expect(f.url).toHaveValue("");
    await expect(f.token).toHaveValue("");
    expect((await page.request.get(repositoryPath(p.id), { headers: s.ada.headers })).status()).toBe(404);

    // The token went out once, in the link request, and came back nowhere.
    const responses = await traffic.responses();
    expect(responses.length).toBeGreaterThan(5);
    for (const text of responses) expect(text).not.toContain(token);
    expect(await page.content()).not.toContain(token);
    expect(await page.evaluate(() => JSON.stringify([{ ...localStorage }, { ...sessionStorage }]))).not.toContain(token);
  });

  test("a failed sync shows the fixed reason and can be retried", async ({ page }) => {
    test.setTimeout(3 * SYNC_TIMEOUT_MS);
    const p = await newProject(page);
    await signIn(page, ADA_EMAIL, MEMBER_PASSWORD);
    await openSettings(page, p.id);
    const f = formFields(page.getByRole("form", { name: "Link repository" }));
    await f.url.fill(MISSING_REPO_URL);
    await f.branch.fill("master");
    await f.branch.press("Enter");

    await expectStatus(page, "Failed");
    await expect(detail(page, "Sync status")).toContainText("Authentication failed.");
    await expect(announcement(page)).toHaveText("Repository sync failed. Authentication failed.");
    await expect(detail(page, "Last synced")).toHaveText("Never");
    await expect(page.getByText("Branches appear after the first successful sync.")).toBeVisible();
    // Wait for the "linked" toast to go, so the picture shows the page itself.
    await expect(page.getByText("Repository linked.")).toBeHidden({ timeout: 15_000 });
    await shoot(page, "settings-repository-failed");

    const [retried] = await Promise.all([
      page.waitForResponse((r) => r.url().endsWith(`${repositoryPath(p.id)}/sync`)),
      button(section(page), "Sync now").click(),
    ]);
    expect(retried.status()).toBe(202);
    await expectStatus(page, "Failed");
  });
});
