"use client";

import { useQueryClient } from "@tanstack/react-query";
import Link from "next/link";
import { useState } from "react";
import { ApiError } from "@/lib/api/client";
import { COMMIT_NOT_SYNCED_CODE, COMMIT_NOT_SYNCED_TEXT, describeSyncState } from "@/lib/api/delivery";
import { repositoryKeys } from "@/lib/api/repository";
import type { RepositoryLink } from "@/lib/api/types";

/**
 * Remembers a 409 `Agents.DeliveredCommitNotSynced` until the repository has a newer successful sync. The link query polls while a
 * sync is queued or running, so the refusal goes away without a reload.
 */
export function useSyncRefusal(projectId: string, link: RepositoryLink | null | undefined) {
  const qc = useQueryClient();
  const [refusal, setRefusal] = useState<{ lastSyncedAt: string | null } | null>(null);
  return {
    refused: refusal !== null && !!link?.allowAgentPush && refusal.lastSyncedAt === link.lastSyncedAt,
    /** True when the error is this refusal (then the caller shows no other message). */
    record: (error: unknown): boolean => {
      // The mutation read the link again before this runs, so the cache is newer than `link` of the submitting render.
      const current = qc.getQueryData<RepositoryLink | null>(repositoryKeys.link(projectId));
      const isRefusal = error instanceof ApiError && error.code === COMMIT_NOT_SYNCED_CODE && !!current?.allowAgentPush;
      setRefusal(isRefusal ? { lastSyncedAt: current.lastSyncedAt } : null);
      return isRefusal;
    },
    clear: () => setRefusal(null),
  };
}

/** Why the agent has to wait, the state of the sync, and the way to the settings (C6). */
export function SyncState({ link, projectId, withReason = true }: { link: RepositoryLink; projectId: string; withReason?: boolean }) {
  return (
    <div role="status" aria-live="polite" className="rounded-md bg-bg-warning-subtle px-3 py-2 text-body-md text-text-warning">
      {withReason ? `${COMMIT_NOT_SYNCED_TEXT} ` : null}
      {describeSyncState(link)}{" "}
      <Link href={`/projects/${encodeURIComponent(projectId)}/settings`} className="focus-ring rounded-sm underline">
        Project settings
      </Link>
    </div>
  );
}
