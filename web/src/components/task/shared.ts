import type { BadgeTone } from "@/components/ui";
import type { LinkType, TaskStatus } from "@/lib/api/types";

export const STATUS_TONE: Record<TaskStatus, BadgeTone> = {
  Backlog: "neutral",
  ToDo: "neutral",
  Doing: "brand",
  Review: "warning",
  Done: "success",
};

/** Outgoing link groups, in display order (A7). */
export const OUTGOING_LABEL: Record<LinkType, string> = { Blocks: "Blocks", DependsOn: "Depends on", RelatesTo: "Relates to" };

/**
 * DECISION: incoming labels. Blocks -> "Blocked by", DependsOn -> "Depended on by" (A7), RelatesTo -> "Related from": the relation is
 * symmetric in meaning but stored directionally, and a separate group keeps "which task owns the link (and can remove it)" visible.
 */
export const INCOMING_LABEL: Record<LinkType, string> = { Blocks: "Blocked by", DependsOn: "Depended on by", RelatesTo: "Related from" };

export const LINK_TYPES: readonly LinkType[] = ["Blocks", "DependsOn", "RelatesTo"];

/** Lower-case link type for sentences and accessible names ("blocks", "depends on", "relates to"). */
export const linkTypeWords = (type: LinkType) => OUTGOING_LABEL[type].toLowerCase();

export const taskHref = (projectId: string, taskId: string) =>
  `/projects/${encodeURIComponent(projectId)}/tasks/${encodeURIComponent(taskId)}`;
