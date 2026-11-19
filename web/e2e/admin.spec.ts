import path from "node:path";
import { expect, test, type Page } from "@playwright/test";
import { ADA_EMAIL, MEMBER_PASSWORD, signIn } from "./support";

// UI E2E of the admin screens (task 3.2, U10/U11) against the running stack. Each test creates its own data with unique
// names. Screenshots (1440x900) go to docs/orchestration/users-rbac/screens (or SCREENSHOT_DIR), see ADR 0064.
const shots = process.env.SCREENSHOT_DIR
  ? path.resolve(process.env.SCREENSHOT_DIR)
  : path.resolve(__dirname, "../../docs/orchestration/users-rbac/screens");

function sfx() {
  return `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;
}

function letters(n: number) {
  return Array.from({ length: n }, () => String.fromCharCode(65 + Math.floor(Math.random() * 26))).join("");
}

async function openAdminTab(page: Page, tab: "Users" | "Teams" | "Projects") {
  await page.goto("/admin");
  await expect(page.getByRole("heading", { level: 1, name: "Admin" })).toBeVisible();
  await page.getByRole("tab", { name: tab }).click();
  await expect(page.getByRole("tab", { name: tab, selected: true })).toBeVisible();
}

test.describe("admin UI", () => {
  test("admin creates a user, a team and a project, grants access; the member then sees the project", async ({ page, browser }) => {
    const s = sfx();
    const user = { email: `ui.${s}@taskpilot.example`, name: `UI User ${s}`, password: `Passw0rd-${s}-long` };
    const team = `UI Team ${s}`;
    const project = { name: `UI Project ${s}`, key: letters(8) };

    await signIn(page);
    // The sidebar entry is named "Admin" for administrators.
    await expect(page.getByRole("link", { name: "Admin", exact: true })).toBeVisible();

    // --- Users tab: New user ---
    await openAdminTab(page, "Users");
    await page.getByRole("button", { name: "New user" }).click();
    const userDialog = page.getByRole("dialog", { name: "New user" });
    await userDialog.getByLabel("Email").fill(user.email);
    await userDialog.getByLabel("Display name").fill(user.name);
    await userDialog.getByLabel("Initial password").fill(user.password);
    await userDialog.getByLabel("Role").selectOption("Member");
    await userDialog.getByRole("button", { name: "Create user" }).click();
    await expect(userDialog).toBeHidden();
    const userRow = page.getByRole("row", { name: new RegExp(user.email.replace(/\./g, "\\.")) });
    await expect(userRow).toBeVisible();
    await expect(userRow).toContainText("Member");

    // --- Teams tab: New team, add the user ---
    await openAdminTab(page, "Teams");
    await page.getByRole("button", { name: "New team" }).click();
    const teamDialog = page.getByRole("dialog", { name: "New team" });
    await teamDialog.getByLabel("Team name").fill(team);
    await teamDialog.getByRole("button", { name: "Create team" }).click();
    await expect(teamDialog).toBeHidden();
    await page.getByRole("button", { name: `Manage ${team}` }).click();
    await page.getByLabel("Add member").selectOption({ label: `${user.name} (${user.email})` });
    await page.getByRole("button", { name: "Add", exact: true }).click();
    await expect(page.getByRole("button", { name: `Remove ${user.name} from ${team}` })).toBeVisible();

    // --- Projects tab: New project, grant the team ---
    await openAdminTab(page, "Projects");
    await page.getByRole("button", { name: "New project" }).click();
    const projectDialog = page.getByRole("dialog", { name: "New project" });
    await projectDialog.getByLabel("Name").fill(project.name);
    await projectDialog.getByLabel("Key").fill(project.key);
    await projectDialog.getByRole("button", { name: "Create project" }).click();
    await expect(projectDialog).toBeHidden();
    await expect(page.getByRole("row", { name: new RegExp(project.key) })).toBeVisible();
    await page.getByRole("button", { name: `Manage access to ${project.name}` }).click();
    const accessDialog = page.getByRole("dialog", { name: `Access to ${project.name}` });
    await accessDialog.getByLabel("Grant access to a team").selectOption({ label: team });
    await accessDialog.getByRole("button", { name: "Grant" }).click();
    await expect(accessDialog.getByRole("button", { name: `Revoke ${team} from ${project.name}` })).toBeVisible();
    await accessDialog.getByRole("button", { name: "Close" }).click();

    // --- The member signs in (own browser context) and sees the project, but has no admin entry ---
    const memberCtx = await browser.newContext();
    try {
      const member = await memberCtx.newPage();
      await signIn(member, user.email, user.password);
      await expect(member.getByRole("heading", { level: 2, name: project.name })).toBeVisible();
      await expect(member.getByRole("link", { name: "Admin", exact: true })).toHaveCount(0);
      await expect(member.getByRole("button", { name: "+ New project" })).toHaveCount(0);
    } finally {
      await memberCtx.close();
    }

    // --- Revoke in the UI: the project disappears for the member on the next load ---
    await page.getByRole("button", { name: `Manage access to ${project.name}` }).click();
    await page.getByRole("dialog", { name: `Access to ${project.name}` }).getByRole("button", { name: `Revoke ${team} from ${project.name}` }).click();
    await expect(page.getByRole("dialog", { name: `Access to ${project.name}` }).getByRole("button", { name: `Revoke ${team} from ${project.name}` })).toHaveCount(0);
    await page.getByRole("dialog", { name: `Access to ${project.name}` }).getByRole("button", { name: "Close" }).click();

    // --- Archive then unarchive: the archived project stays listed so it can be restored (review 1 #1) ---
    await page.getByRole("button", { name: `Archive ${project.name}` }).click();
    const archivedRow = page.getByRole("row", { name: new RegExp(project.key) });
    await expect(archivedRow.getByText("Archived")).toBeVisible();
    await page.getByRole("button", { name: `Unarchive ${project.name}` }).click();
    await expect(archivedRow.getByText("Active")).toBeVisible();
  });

  test("a member cannot open /admin and has no sidebar entry", async ({ page }) => {
    test.skip(!MEMBER_PASSWORD, "needs E2E_MEMBER_PASSWORD or Seed__DemoPassword");
    await signIn(page, ADA_EMAIL, MEMBER_PASSWORD);
    await expect(page.getByRole("link", { name: "Admin", exact: true })).toHaveCount(0);
    await page.goto("/admin");
    await expect(page.getByRole("heading", { level: 1, name: "Page not found" })).toBeVisible();
    await expect(page.getByRole("tab", { name: "Users" })).toHaveCount(0);
    // The page is not rendered as the admin screen and the New project button is hidden on Projects.
    await page.goto("/projects");
    await expect(page.getByRole("heading", { level: 1, name: "Projects" })).toBeVisible();
    await expect(page.getByRole("button", { name: "+ New project" })).toHaveCount(0);
  });

  test("changing the password signs out and shows the notice on /login", async ({ page, request }) => {
    const s = sfx();
    const email = `pw.${s}@taskpilot.example`;
    const password = `Passw0rd-${s}-long`;
    const newPassword = `Changed-${s}-long`;
    // Own user created through the API with the shared admin login, never a seeded one.
    const { sharedSession } = await import("./support");
    const admin = await sharedSession(request, "admin");
    const created = await request.post("/api/v1/admin/users", { headers: admin.headers, data: { email, displayName: `PW User ${s}`, password, role: "Member" } });
    expect(created.status(), await created.text()).toBe(201);

    await signIn(page, email, password);
    await page.getByRole("button", { expanded: false, name: /PW User/i }).click();
    await page.getByRole("menuitem", { name: "Change password" }).click();
    const dialog = page.getByRole("dialog", { name: "Change password" });
    await dialog.getByLabel("Current password").fill("wrong-current-password");
    await dialog.getByLabel("New password", { exact: true }).fill(newPassword);
    await dialog.getByLabel("Confirm new password").fill(newPassword);
    await dialog.getByRole("button", { name: "Change password" }).click();
    await expect(dialog.getByText(/current password is incorrect/i)).toBeVisible();
    await dialog.getByLabel("Current password").fill(password);
    await dialog.getByRole("button", { name: "Change password" }).click();
    await expect(page).toHaveURL(/\/login\?notice=password-changed/);
    await expect(page.getByText("Password changed, sign in again")).toBeVisible();
  });

  test("screenshots: users, teams, projects tabs and the change-password dialog", async ({ page }) => {
    await signIn(page);
    await openAdminTab(page, "Users");
    await expect(page.getByRole("row").nth(1)).toBeVisible();
    await page.screenshot({ path: path.join(shots, "admin-users.png") });

    await openAdminTab(page, "Teams");
    await expect(page.getByRole("button", { name: "New team" })).toBeVisible();
    const manage = page.getByRole("button", { name: /^Manage / }).first();
    if (await manage.count()) await manage.click();
    await page.screenshot({ path: path.join(shots, "admin-teams.png") });

    await openAdminTab(page, "Projects");
    await expect(page.getByRole("row").nth(1)).toBeVisible();
    await page.screenshot({ path: path.join(shots, "admin-projects.png") });

    await page.getByRole("button", { expanded: false, name: /admin/i }).click();
    await page.getByRole("menuitem", { name: "Change password" }).click();
    await expect(page.getByRole("dialog", { name: "Change password" })).toBeVisible();
    await page.screenshot({ path: path.join(shots, "change-password-dialog.png") });
    await page.keyboard.press("Escape");
    await expect(page.getByRole("dialog", { name: "Change password" })).toBeHidden();
  });
});
