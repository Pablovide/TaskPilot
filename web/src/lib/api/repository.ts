import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ApiError, listProjectMembers, listProjects, request } from "./client";
import { projectKeys } from "./tasks";
import type { Project, RepositoryBranchList, RepositoryLink, RepositoryLinkRequest, RepositorySyncStatus } from "./types";

const projectPath = (projectId: string) => `/projects/${encodeURIComponent(projectId)}`;
const repositoryPath = (projectId: string) => `${projectPath(projectId)}/repository`;

export const getProject = (projectId: string) => request<Project>(projectPath(projectId)); // GetProject

/** GetProjectRepository. 404 `Projects.RepositoryNotLinked` is the empty state: resolves to null. Any other 404 stays an error. */
export async function getProjectRepository(projectId: string): Promise<RepositoryLink | null> {
  try {
    return await request<RepositoryLink>(repositoryPath(projectId)); // GetProjectRepository
  } catch (error) {
    if (error instanceof ApiError && error.code === "Projects.RepositoryNotLinked") return null;
    throw error;
  }
}

export const linkProjectRepository = (projectId: string, body: RepositoryLinkRequest) =>
  request<RepositoryLink>(repositoryPath(projectId), { method: "POST", body: JSON.stringify(body) }); // LinkProjectRepository
export const updateProjectRepository = (projectId: string, body: RepositoryLinkRequest) =>
  request<RepositoryLink>(repositoryPath(projectId), { method: "PUT", body: JSON.stringify(body) }); // UpdateProjectRepository
export const unlinkProjectRepository = (projectId: string) =>
  request<void>(repositoryPath(projectId), { method: "DELETE" }); // UnlinkProjectRepository
export const syncProjectRepository = (projectId: string) =>
  request<RepositoryLink>(`${repositoryPath(projectId)}/sync`, { method: "POST" }); // SyncProjectRepository
export const listProjectRepositoryBranches = (projectId: string) =>
  request<RepositoryBranchList>(`${repositoryPath(projectId)}/branches`); // ListProjectRepositoryBranches

export const repositoryKeys = {
  project: (projectId: string) => ["project", projectId] as const,
  link: (projectId: string) => ["project", projectId, "repository"] as const,
  /** Not under `link`, so cancelling the link query leaves the branches alone. */
  allBranches: (projectId: string) => ["project", projectId, "repository-branches"] as const,
};

export const SYNC_POLL_MS = 3000;
export const isSyncInProgress = (status: RepositorySyncStatus | undefined) => status === "Queued" || status === "Syncing";

export const useProject = (projectId: string, enabled = true) =>
  useQuery({ queryKey: repositoryKeys.project(projectId), queryFn: () => getProject(projectId), enabled });

/**
 * The repository link, polled every 3 s while a sync is queued or running (G11). Polling stops on a terminal status, on unmount
 * (no observer left) and on a final 4xx such as lost access (429 and 5xx keep polling).
 */
export const useProjectRepository = (projectId: string, enabled = true) =>
  useQuery({
    queryKey: repositoryKeys.link(projectId),
    queryFn: () => getProjectRepository(projectId),
    enabled,
    refetchOnMount: "always",
    refetchInterval: (query) => {
      const error = query.state.error;
      if (error instanceof ApiError && error.status < 500 && error.status !== 429) return false;
      return isSyncInProgress(query.state.data?.syncStatus) ? SYNC_POLL_MS : false;
    },
  });

/** The project's link when the page may not have one: null = none linked, undefined = not known (yet, or the request failed). */
export function useLinkedRepository(projectId: string, enabled = true): RepositoryLink | null | undefined {
  const linked = useProject(projectId, enabled).data?.hasRepository;
  const repository = useProjectRepository(projectId, enabled && linked === true);
  return linked === false ? null : repository.isSuccess ? repository.data : undefined;
}

/**
 * Branches of the last successful sync. Asked only when the link has one (`lastSyncedAt`), which avoids the expected 409. The key
 * carries what changes the answer: another link, a newer success, or another default branch (`isDefault`).
 */
export function useRepositoryBranches(projectId: string, link: RepositoryLink | null | undefined) {
  const synced = !!link && link.lastSyncedAt !== null;
  return useQuery({
    queryKey: [...repositoryKeys.allBranches(projectId), link?.id, link?.lastSyncedAt, link?.defaultBranch],
    queryFn: async () => (await listProjectRepositoryBranches(projectId)).items,
    enabled: synced,
    placeholderData: keepPreviousData,
  });
}

/**
 * Branch names to suggest in a free-text branch field (G6); empty while unknown or on any failure. `hasRepository` from the cached
 * project list gates the calls, so a project without a repository asks for nothing.
 */
export function useBranchSuggestions(projectId: string): string[] {
  const projects = useQuery({ queryKey: projectKeys.list, queryFn: listProjects });
  const linked = projects.data?.items.find((p) => p.id === projectId)?.hasRepository === true;
  const repository = useProjectRepository(projectId, linked);
  const link = linked ? repository.data : null;
  const branches = useRepositoryBranches(projectId, link);
  return link?.lastSyncedAt ? (branches.data?.map((b) => b.name) ?? []) : [];
}

/** Every member, inactive ones included and flagged. Own key: `useProjectMembers` caches the active ones only. */
export const useAllProjectMembers = (projectId: string) =>
  useQuery({ queryKey: [...projectKeys.members(projectId), "all"], queryFn: () => listProjectMembers(projectId) });

export function useRepositoryMutations(projectId: string) {
  const qc = useQueryClient();
  const key = repositoryKeys.link(projectId);
  // A poll still in flight would overwrite the newer answer with an older one: cancel it first.
  async function store(link: RepositoryLink | null) {
    await qc.cancelQueries({ queryKey: key });
    qc.setQueryData(key, link);
  }
  /** `hasRepository` of the project list (projects page, branch suggestions). */
  const refreshProjects = () => qc.invalidateQueries({ queryKey: projectKeys.list });
  /** The server disagrees about the link (409 already linked, 404 not linked): read it again. */
  const onError = (error: unknown) => {
    if (error instanceof ApiError && (error.status === 404 || error.status === 409)) void qc.invalidateQueries({ queryKey: key });
  };
  return {
    // gcTime 0: the mutation variables hold the token; do not keep them in the cache after the form is gone.
    link: useMutation({
      mutationFn: (body: RepositoryLinkRequest) => linkProjectRepository(projectId, body),
      gcTime: 0,
      onError,
      onSuccess: async (link) => {
        await store(link);
        void refreshProjects();
      },
    }),
    update: useMutation({
      mutationFn: (body: RepositoryLinkRequest) => updateProjectRepository(projectId, body),
      gcTime: 0,
      onError,
      onSuccess: store,
    }),
    sync: useMutation({ mutationFn: () => syncProjectRepository(projectId), onError, onSuccess: store }),
    unlink: useMutation({
      mutationFn: () => unlinkProjectRepository(projectId),
      onError,
      onSuccess: async () => {
        await store(null);
        qc.removeQueries({ queryKey: repositoryKeys.allBranches(projectId) });
        void refreshProjects();
      },
    }),
  };
}
