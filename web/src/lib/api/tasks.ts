import { useQuery, type QueryClient } from "@tanstack/react-query";
import { getBoard, getTask, listAttachments, listComments, listProjectMembers, listTaskActivity } from "./client";

export const taskKeys = {
  detail: (taskId: string) => ["task", taskId] as const,
  comments: (taskId: string) => ["task", taskId, "comments"] as const,
  activity: (taskId: string) => ["task", taskId, "activity"] as const,
  attachments: (taskId: string) => ["task", taskId, "attachments"] as const,
};

/** C4: the key the board page already uses. */
export const boardKeys = {
  detail: (projectId: string) => ["board", projectId] as const,
};

export const projectKeys = {
  list: ["projects"] as const,
  members: (projectId: string) => ["project", projectId, "members"] as const,
};

/** F7 / C4: after a task write everything that shows it is stale: the task, its comments, its activity, the board of the project. */
export function invalidateTask(qc: QueryClient, projectId: string, taskId: string) {
  return Promise.all([
    qc.invalidateQueries({ queryKey: taskKeys.detail(taskId) }),
    qc.invalidateQueries({ queryKey: taskKeys.comments(taskId) }),
    qc.invalidateQueries({ queryKey: taskKeys.activity(taskId) }),
    qc.invalidateQueries({ queryKey: taskKeys.attachments(taskId) }),
    qc.invalidateQueries({ queryKey: boardKeys.detail(projectId) }),
  ]);
}

export const useTask = (taskId: string) =>
  useQuery({ queryKey: taskKeys.detail(taskId), queryFn: () => getTask(taskId) });

export const useTaskComments = (taskId: string) =>
  useQuery({ queryKey: taskKeys.comments(taskId), queryFn: () => listComments(taskId) });

export const useTaskAttachments = (taskId: string) =>
  useQuery({ queryKey: taskKeys.attachments(taskId), queryFn: () => listAttachments(taskId) });

/** The board of a project (same key and fetcher as the board page, so the link dialog shares its cache). */
export const useProjectBoard = (projectId: string, enabled = true) =>
  useQuery({ queryKey: boardKeys.detail(projectId), queryFn: () => getBoard(projectId), enabled });

export const useTaskActivity = (taskId: string) =>
  useQuery({ queryKey: taskKeys.activity(taskId), queryFn: () => listTaskActivity(taskId) });

/** F6: active members of the project only (inactive ones stay in the API for authorship but cannot be assigned). */
export const useProjectMembers = (projectId: string) =>
  useQuery({
    queryKey: projectKeys.members(projectId),
    queryFn: async () => (await listProjectMembers(projectId)).filter((m) => m.isActive),
    enabled: projectId !== "",
  });
