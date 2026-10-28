import { expect, test } from "@playwright/test";
import { ADMIN_EMAIL, COLUMNS, PROJECT_NAMES, openBoard, signIn } from "./support";

test.describe("walking skeleton smoke", () => {
  test("wrong password shows an error and stays on /login", async ({ page }) => {
    await page.goto("/login");
    await page.getByLabel("Email").fill(ADMIN_EMAIL);
    await page.getByLabel("Password").fill("definitely-not-the-password");
    await page.getByRole("button", { name: "Sign in" }).click();
    await expect(page.getByText("Invalid email or password.")).toBeVisible();
    await expect(page).toHaveURL(/\/login$/);
  });

  test("visiting /projects without a session ends on /login", async ({ page }) => {
    await page.goto("/projects");
    await expect(page).toHaveURL(/\/login$/);
    await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
  });

  test("sign in, browse projects and board, filter, log out", async ({ page, context }) => {
    await signIn(page);

    // Session hygiene: no token in web storage, refresh cookie is HttpOnly.
    const storage = await page.evaluate(() => ({
      local: Object.keys(window.localStorage),
      session: Object.keys(window.sessionStorage),
    }));
    expect(storage.local).toEqual([]);
    expect(storage.session).toEqual([]);
    const refresh = (await context.cookies()).find((c) => c.name === "tp_refresh");
    expect(refresh, "tp_refresh cookie").toBeDefined();
    expect(refresh?.httpOnly).toBe(true);
    expect(refresh?.sameSite).toBe("Strict");

    // Projects list shows the seeded projects.
    for (const name of PROJECT_NAMES) {
      await expect(page.getByRole("heading", { level: 2, name })).toBeVisible();
    }

    // Board: five columns, seeded cards, one Agent card and one Blocked card.
    await openBoard(page);
    for (const column of COLUMNS) {
      const region = page.getByRole("region", { name: column, exact: true });
      await expect(region).toBeVisible();
      await expect(region.getByRole("heading", { level: 3 }).first()).toBeVisible();
    }
    await expect(page.getByRole("heading", { level: 3, name: "Implement rate limiting on public endpoints" })).toBeVisible();
    await expect(page.getByText("Waiting for infrastructure access").or(page.getByText("Blocked", { exact: true })).first()).toBeVisible();

    // Assignee filter narrows to the AI Agent.
    const cards = page.getByRole("article");
    const allCount = await cards.count();
    expect(allCount).toBeGreaterThanOrEqual(9);
    await page.getByRole("tab", { name: "AI Agent" }).click();
    await expect(cards).toHaveCount(1);
    await expect(page.getByRole("heading", { level: 3, name: "Implement rate limiting on public endpoints" })).toBeVisible();
    await page.getByRole("tab", { name: "Blocked" }).click();
    await expect(cards).toHaveCount(1);
    await expect(page.getByRole("heading", { level: 3, name: "Migrate CI to the new runner" })).toBeVisible();
    await page.getByRole("tab", { name: "All" }).click();
    await expect(cards).toHaveCount(allCount);

    // Log out and the protected route redirects to /login.
    await page.getByRole("button", { expanded: false, name: /admin/i }).click();
    await page.getByRole("menuitem", { name: "Log out" }).click();
    await expect(page).toHaveURL(/\/login$/);
    await page.goto("/projects");
    await expect(page).toHaveURL(/\/login$/);
  });

  test("open a task from the board, see its detail and go back", async ({ page }) => {
    await signIn(page);
    await openBoard(page);
    const title = "Implement rate limiting on public endpoints";
    await page.getByRole("link", { name: title }).click();
    await expect(page).toHaveURL(/\/projects\/[^/]+\/tasks\/[^/]+$/);
    await expect(page.getByRole("heading", { level: 1, name: title })).toBeVisible();
    await expect(page.getByText(/^[A-Z]+-\d+$/).first()).toBeVisible();
    await expect(page.getByRole("heading", { level: 2, name: "Description" })).toBeVisible();
    await expect(page.getByRole("heading", { level: 2, name: /^Comments/ })).toBeVisible();
    await expect(page.getByRole("heading", { level: 2, name: "Activity" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Reassign" })).toBeDisabled();

    await page.getByRole("link", { name: "Back to board" }).click();
    await expect(page).toHaveURL(/\/projects\/[^/]+$/);
    await expect(page.getByRole("region", { name: "Backlog" })).toBeVisible();
  });
});
