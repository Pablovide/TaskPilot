import { expect, test, type APIRequestContext, type APIResponse } from "@playwright/test";
import {
  loginRaw,
  loginWithRefresh,
  refreshCookieOf,
  refreshWith,
  sharedSession,
  type ApiSession,
  type Login,
} from "./support";

// API-level E2E of users, teams, project access and login (task 3.2, U11) against the running stack. Every test creates its
// own users, team and project with unique names and depends on no other test's data or order. Seeded users are only used
// as callers (ada) or as the administrator; their role, activity and password are never changed (see the LastAdmin test).
const API = "/api/v1";
const ZERO_ID = "00000000-0000-4000-8000-000000000000";

let admin: ApiSession;
let ada: ApiSession;

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(150_000);
  const ctx = await playwright.request.newContext({ baseURL });
  admin = await sharedSession(ctx, "admin");
  ada = await sharedSession(ctx, "ada");
  // Sweep: demote active administrators this suite created in an earlier, interrupted run (e2e.*), so the LastAdmin test
  // sees the seeded admin as the only active administrator.
  const list = await ctx.get(`${API}/admin/users?limit=200`, { headers: admin.headers });
  if (list.status() === 200) {
    for (const u of ((await list.json()) as Json).items as Json[]) {
      if (u.role === "Admin" && u.isActive && String(u.email).startsWith("e2e.")) {
        await ctx.put(`${API}/admin/users/${u.id}/role`, { headers: admin.headers, data: { role: "Member" } });
      }
    }
  }
  await ctx.dispose();
});

// eslint-disable-next-line @typescript-eslint/no-explicit-any
type Json = Record<string, any>;

function sfx() {
  return `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;
}

function letters(n: number) {
  return Array.from({ length: n }, () => String.fromCharCode(65 + Math.floor(Math.random() * 26))).join("");
}

async function expectProblem(res: APIResponse, status: number, code: string) {
  expect(res.status(), await res.text()).toBe(status);
  expect(res.headers()["content-type"]).toContain("application/problem+json");
  const body = (await res.json()) as Json;
  expect(body.code).toBe(code);
  return body;
}

type NewUser = { id: string; email: string; password: string };

async function createUser(request: APIRequestContext, role: "Member" | "Admin" = "Member"): Promise<NewUser> {
  const s = sfx();
  const user = { email: `e2e.${s}@taskpilot.example`, password: `Passw0rd-${s}-long`, displayName: `E2E User ${s}` };
  const res = await request.post(`${API}/admin/users`, { headers: admin.headers, data: { ...user, role } });
  expect(res.status(), await res.text()).toBe(201);
  const body = (await res.json()) as Json;
  expect(body.role).toBe(role);
  expect(body.isActive).toBe(true);
  expect(body.password).toBeUndefined();
  expect(body.passwordHash).toBeUndefined();
  return { id: body.id, email: user.email, password: user.password };
}

async function createTeam(request: APIRequestContext, name = `E2E Team ${sfx()}`): Promise<Json> {
  const res = await request.post(`${API}/teams`, { headers: admin.headers, data: { name } });
  expect(res.status(), await res.text()).toBe(201);
  return (await res.json()) as Json;
}

async function createProject(request: APIRequestContext, key = letters(8)): Promise<Json> {
  const res = await request.post(`${API}/projects`, { headers: admin.headers, data: { name: `E2E Project ${sfx()}`, key } });
  expect(res.status(), await res.text()).toBe(201);
  return (await res.json()) as Json;
}

async function addMember(request: APIRequestContext, teamId: string, userId: string) {
  const res = await request.post(`${API}/teams/${teamId}/members`, { headers: admin.headers, data: { userId } });
  expect(res.status(), await res.text()).toBe(201);
}

async function grant(request: APIRequestContext, projectId: string, teamId: string) {
  const res = await request.post(`${API}/projects/${projectId}/access`, { headers: admin.headers, data: { teamId } });
  expect(res.status(), await res.text()).toBe(201);
}

async function projectIdsOf(request: APIRequestContext, s: ApiSession): Promise<string[]> {
  const res = await request.get(`${API}/projects`, { headers: s.headers });
  expect(res.status(), await res.text()).toBe(200);
  return ((await res.json()) as Json).items.map((p: Json) => p.id);
}

test.describe("authorization of administrator operations", () => {
  test("a seeded member gets 403 Auth.AdminRequired on every administrator operation", async ({ request }) => {
    const calls: Array<[string, () => Promise<APIResponse>]> = [
      ["CreateUser", () => request.post(`${API}/admin/users`, { headers: ada.headers, data: { email: `x.${sfx()}@taskpilot.example`, displayName: "X", password: "Passw0rd-long-enough", role: "Member" } })],
      ["ListUsers", () => request.get(`${API}/admin/users`, { headers: ada.headers })],
      ["GetUser", () => request.get(`${API}/admin/users/${ZERO_ID}`, { headers: ada.headers })],
      ["ChangeUserRole", () => request.put(`${API}/admin/users/${ZERO_ID}/role`, { headers: ada.headers, data: { role: "Admin" } })],
      ["DeactivateUser", () => request.post(`${API}/admin/users/${ZERO_ID}/deactivation`, { headers: ada.headers })],
      ["CreateTeam", () => request.post(`${API}/teams`, { headers: ada.headers, data: { name: `E2E ${sfx()}` } })],
      ["CreateProject", () => request.post(`${API}/projects`, { headers: ada.headers, data: { name: "X project", key: letters(8) } })],
      ["GrantProjectAccess", () => request.post(`${API}/projects/${ZERO_ID}/access`, { headers: ada.headers, data: { teamId: ZERO_ID } })],
    ];
    for (const [name, call] of calls) {
      const res = await call();
      expect(res.status(), `${name}: ${await res.text()}`).toBe(403);
      expect(res.headers()["content-type"], name).toContain("application/problem+json");
      expect(((await res.json()) as Json).code, name).toBe("Auth.AdminRequired");
    }
  });

  test("admin creates a user, the user logs in and is refused 403 on an admin operation", async ({ request }) => {
    const u = await createUser(request);
    const login = await loginWithRefresh(request, u.email, u.password);
    expect(login.role).toBe("Member");
    const res = await request.get(`${API}/admin/users`, { headers: login.session.headers });
    await expectProblem(res, 403, "Auth.AdminRequired");
    // the user is listed for the admin
    const got = await request.get(`${API}/admin/users/${u.id}`, { headers: admin.headers });
    expect(got.status()).toBe(200);
    expect(((await got.json()) as Json).email).toBe(u.email);
  });

  test("no token gives 401 problem+json", async ({ request }) => {
    const res = await request.get(`${API}/admin/users`);
    expect(res.status()).toBe(401);
    expect(res.headers()["content-type"]).toContain("application/problem+json");
  });
});

test.describe("team and project access", () => {
  test("grant shows the project and its board to a team member; revoke gives 404 on the next request", async ({ request }) => {
    const u = await createUser(request);
    const { session } = await loginWithRefresh(request, u.email, u.password);
    const team = await createTeam(request);
    const project = await createProject(request);

    // Nothing yet: not listed, board and project are 404 (never 403).
    expect(await projectIdsOf(request, session)).not.toContain(project.id);
    await expectProblem(await request.get(`${API}/projects/${project.id}/board`, { headers: session.headers }), 404, "Projects.NotFound");

    await addMember(request, team.id, u.id);
    await grant(request, project.id, team.id);

    // The same access token sees the project at once (access is evaluated per request).
    expect(await projectIdsOf(request, session)).toContain(project.id);
    const board = await request.get(`${API}/projects/${project.id}/board`, { headers: session.headers });
    expect(board.status(), await board.text()).toBe(200);
    expect((await request.get(`${API}/projects/${project.id}`, { headers: session.headers })).status()).toBe(200);
    const members = await request.get(`${API}/projects/${project.id}/members`, { headers: session.headers });
    expect(members.status()).toBe(200);
    expect(JSON.stringify(await members.json())).toContain(u.id);

    const revoke = await request.delete(`${API}/projects/${project.id}/access/${team.id}`, { headers: admin.headers });
    expect(revoke.status(), await revoke.text()).toBe(204);
    await expectProblem(await request.get(`${API}/projects/${project.id}/board`, { headers: session.headers }), 404, "Projects.NotFound");
    expect(await projectIdsOf(request, session)).not.toContain(project.id);
  });

  test("removing the user from the team takes access away on the next request", async ({ request }) => {
    const u = await createUser(request);
    const { session } = await loginWithRefresh(request, u.email, u.password);
    const team = await createTeam(request);
    const project = await createProject(request);
    await addMember(request, team.id, u.id);
    await grant(request, project.id, team.id);
    expect((await request.get(`${API}/projects/${project.id}/board`, { headers: session.headers })).status()).toBe(200);

    const del = await request.delete(`${API}/teams/${team.id}/members/${u.id}`, { headers: admin.headers });
    expect(del.status(), await del.text()).toBe(204);
    await expectProblem(await request.get(`${API}/projects/${project.id}/board`, { headers: session.headers }), 404, "Projects.NotFound");
    // removing again: the member is no longer in the team
    await expectProblem(await request.delete(`${API}/teams/${team.id}/members/${u.id}`, { headers: admin.headers }), 404, "Identity.MemberNotInTeam");
  });

  test("a member sees only their own teams; an admin sees all", async ({ request }) => {
    const u = await createUser(request);
    const { session } = await loginWithRefresh(request, u.email, u.password);
    const mine = await createTeam(request);
    const other = await createTeam(request);
    await addMember(request, mine.id, u.id);

    const list = await request.get(`${API}/teams`, { headers: session.headers });
    expect(list.status()).toBe(200);
    const ids = ((await list.json()) as Json).items.map((t: Json) => t.id);
    expect(ids).toContain(mine.id);
    expect(ids).not.toContain(other.id);
    expect((await request.get(`${API}/teams/${mine.id}`, { headers: session.headers })).status()).toBe(200);
    await expectProblem(await request.get(`${API}/teams/${other.id}`, { headers: session.headers }), 404, "Common.NotFound");

    const all = await request.get(`${API}/teams`, { headers: admin.headers });
    const adminIds = ((await all.json()) as Json).items.map((t: Json) => t.id);
    expect(adminIds).toEqual(expect.arrayContaining([mine.id, other.id]));
  });
});

test.describe("sessions and roles", () => {
  test("role change to Admin revokes old refresh tokens; the next login and its refresh carry admin rights", async ({ request, playwright, baseURL }) => {
    const u = await createUser(request);
    const before = await loginWithRefresh(request, u.email, u.password);
    expect((await request.get(`${API}/admin/users`, { headers: before.session.headers })).status()).toBe(403);

    try {
      const promote = await request.put(`${API}/admin/users/${u.id}/role`, { headers: admin.headers, data: { role: "Admin" } });
      expect(promote.status(), await promote.text()).toBe(200);
      expect(((await promote.json()) as Json).role).toBe("Admin");

      // U4: a refresh token issued before the role change is dead.
      const stale = await refreshWith(playwright, baseURL, before.refreshToken);
      expect(stale.status).toBe(401);
      expect(stale.contentType).toContain("application/problem+json");

      // DECISION: the contract (U4) revokes every refresh token on a role change, so the user signs in again to get the new
      // role; the refresh after that login returns a token with admin rights.
      const after = await loginWithRefresh(request, u.email, u.password);
      expect(after.role).toBe("Admin");
      const refreshed = await refreshWith(playwright, baseURL, after.refreshToken);
      expect(refreshed.status, JSON.stringify(refreshed.body)).toBe(200);
      expect(refreshed.body.user.role).toBe("Admin");
      const asAdmin = await request.get(`${API}/admin/users`, { headers: { Authorization: `Bearer ${refreshed.body.accessToken}` } });
      expect(asAdmin.status(), await asAdmin.text()).toBe(200);
    } finally {
      // Leave no extra active administrator behind: the LastAdmin test relies on the seeded admin being the only one.
      await request.put(`${API}/admin/users/${u.id}/role`, { headers: admin.headers, data: { role: "Member" } });
    }
  });

  test("demoting back to Member also kills old refresh tokens", async ({ request, playwright, baseURL }) => {
    const u = await createUser(request, "Admin");
    try {
      const login = await loginWithRefresh(request, u.email, u.password);
      expect(login.role).toBe("Admin");
      const demote = await request.put(`${API}/admin/users/${u.id}/role`, { headers: admin.headers, data: { role: "Member" } });
      expect(demote.status(), await demote.text()).toBe(200);
      expect((await refreshWith(playwright, baseURL, login.refreshToken)).status).toBe(401);
    } finally {
      await request.put(`${API}/admin/users/${u.id}/role`, { headers: admin.headers, data: { role: "Member" } });
    }
  });

  test("deactivate: refresh 401 and login 401; reactivate lets the user sign in again", async ({ request, playwright, baseURL }) => {
    const u = await createUser(request);
    const login = await loginWithRefresh(request, u.email, u.password);

    const off = await request.post(`${API}/admin/users/${u.id}/deactivation`, { headers: admin.headers });
    expect(off.status(), await off.text()).toBe(200);
    expect(((await off.json()) as Json).isActive).toBe(false);

    const refreshed = await refreshWith(playwright, baseURL, login.refreshToken);
    expect(refreshed.status).toBe(401);
    expect(refreshed.contentType).toContain("application/problem+json");
    const relogin = await loginRaw(request, u.email, u.password);
    await expectProblem(relogin, 401, ((await relogin.json()) as Json).code);

    const on = await request.post(`${API}/admin/users/${u.id}/reactivation`, { headers: admin.headers });
    expect(on.status(), await on.text()).toBe(200);
    // Reactivating does not restore sessions (U5).
    expect((await refreshWith(playwright, baseURL, login.refreshToken)).status).toBe(401);
    const again = await loginWithRefresh(request, u.email, u.password);
    expect(again.role).toBe("Member");
  });

  test("LastAdmin: the only active administrator cannot be demoted or deactivated (409)", async ({ request }) => {
    // DECISION: the seeded admin is the only account that can trip LastAdmin, because every other administrator the suite
    // creates is demoted again. The test runs only if ListUsers shows exactly one active administrator. If the server wrongly
    // allowed the change, the (still valid, 15 min) admin token of this session restores the seeded admin before failing.
    const list = await request.get(`${API}/admin/users?limit=200`, { headers: admin.headers });
    expect(list.status(), await list.text()).toBe(200);
    const admins = ((await list.json()) as Json).items.filter((x: Json) => x.role === "Admin" && x.isActive);
    test.skip(admins.length !== 1, `needs exactly one active administrator, found ${admins.length} (remove leftovers and rerun)`);
    expect(admins[0].id).toBe(admin.userId);

    const demote = await request.put(`${API}/admin/users/${admin.userId}/role`, { headers: admin.headers, data: { role: "Member" } });
    if (demote.status() === 200) await request.put(`${API}/admin/users/${admin.userId}/role`, { headers: admin.headers, data: { role: "Admin" } });
    await expectProblem(demote, 409, "Identity.LastAdmin");

    const off = await request.post(`${API}/admin/users/${admin.userId}/deactivation`, { headers: admin.headers });
    if (off.status() === 200) await request.post(`${API}/admin/users/${admin.userId}/reactivation`, { headers: admin.headers });
    await expectProblem(off, 409, "Identity.LastAdmin");
  });

  test("ChangeMyPassword: wrong current 400, weak new 400, right 204 and the old session and password stop working", async ({ request, playwright, baseURL }) => {
    const u = await createUser(request);
    const login = await loginWithRefresh(request, u.email, u.password);
    const newPassword = `Changed-${sfx()}-long`;

    const wrong = await request.put(`${API}/me/password`, { headers: login.session.headers, data: { currentPassword: "not-the-password-1", newPassword } });
    const wrongBody = await expectProblem(wrong, 400, "Identity.CurrentPasswordIncorrect");
    expect(wrongBody.errors.currentPassword).toBeTruthy();

    const weak = await request.put(`${API}/me/password`, { headers: login.session.headers, data: { currentPassword: u.password, newPassword: "short" } });
    const weakBody = await expectProblem(weak, 400, "Identity.PasswordPolicy");
    expect(weakBody.errors.newPassword).toBeTruthy();

    // Still signed in after the failures.
    expect((await refreshWith(playwright, baseURL, login.refreshToken)).status).toBe(200);
    const login2 = await loginWithRefresh(request, u.email, u.password);

    const ok = await request.put(`${API}/me/password`, { headers: login2.session.headers, data: { currentPassword: u.password, newPassword } });
    expect(ok.status(), await ok.text()).toBe(204);
    // The refresh cookie is cleared in the response.
    expect(refreshCookieOf(ok) ?? "", "tp_refresh cleared").toBe("");
    expect(ok.headersArray().some((h) => h.name.toLowerCase() === "set-cookie" && h.value.startsWith("tp_refresh="))).toBe(true);

    // Every session is revoked, including the one used for the change.
    expect((await refreshWith(playwright, baseURL, login2.refreshToken)).status).toBe(401);
    expect((await refreshWith(playwright, baseURL, login.refreshToken)).status).toBe(401);
    const oldLogin = await loginRaw(request, u.email, u.password);
    expect(oldLogin.status()).toBe(401);
    const newLogin: Login = await loginWithRefresh(request, u.email, newPassword);
    expect(newLogin.role).toBe("Member");
  });
});

test.describe("conflicts", () => {
  test("duplicate email, team name and project key give 409", async ({ request }) => {
    const u = await createUser(request);
    const dupUser = await request.post(`${API}/admin/users`, {
      headers: admin.headers,
      data: { email: u.email.toUpperCase(), displayName: "Duplicate", password: "Passw0rd-long-enough", role: "Member" },
    });
    await expectProblem(dupUser, 409, "Identity.EmailTaken");

    const team = await createTeam(request);
    const dupTeam = await request.post(`${API}/teams`, { headers: admin.headers, data: { name: String(team.name).toLowerCase() } });
    await expectProblem(dupTeam, 409, "Identity.TeamNameTaken");

    const key = letters(9);
    await createProject(request, key);
    const dupProject = await request.post(`${API}/projects`, { headers: admin.headers, data: { name: `E2E Project ${sfx()}`, key } });
    await expectProblem(dupProject, 409, "Projects.KeyTaken");
  });

  test("duplicate team member, duplicate grant and unknown user are rejected", async ({ request }) => {
    const u = await createUser(request);
    const team = await createTeam(request);
    const project = await createProject(request);
    await addMember(request, team.id, u.id);
    await expectProblem(
      await request.post(`${API}/teams/${team.id}/members`, { headers: admin.headers, data: { userId: u.id } }),
      409,
      "Identity.MemberAlreadyInTeam",
    );
    await expectProblem(
      await request.post(`${API}/teams/${team.id}/members`, { headers: admin.headers, data: { userId: ZERO_ID } }),
      404,
      "Identity.UserNotFound",
    );
    await grant(request, project.id, team.id);
    await expectProblem(
      await request.post(`${API}/projects/${project.id}/access`, { headers: admin.headers, data: { teamId: team.id } }),
      409,
      "Projects.AccessAlreadyGranted",
    );
  });

  test("validation errors are problem+json with a code", async ({ request }) => {
    const badUser = await request.post(`${API}/admin/users`, {
      headers: admin.headers,
      data: { email: `v.${sfx()}@taskpilot.example`, displayName: "Short pw", password: "short", role: "Member" },
    });
    await expectProblem(badUser, 400, "Identity.PasswordPolicy");
    const badKey = await request.post(`${API}/projects`, { headers: admin.headers, data: { name: "Bad key", key: "a" } });
    expect(badKey.status()).toBe(400);
    expect(badKey.headers()["content-type"]).toContain("application/problem+json");
    expect(typeof ((await badKey.json()) as Json).code).toBe("string");
  });
});
