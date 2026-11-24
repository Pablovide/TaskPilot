import { useMutation, useQueries, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, allPages, request, requestWithStatus } from "./client";
import { setAccessToken } from "./token";
import type {
  AddTeamMemberRequest,
  AiProvider,
  AiProviderTestResult,
  ChangePasswordRequest,
  ChangeRoleRequest,
  ConfigureAiProviderRequest,
  CreateProjectRequest,
  CreateTeamRequest,
  CreateUserRequest,
  GrantProjectAccessRequest,
  Project,
  ProjectAccess,
  ProjectAccessList,
  Role,
  Team,
  TeamList,
  User,
} from "./types";

const json = (body: unknown) => JSON.stringify(body);
const enc = encodeURIComponent;

// Operations (operationId in the trailing comment) against docs/api; no mock layer (B8).
export const listUsers = () => allPages<User>("/admin/users"); // ListUsers (follows nextCursor)
export const createUser = (body: CreateUserRequest) => request<User>("/admin/users", { method: "POST", body: json(body) }); // CreateUser
export const changeUserRole = (userId: string, role: Role) =>
  request<User>(`/admin/users/${enc(userId)}/role`, { method: "PUT", body: json({ role } satisfies ChangeRoleRequest) }); // ChangeUserRole
export const deactivateUser = (userId: string) => request<User>(`/admin/users/${enc(userId)}/deactivation`, { method: "POST" }); // DeactivateUser
export const reactivateUser = (userId: string) => request<User>(`/admin/users/${enc(userId)}/reactivation`, { method: "POST" }); // ReactivateUser

export const listTeams = () => request<TeamList>("/teams"); // ListTeams
export const createTeam = (body: CreateTeamRequest) => request<Team>("/teams", { method: "POST", body: json(body) }); // CreateTeam
export const addTeamMember = (teamId: string, userId: string) =>
  request<Team>(`/teams/${enc(teamId)}/members`, { method: "POST", body: json({ userId } satisfies AddTeamMemberRequest) }); // AddTeamMember
export const removeTeamMember = (teamId: string, userId: string) =>
  request<void>(`/teams/${enc(teamId)}/members/${enc(userId)}`, { method: "DELETE" }); // RemoveTeamMember

export const createProject = (body: CreateProjectRequest) => request<Project>("/projects", { method: "POST", body: json(body) }); // CreateProject
export const archiveProject = (projectId: string) => request<Project>(`/projects/${enc(projectId)}/archival`, { method: "POST" }); // ArchiveProject
export const unarchiveProject = (projectId: string) => request<Project>(`/projects/${enc(projectId)}/archival`, { method: "DELETE" }); // UnarchiveProject
export const listProjectAccess = (projectId: string) => request<ProjectAccessList>(`/projects/${enc(projectId)}/access`); // ListProjectAccess
export const grantProjectAccess = (projectId: string, teamId: string) =>
  request<ProjectAccess>(`/projects/${enc(projectId)}/access`, { method: "POST", body: json({ teamId } satisfies GrantProjectAccessRequest) }); // GrantProjectAccess
export const revokeProjectAccess = (projectId: string, teamId: string) =>
  request<void>(`/projects/${enc(projectId)}/access/${enc(teamId)}`, { method: "DELETE" }); // RevokeProjectAccess

/** GetAiProvider. 404 `Agents.ProviderNotConfigured` is the empty state, not an error: resolves to null. */
export async function getAiProvider(): Promise<AiProvider | null> {
  try {
    return await request<AiProvider>("/admin/ai-provider");
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) return null;
    throw error;
  }
} // GetAiProvider

/** ConfigureAiProvider (upsert). `created` is true for 201 (first configuration), false for 200. */
export async function configureAiProvider(body: ConfigureAiProviderRequest): Promise<{ provider: AiProvider; created: boolean }> {
  const { data, status } = await requestWithStatus<AiProvider>("/admin/ai-provider", { method: "PUT", body: json(body) });
  return { provider: data, created: status === 201 };
} // ConfigureAiProvider

/** TestAiProvider: tests the SAVED configuration (no body). A provider failure is a 200 with `ok: false`. */
export const testAiProvider = () => request<AiProviderTestResult>("/admin/ai-provider/test", { method: "POST" }); // TestAiProvider

export const changeMyPassword = (body: ChangePasswordRequest) => request<void>("/me/password", { method: "PUT", body: json(body) }); // ChangeMyPassword

export const adminKeys = {
  users: ["admin", "users"] as const,
  teams: ["admin", "teams"] as const,
  projectAccess: (projectId: string) => ["admin", "project-access", projectId] as const,
  allProjectAccess: ["admin", "project-access"] as const,
  aiProvider: ["admin", "ai-provider"] as const,
};

/** The sidebar and the Projects page share this key. */
const PROJECTS = ["projects"] as const;

export const useUsers = () => useQuery({ queryKey: adminKeys.users, queryFn: listUsers });
export const useTeams = () => useQuery({ queryKey: adminKeys.teams, queryFn: listTeams });

export const useAiProvider = () => useQuery({ queryKey: adminKeys.aiProvider, queryFn: getAiProvider });

/** Configure invalidates the provider query. Test is a plain mutation: its result is never cached. */
export function useAiProviderMutations() {
  const qc = useQueryClient();
  return {
    configure: useMutation({
      mutationFn: configureAiProvider,
      onSuccess: ({ provider }) => {
        qc.setQueryData(adminKeys.aiProvider, provider);
        return qc.invalidateQueries({ queryKey: adminKeys.aiProvider });
      },
    }),
    test: useMutation({ mutationFn: testAiProvider }),
  };
}

/** One ListProjectAccess per project (the contract has no bulk read). */
export function useProjectAccessMap(projects: readonly Project[]) {
  return useQueries({
    queries: projects.map((p) => ({ queryKey: adminKeys.projectAccess(p.id), queryFn: () => listProjectAccess(p.id) })),
    combine: (results) => ({
      byProject: new Map(projects.map((p, i) => [p.id, results[i]?.data?.items] as const)),
      isPending: results.some((r) => r.isPending),
    }),
  });
}

export function useAdminMutations() {
  const qc = useQueryClient();
  const refreshUsers = () => qc.invalidateQueries({ queryKey: adminKeys.users });
  // Team membership changes the teams column, the teams list and the projects' member counts.
  const refreshTeams = () => Promise.all([qc.invalidateQueries({ queryKey: adminKeys.teams }), qc.invalidateQueries({ queryKey: PROJECTS })]);
  const refreshProjects = () =>
    Promise.all([qc.invalidateQueries({ queryKey: PROJECTS }), qc.invalidateQueries({ queryKey: adminKeys.allProjectAccess })]);
  type Pair = { teamId: string; userId: string };
  type Grant = { projectId: string; teamId: string };
  return {
    createUser: useMutation({ mutationFn: createUser, onSuccess: refreshUsers }),
    changeUserRole: useMutation({ mutationFn: (v: { userId: string; role: Role }) => changeUserRole(v.userId, v.role), onSuccess: refreshUsers }),
    deactivateUser: useMutation({ mutationFn: deactivateUser, onSuccess: refreshUsers }),
    reactivateUser: useMutation({ mutationFn: reactivateUser, onSuccess: refreshUsers }),
    createTeam: useMutation({ mutationFn: createTeam, onSuccess: refreshTeams }),
    addTeamMember: useMutation({ mutationFn: (v: Pair) => addTeamMember(v.teamId, v.userId), onSuccess: refreshTeams }),
    removeTeamMember: useMutation({ mutationFn: (v: Pair) => removeTeamMember(v.teamId, v.userId), onSuccess: refreshTeams }),
    createProject: useMutation({ mutationFn: createProject, onSuccess: refreshProjects }),
    archiveProject: useMutation({ mutationFn: archiveProject, onSuccess: refreshProjects }),
    unarchiveProject: useMutation({ mutationFn: unarchiveProject, onSuccess: refreshProjects }),
    grantProjectAccess: useMutation({ mutationFn: (v: Grant) => grantProjectAccess(v.projectId, v.teamId), onSuccess: refreshProjects }),
    revokeProjectAccess: useMutation({ mutationFn: (v: Grant) => revokeProjectAccess(v.projectId, v.teamId), onSuccess: refreshProjects }),
  };
}

/**
 * After ChangeMyPassword 204 the server has revoked every session and cleared `tp_refresh`: drop the in-memory token and do a full
 * navigation (resets all client state) to /login with the notice.
 */
export function signOutAfterPasswordChange() {
  setAccessToken(null);
  // eslint-disable-next-line @next/next/no-location-assign-relative-destination
  window.location.href = "/login?notice=password-changed";
}
