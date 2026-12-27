"use client";

import type { ReactNode } from "react";
import { FormMessage } from "@/components/common/FormMessage";
import { Badge, Button, type BadgeTone } from "@/components/ui";
import { formatAbsoluteTime, formatBytes, formatRelativeTime } from "@/lib/activity";
import { isSyncInProgress, useRepositoryBranches } from "@/lib/api/repository";
import type { RepositoryLink, RepositorySyncStatus } from "@/lib/api/types";

export const ARCHIVED_NOTE = "This project is archived, so it cannot be synced.";
export const STALE_NOTE = "This sync is taking longer than expected. Select Sync now to request it again.";

const SYNC_STATUS: Record<RepositorySyncStatus, { label: string; tone: BadgeTone }> = {
  NeverSynced: { label: "Never synced", tone: "neutral" },
  Queued: { label: "Queued", tone: "brand" },
  Syncing: { label: "Syncing", tone: "brand" },
  Succeeded: { label: "Succeeded", tone: "success" },
  Failed: { label: "Failed", tone: "danger" },
};

function Detail({ term, children }: { term: string; children: ReactNode }) {
  return (
    <div className="flex flex-wrap items-baseline gap-x-4 gap-y-1">
      <dt className="w-32 shrink-0 text-caption-medium text-text-secondary">{term}</dt>
      <dd className="min-w-0 flex-1 break-words text-body-md text-text-primary">{children}</dd>
    </div>
  );
}

function Time({ iso }: { iso: string }) {
  return (
    <time dateTime={iso} title={formatAbsoluteTime(iso)}>
      {formatRelativeTime(iso)}
    </time>
  );
}

function Sha({ sha }: { sha: string }) {
  return (
    <code className="font-mono text-mono-sm" title={sha}>
      {sha.slice(0, 7)}
    </code>
  );
}

function Branches({ projectId, link }: { projectId: string; link: RepositoryLink }) {
  const branches = useRepositoryBranches(projectId, link);
  let body: ReactNode;
  if (link.lastSyncedAt === null) {
    body = <p className="text-body-md text-text-muted">Branches appear after the first successful sync.</p>;
  } else if (branches.data) {
    body =
      branches.data.length === 0 ? (
        <p className="text-body-md text-text-muted">No branches.</p>
      ) : (
        // Focusable so a long list can be scrolled with the keyboard.
        <ul
          tabIndex={0}
          aria-labelledby="repository-branches-heading"
          className="focus-ring flex max-h-60 flex-col divide-y divide-border-default overflow-y-auto rounded-md border border-border-default"
        >
          {branches.data.map((b) => (
            <li key={b.name} className="flex items-center gap-3 px-3 py-2">
              <span className="min-w-0 flex-1 truncate text-body-md text-text-primary" title={b.name}>
                {b.name}
              </span>
              {b.isDefault ? <Badge>Default</Badge> : null}
              <Sha sha={b.headCommit} />
              <span className="shrink-0 text-caption text-text-muted">
                <Time iso={b.lastCommitAt} />
              </span>
            </li>
          ))}
        </ul>
      );
  } else if (branches.isError) {
    body = (
      <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
        <span>Could not load the branches.</span>
        <Button variant="secondary" onClick={() => void branches.refetch()}>
          Retry
        </Button>
      </div>
    );
  } else {
    body = <p className="text-body-md text-text-muted">Loading branches…</p>;
  }
  return (
    <div className="flex flex-col gap-2">
      <h3 id="repository-branches-heading" className="text-heading-sm text-text-primary">
        Branches
      </h3>
      {body}
    </div>
  );
}

export interface LinkedRepositoryProps {
  projectId: string;
  link: RepositoryLink;
  archived: boolean;
  syncPending: boolean;
  syncError?: string;
  onSync: () => void;
  onEdit: () => void;
  onUnlink: () => void;
}

/** The linked state of the Repository section: settings, state of the read-only clone, actions and branches (G11). */
export function LinkedRepository({ projectId, link, archived, syncPending, syncError, onSync, onEdit, onUnlink }: LinkedRepositoryProps) {
  const status = SYNC_STATUS[link.syncStatus];
  // A stale sync (its message or its worker was lost) can be requested again.
  const syncBlocked = archived || syncPending || (isSyncInProgress(link.syncStatus) && !link.syncStale);
  return (
    <div className="flex flex-col gap-4">
      <dl className="flex flex-col gap-2">
        <Detail term="Repository URL">{link.url}</Detail>
        <Detail term="Default branch">{link.defaultBranch}</Detail>
        <Detail term="Access">
          {link.hasCredentials ? <Badge tone="success">Token stored</Badge> : <span className="text-text-muted">No token</span>}
        </Detail>
        {link.allowAgentPush ? <Detail term="Agent push">Allowed. Agents push to working branches, never to {link.defaultBranch}.</Detail> : null}
        <Detail term="Sync status">
          <span className="flex flex-wrap items-center gap-2">
            <Badge tone={status.tone}>{status.label}</Badge>
            {link.syncStatus === "Failed" && link.lastSyncError ? <span className="text-text-danger">{link.lastSyncError}</span> : null}
          </span>
        </Detail>
        <Detail term="Last synced">{link.lastSyncedAt ? <Time iso={link.lastSyncedAt} /> : "Never"}</Detail>
        <Detail term="Head commit">{link.headCommit ? <Sha sha={link.headCommit} /> : "Not available"}</Detail>
        <Detail term="Size">{link.repositorySizeBytes === null ? "Not available" : formatBytes(link.repositorySizeBytes)}</Detail>
      </dl>
      <div className="flex flex-wrap items-center gap-2">
        <p className="mr-auto text-caption text-text-muted">
          {link.allowAgentPush
            ? "Agents push commits to working branches. TaskPilot never merges."
            : "Read-only clone. TaskPilot never writes to the repository."}
        </p>
        {/* aria-disabled keeps keyboard focus on the button while the sync it started is queued or running. */}
        <Button
          variant="secondary"
          aria-disabled={syncBlocked}
          aria-describedby={archived ? "repository-archived-note" : link.syncStale ? "repository-stale-note" : undefined}
          onClick={() => {
            if (!syncBlocked) onSync();
          }}
        >
          Sync now
        </Button>
        <Button variant="secondary" onClick={onEdit}>
          Edit
        </Button>
        <Button variant="secondary" onClick={onUnlink}>
          Unlink
        </Button>
      </div>
      {archived ? (
        <p id="repository-archived-note" className="text-caption text-text-muted">
          {ARCHIVED_NOTE}
        </p>
      ) : null}
      {link.syncStale && !archived ? (
        <p id="repository-stale-note" className="text-caption text-text-muted">
          {STALE_NOTE}
        </p>
      ) : null}
      <FormMessage message={syncError} />
      <Branches projectId={projectId} link={link} />
    </div>
  );
}
