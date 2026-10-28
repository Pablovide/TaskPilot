import { useQuery } from "@tanstack/react-query";
import { getTask, listComments, listTaskActivity } from "./client";

export const taskKeys = {
  detail: (taskId: string) => ["task", taskId] as const,
  comments: (taskId: string) => ["task", taskId, "comments"] as const,
  activity: (taskId: string) => ["task", taskId, "activity"] as const,
};

export const useTask = (taskId: string) =>
  useQuery({ queryKey: taskKeys.detail(taskId), queryFn: () => getTask(taskId) });

export const useTaskComments = (taskId: string) =>
  useQuery({ queryKey: taskKeys.comments(taskId), queryFn: () => listComments(taskId) });

export const useTaskActivity = (taskId: string) =>
  useQuery({ queryKey: taskKeys.activity(taskId), queryFn: () => listTaskActivity(taskId) });
