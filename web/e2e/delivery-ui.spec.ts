import fs from "node:fs";
import path from "node:path";
import { expect, test, type APIRequestContext, type Locator, type Page } from "@playwright/test";
import { DELIVERY_ENABLED, DELIVERY_SKIP_REASON, GIT_TOKEN, GitRepository, expectTokenNowhere, linkedProject, readyTask, requestHandOver, runAgent, startWorker, stopWorker, takeBack, waitDelivery, waitSynced } from "./delivery-support";
import {
  API, archiveProject, createThrowawayProject, expandSection, gotoApp, kanbanSessions, reloadApp, repositoryPath, restoreProvider, sfx, signIn, useStubProvider,
  type Json, type KanbanSessions, type ThrowawayProject,
} from "./support";

// The delivery in the browser (git delivery G8, G9), against the simulated host. Every assertion reads what the product serves.
const SCREENS = "../docs/orchestration/git-delivery/screens";
const HOST = "github.e2e.test";
const BRANCH = "agent/greeting";

test.skip(!DELIVERY_ENABLED, DELIVERY_SKIP_REASON);

let sessions: KanbanSessions;
let previousProvider: Json | null = null;
const projects: ThrowawayProject[] = [];
const repositories: GitRepository[] = [];

test.beforeAll(async ({ playwright, baseURL }) => {
  const request = await playwright.request.newContext({ baseURL });
  sessions = await kanbanSessions(request);
  previousProvider = await useStubProvider(request, sessions.admin);
  await request.dispose();
});

test.beforeEach(async ({ page }) => signIn(page));

test.afterEach(async ({ request }) => {
  for (const repository of repositories.splice(0)) await repository.remove();
  for (const project of projects.splice(0)) await archiveProject(request, sessions.admin, project.id);
});

test.afterAll(async ({ playwright, baseURL }) => {
  if (!sessions) return;
  const request = await playwright.request.newContext({ baseURL });
  await restoreProvider(request, sessions.admin, previousProvider);
  await request.dispose();
});

async function newRepository(options?: Json) {
  const repository = await GitRepository.create(HOST, options);
  repositories.push(repository);
  return repository;
}

async function setUp(request: APIRequestContext, { allow = true, options }: { allow?: boolean; options?: Json } = {}) {
  const repository = await newRepository(options);
  const project = await linkedProject(request, sessions.admin, [sessions.ada], repository, allow);
  projects.push(project);
  const task = await readyTask(request, sessions.admin, project.id, `Greet the reader [stub:pipeline-delivery] ${sfx()}`);
  return { repository, project, task };
}

const region = (page: Page, name: string) => page.getByRole("region", { name, exact: true });
const line = (page: Page, name = "Agent run") => region(page, name).getByRole("group", { name: "Delivery", exact: true });
const openTask = (page: Page, projectId: string, taskId: string) => gotoApp(page, `/projects/${projectId}/tasks/${taskId}`);

async function expectPullRequestLink(link: Locator, repository: GitRepository) {
  await expect(link).toHaveAttribute("href", `${repository.url}/pull/1`);
  await expect(link).toHaveAttribute("target", "_blank");
  await expect(link).toHaveAttribute("rel", "noopener noreferrer");
}

/**
 * Pictures only: the page is loaded again with the simulated host's name shown as github.com, because the texts for a real host
 * (token permissions, "a pull request will be opened") depend on its name. Nothing is submitted in that state.
 */
async function showAsGitHub(page: Page) {
  await page.route(`**${API}/**`, async (route) => {
    if (route.request().method() !== "GET") return route.abort();
    const response = await route.fetch();
    await route.fulfill({ response, body: (await response.text()).replaceAll(HOST, "github.com") });
  });
  // The session refresh of a page load is a POST.
  await page.route("**/auth/**", (route) => route.fallback({}));
  await page.route(`**${API}/auth/**`, (route) => route.continue());
  await reloadApp(page);
}

async function screenshot(page: Page, name: string, top?: Locator) {
  if (top) await top.evaluate((element) => element.scrollIntoView({ block: "center" }));
  await page.mouse.move(0, 0);
  const file = path.resolve(process.cwd(), SCREENS, `${name}.png`);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  await page.screenshot({ path: file });
}

test("the switch needs a token, is saved with the link and is shown in the settings", async ({ page, request }) => {
  const repository = await newRepository();
  const project = await createThrowawayProject(request, sessions.admin, [sessions.ada]);
  projects.push(project);
  await gotoApp(page, `/projects/${project.id}/settings`);
  const form = page.getByRole("form", { name: "Link repository" });
  const push = form.getByRole("switch", { name: "Allow agents to push" });
  await form.getByLabel("Repository URL").fill(repository.url);
  await expect(push).toBeDisabled();
  await expect(form.getByText("Agents can only push with a stored token. Enter an access token first.")).toBeVisible();
  await form.getByLabel("Access token").fill(GIT_TOKEN);
  await push.click();
  await expect(push).toBeChecked();
  await expect(form.getByText("The repository's own CI may run on the push and execute code that nobody has reviewed yet.")).toBeVisible();
  const [linked] = await Promise.all([
    page.waitForResponse((response) => response.url().endsWith(repositoryPath(project.id)) && response.request().method() === "POST"),
    form.getByRole("button", { name: "Link repository", exact: true }).click(),
  ]);
  expect(linked.status()).toBe(201);
  expect(await linked.json()).toMatchObject({ allowAgentPush: true, hasCredentials: true });
  await expect(page.getByText("Allowed. Agents push to working branches, never to main.")).toBeVisible();
  await expect(page.getByText("Succeeded", { exact: true })).toBeVisible({ timeout: 60_000 });

  await showAsGitHub(page);
  await page.getByRole("button", { name: "Edit", exact: true }).click();
  const edit = page.getByRole("form", { name: "Edit repository" });
  await expect(edit.getByRole("switch", { name: "Allow agents to push" })).toBeChecked();
  await expect(edit.getByText("On GitHub the token needs the permissions Contents (write) and Pull requests (write). Use a fine-grained token.")).toBeVisible();
  await screenshot(page, "settings-agent-push", edit);
});

test("hand over in the dialog, follow the delivery to its pull request on task, timeline and board", async ({ page, request }) => {
  const { repository, project, task } = await setUp(request, { options: { branches: ["feature/existing"] } });
  await openTask(page, project.id, task.id);
  await page.getByRole("button", { name: "Assign", exact: true }).click();
  const dialog = page.getByRole("dialog");
  const fill = async () => {
    await dialog.getByRole("group", { name: "New assignee" }).getByText("AI Agent", { exact: true }).click();
    await dialog.getByLabel("Instruction for the AI Agent").fill("Greet the reader of the README by the name of the product.");
  };
  await fill();
  const submit = dialog.getByRole("button", { name: "Assign to AI Agent" });
  const branch = dialog.getByLabel("Working branch");
  await branch.fill("main");
  await expect(dialog.getByText("The agent never pushes to the default branch. Choose another working branch.")).toBeVisible();
  await expect(submit).toHaveAttribute("aria-disabled", "true");
  await branch.fill("feature/existing");
  await expect(dialog.getByText("The agent will add commits to this existing branch.")).toBeVisible();
  await branch.fill(BRANCH);
  await expect(dialog.getByText("The agent will add commits to this existing branch.")).toBeHidden();
  await expect(dialog.getByText(`Changes will be pushed to ${BRANCH}.`)).toBeVisible();
  await submit.click();
  await expect(dialog).toBeHidden();

  // The page follows by itself: run, push, pull request.
  await expandSection(page, "Agent run");
  await expect(line(page).getByText("Delivered", { exact: true })).toBeVisible({ timeout: 60_000 });
  const { refs } = await repository.state();
  await expect(line(page)).toContainText(BRANCH);
  await expect(line(page)).toContainText(refs[`refs/heads/${BRANCH}`].slice(0, 7));
  await expectPullRequestLink(line(page).getByRole("link", { name: "Pull request #1" }), repository);
  await expect(line(page).getByRole("button", { name: "Retry delivery" })).toHaveCount(0);
  await expandSection(page, "Change proposal");
  await expectPullRequestLink(line(page, "Change proposal").getByRole("link", { name: "Pull request #1" }), repository);
  await expect(region(page, "Change proposal").getByText(/^git apply/)).toHaveCount(0);
  await expect(region(page, "Change proposal").getByRole("button", { name: "Download patch" })).toBeVisible();

  // The final state ends the polling: no request for the run in two poll intervals.
  let polls = 0;
  page.on("request", (sent) => { if (sent.url().includes("/agent-runs")) polls++; });
  await page.waitForTimeout(4_500);
  expect(polls, "polls after the final state").toBe(0);

  await reloadApp(page);
  await expandSection(page, "Activity");
  const entry = region(page, "Activity").getByRole("listitem").filter({ hasText: `to ${BRANCH}` }).filter({ hasText: "pushed commit" });
  await expectPullRequestLink(entry.getByRole("link", { name: "Pull request #1" }), repository);

  await page.getByRole("link", { name: "Back to board" }).click();
  const card = page.getByRole("region", { name: "Review", exact: true }).getByRole("listitem").filter({ hasText: task.title });
  await expectPullRequestLink(card.getByRole("link", { name: new RegExp(`^Pull request #1 of ${task.key}`) }), repository);

  // Pictures.
  await showAsGitHub(page);
  await expect(card.getByRole("link", { name: /^Pull request #1/ })).toBeVisible();
  await screenshot(page, "board-pull-request-chip");
  await openTask(page, project.id, task.id);
  await expandSection(page, "Agent run");
  await expect(line(page).getByRole("link", { name: "Pull request #1" })).toBeVisible();
  await screenshot(page, "task-delivered", line(page));
  await expandSection(page, "Activity");
  await expect(entry).toBeVisible();
  await screenshot(page, "timeline-delivered", entry);

  const other = await readyTask(request, sessions.admin, project.id, "Explain the greeting in the docs");
  await openTask(page, project.id, other.id);
  await page.getByRole("button", { name: "Assign", exact: true }).click();
  await fill();
  await branch.fill("feature/existing");
  await expect(dialog.getByText("Changes will be pushed to feature/existing and a pull request will be opened.")).toBeVisible();
  await expect(dialog.getByText("The agent will add commits to this existing branch.")).toBeVisible();
  await screenshot(page, "handover-dialog");
});

test("a conflict says what to do, and those steps deliver on the new commit once the server has synced it", async ({ page, request }) => {
  const { repository, project, task } = await setUp(request, { options: { branches: [BRANCH] } });
  const person = await repository.commitAs({ branch: BRANCH, files: { "notes.txt": "by a person\n" } });
  await repository.set({ hold: "fetch-advertisement" }); // the sync that follows the conflict stands still
  const run = await runAgent(request, sessions.admin, task.id, BRANCH);
  await waitDelivery(request, sessions.admin, run.id);
  await openTask(page, project.id, task.id);
  await expandSection(page, "Agent run");
  await expect(line(page).getByText("Conflict", { exact: true })).toBeVisible();
  await expect(line(page)).toContainText("The branch changed while the agent was working. Run the agent again. Move the task to Doing, reassign it to a person, then hand it over to the agent again.");
  await expect(line(page).getByRole("button")).toHaveCount(0);
  await expandSection(page, "Change proposal");
  await expect(region(page, "Change proposal").getByText(/^git apply/)).toBeVisible();
  await expandSection(page, "Activity");
  await expect(region(page, "Activity").getByText(/could not deliver the change: The branch changed/)).toBeVisible();
  await screenshot(page, "task-conflict", line(page));

  // Step by step as the text says. Nobody asks for a sync.
  await page.getByRole("link", { name: "Back to board" }).click();
  await page.getByRole("button", { name: `Move ${task.key} to…` }).click();
  await page.getByRole("menuitem", { name: /^Doing/ }).click();
  await page.getByRole("region", { name: "Doing", exact: true }).getByRole("link", { name: task.title, exact: true }).click();
  const reassign = page.getByRole("button", { name: "Reassign", exact: true });
  const dialog = page.getByRole("dialog");
  await reassign.first().click();
  await dialog.getByRole("option", { name: /Ada Lovelace/ }).click();
  await dialog.getByRole("button", { name: "Reassign", exact: true }).click();
  await expect(dialog).toBeHidden();
  await repository.waitHeld("fetch-advertisement");
  await reassign.click();
  await dialog.getByRole("group", { name: "New assignee" }).getByText("AI Agent", { exact: true }).click();
  await dialog.getByLabel("Instruction for the AI Agent").fill("Greet the reader of the README by the name of the product.");
  await expect(dialog.getByLabel("Working branch")).toHaveValue(BRANCH);
  const submit = dialog.getByRole("button", { name: "Reassign to AI Agent" });
  await expect(dialog.getByText("The repository is syncing the latest changes of the branch.").first()).toBeVisible();
  await expect(submit).toHaveAttribute("aria-disabled", "true");
  await repository.release();
  await expect(submit).not.toHaveAttribute("aria-disabled", "true", { timeout: 30_000 });
  await submit.click();
  await expect(dialog).toBeHidden();
  await expandSection(page, "Agent run");
  await expect(line(page).getByText("Delivered", { exact: true })).toBeVisible({ timeout: 60_000 });
  const { refs } = await repository.state();
  expect((await repository.commit(BRANCH)).parents).toEqual([person]);
  await expect(line(page)).toContainText(refs[`refs/heads/${BRANCH}`].slice(0, 7));
});

test("a refused push and a failed pull request name the reason, and Retry delivery finishes them", async ({ page, request }) => {
  const { repository, project, task } = await setUp(request);
  await repository.set({ permissions: { write: false, pullRequests: false } });
  const run = await runAgent(request, sessions.admin, task.id, BRANCH);
  await waitDelivery(request, sessions.admin, run.id);
  await openTask(page, project.id, task.id);
  await expandSection(page, "Agent run");
  await expect(line(page).getByText("Failed", { exact: true })).toBeVisible();
  await expect(line(page)).toContainText("The stored token may not push.");
  await screenshot(page, "task-push-refused", line(page));

  await repository.set({ permissions: { write: true } });
  await line(page).getByRole("button", { name: "Retry delivery" }).click();
  await expect(line(page)).toContainText("Pushed. The pull request could not be created. The stored token may not open pull requests.", { timeout: 30_000 });

  await repository.set({ permissions: { pullRequests: true } });
  await line(page).getByRole("button", { name: "Retry delivery" }).click();
  await expect(line(page).getByText("Delivered", { exact: true })).toBeVisible({ timeout: 30_000 });
  await expectPullRequestLink(line(page).getByRole("link", { name: "Pull request #1" }), repository);
  expect(await repository.steps("push")).toBe(1);
});

test("a cancelled second run keeps the delivery of the first one visible, with its retry", async ({ page, request }) => {
  const { repository, project, task } = await setUp(request);
  await repository.set({ permissions: { pullRequests: false } });
  const first = await runAgent(request, sessions.admin, task.id, BRANCH);
  expect(await waitDelivery(request, sessions.admin, first.id)).toMatchObject({ status: "Pushed", failureCode: "PullRequestPermissionDenied" });
  await waitSynced(request, sessions.admin, project.id);
  await takeBack(request, sessions.admin, task.id);
  // Without a Worker the second run stays queued until it is cancelled.
  stopWorker();
  try {
    const queued = await requestHandOver(request, sessions.admin, task.id, BRANCH);
    expect(queued.status(), await queued.text()).toBe(202);
    await openTask(page, project.id, task.id);
    await expandSection(page, "Agent run");
    await region(page, "Agent run").getByRole("button", { name: "Cancel run" }).click();
    await expect(region(page, "Agent run").getByText("Cancelled", { exact: true }).first()).toBeVisible({ timeout: 30_000 });
  } finally {
    startWorker();
  }
  await reloadApp(page);
  await expandSection(page, "Agent run");
  const earlier = region(page, "Agent run").getByRole("group", { name: "Delivery of an earlier run" });
  await expect(earlier.getByText(/^Earlier run, started /)).toBeVisible();
  await expect(earlier.getByText("Pushed", { exact: true })).toBeVisible();
  await expect(earlier).toContainText("The pull request could not be created. The stored token may not open pull requests.");
  await expect(line(page)).toHaveCount(0);

  await repository.set({ permissions: { pullRequests: true } });
  await earlier.getByRole("button", { name: "Retry delivery" }).click();
  await expect(earlier.getByText("Delivered", { exact: true })).toBeVisible({ timeout: 60_000 });
  await expectPullRequestLink(earlier.getByRole("link", { name: "Pull request #1" }), repository);
  expect(await repository.steps("push")).toBe(1);
});

test("without agent push the dialog says patch and the task shows no delivery", async ({ page, request }) => {
  const { project, task } = await setUp(request, { allow: false });
  await openTask(page, project.id, task.id);
  await page.getByRole("button", { name: "Assign", exact: true }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("group", { name: "New assignee" }).getByText("AI Agent", { exact: true }).click();
  await expect(dialog.getByText("Changes stay in TaskPilot as a patch.")).toBeVisible();
  await dialog.getByRole("button", { name: "Cancel" }).click();

  await runAgent(request, sessions.admin, task.id, BRANCH);
  await reloadApp(page);
  await expandSection(page, "Agent run");
  await expandSection(page, "Change proposal");
  await expect(region(page, "Change proposal").getByText(/^git apply/)).toBeVisible();
  await expect(page.getByRole("group", { name: "Delivery" })).toHaveCount(0);
});

test("the token is nowhere: logs, database, broker, clones", async () => {
  expectTokenNowhere();
});
