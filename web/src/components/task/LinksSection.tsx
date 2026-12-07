"use client";

import Link from "next/link";
import { useState } from "react";
import { CollapsibleSection } from "@/components/common/CollapsibleSection";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { useStatusMessage } from "@/components/common/StatusMessage";
import { Badge, Button } from "@/components/ui";
import { useRemoveLink } from "@/lib/api/taskMutations";
import type { IncomingTaskLink, LinkType, TaskLink, TaskWithEtag } from "@/lib/api/types";
import { sectionDefaults } from "@/lib/sections";
import { LinkTaskDialog } from "./LinkTaskDialog";
import { INCOMING_LABEL, LINK_TYPES, OUTGOING_LABEL, STATUS_TONE, linkTypeWords, taskHref } from "./shared";
import { useWriteFeedback } from "./useWriteFeedback";

interface Row {
  id: string;
  taskId: string;
  key: string;
  title?: string;
  status?: TaskLink["targetStatus"];
  linkType: LinkType;
}

function TaskRef({ projectId, row }: { projectId: string; row: Row }) {
  return (
    <span className="flex min-w-0 flex-1 flex-col gap-0.5">
      <span className="flex flex-wrap items-center gap-2">
        <Link href={taskHref(projectId, row.taskId)} className="focus-ring font-mono text-mono-sm text-text-brand underline">
          {row.key}
        </Link>
        {row.status ? <Badge tone={STATUS_TONE[row.status]}>{row.status}</Badge> : null}
      </span>
      {row.title ? <span className="truncate text-body-sm text-text-secondary">{row.title}</span> : null}
    </span>
  );
}

/**
 * Links (A7): outgoing groups (Blocks, Depends on, Relates to; removable) and incoming groups (Blocked by, Depended on by, Related
 * from; read-only), then "+ Link task".
 * DECISION: an incoming link has no remove button: it belongs to the source task (RemoveLink runs on the source with ITS ETag), and
 * one caption says so. Rejected: removing it from here (the contract's RemoveLink is addressed to the source task).
 */
export function LinksSection({ task }: { task: TaskWithEtag }) {
  const remove = useRemoveLink(task.projectId);
  const status = useStatusMessage();
  const fail = useWriteFeedback();
  const [dialogOpen, setDialogOpen] = useState(false);
  const [removing, setRemoving] = useState<Row | null>(null);
  const [error, setError] = useState<string | undefined>();

  const outgoing: Row[] = task.links.map((l) => ({
    id: l.id,
    taskId: l.targetTaskId,
    // Older API without the C9 fields: fall back to a short id so the row still renders.
    key: l.targetKey ?? l.targetTaskId.slice(0, 8),
    title: l.targetTitle,
    status: l.targetStatus,
    linkType: l.linkType,
  }));
  const incoming: Row[] = (task.linkedFrom ?? []).map((l: IncomingTaskLink) => ({
    id: l.id,
    taskId: l.sourceTaskId,
    key: l.sourceKey,
    title: l.sourceTitle,
    status: l.sourceStatus,
    linkType: l.linkType,
  }));

  async function confirmRemove() {
    if (!removing) return;
    setError(undefined);
    try {
      await remove.mutateAsync({ taskId: task.id, linkId: removing.id, etag: task.etag, targetTaskId: removing.taskId });
      status.show(`Removed the link to ${removing.key}`, { tone: "success" });
      setRemoving(null);
    } catch (err) {
      setError(fail(err).message);
    }
  }

  const groups = (rows: Row[], labels: Record<LinkType, string>, canRemove: boolean) =>
    LINK_TYPES.map((type) => ({ type, rows: rows.filter((r) => r.linkType === type) }))
      .filter((g) => g.rows.length > 0)
      .map((g) => (
        <li key={`${canRemove ? "out" : "in"}-${g.type}`} className="flex flex-col gap-1">
          <h3 className="text-caption-medium text-text-secondary">{labels[g.type]}</h3>
          <ul aria-label={labels[g.type]} className="flex flex-col gap-1">
            {g.rows.map((row) => (
              <li key={row.id} className="flex items-start gap-2 text-body-md text-text-primary">
                <TaskRef projectId={task.projectId} row={row} />
                {canRemove ? (
                  <Button
                    variant="ghost"
                    className="h-7 px-2"
                    aria-label={`Remove link to ${row.key} (${linkTypeWords(row.linkType)})`}
                    onClick={() => {
                      setError(undefined);
                      setRemoving(row);
                    }}
                  >
                    Remove
                  </Button>
                ) : null}
              </li>
            ))}
          </ul>
        </li>
      ));

  return (
    <CollapsibleSection
      sectionId="links"
      title="Links"
      variant="side"
      hint={`(${outgoing.length + incoming.length})`}
      defaultOpen={sectionDefaults("links", { count: outgoing.length + incoming.length })}
    >
      {outgoing.length === 0 && incoming.length === 0 ? (
        <p className="text-body-md text-text-muted">No linked tasks</p>
      ) : (
        <ul className="flex flex-col gap-3">
          {groups(outgoing, OUTGOING_LABEL, true)}
          {groups(incoming, INCOMING_LABEL, false)}
        </ul>
      )}
      {incoming.length > 0 ? (
        <p className="text-caption text-text-muted">Links from other tasks are removed on the task that created them.</p>
      ) : null}
      <Button variant="ghost" className="self-start" onClick={() => setDialogOpen(true)}>
        + Link task
      </Button>
      <LinkTaskDialog task={task} open={dialogOpen} onClose={() => setDialogOpen(false)} />
      <ConfirmDialog
        open={removing !== null}
        title="Remove link"
        message={
          removing
            ? `Remove the link: ${task.key} ${linkTypeWords(removing.linkType)} ${removing.key}? The other task is not changed.`
            : ""
        }
        confirmLabel="Remove link"
        pending={remove.isPending}
        error={error}
        onConfirm={() => void confirmRemove()}
        onCancel={() => setRemoving(null)}
      />
    </CollapsibleSection>
  );
}
