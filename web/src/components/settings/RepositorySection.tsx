"use client";

import { useEffect, useRef, useState } from "react";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { Dialog } from "@/components/common/Dialog";
import { useStatusMessage } from "@/components/common/StatusMessage";
import { Button } from "@/components/ui";
import { ApiError } from "@/lib/api/client";
import { describeWriteError } from "@/lib/api/problem";
import { useProjectRepository, useRepositoryMutations } from "@/lib/api/repository";
import type { RepositoryLink } from "@/lib/api/types";
import { LinkedRepository } from "./LinkedRepository";
import { RepositoryForm } from "./RepositoryForm";

export const SYNC_RATE_LIMITED = "Too many sync requests for this project. Wait a minute and try again.";

function describeStatus(link: RepositoryLink | null): string {
  switch (link?.syncStatus) {
    case "NeverSynced":
      return "The repository has not been synced yet.";
    case "Queued":
      return "Repository sync queued.";
    case "Syncing":
      return "Syncing the repository.";
    case "Succeeded":
      return "Repository sync succeeded.";
    case "Failed":
      return `Repository sync failed. ${link.lastSyncError ?? ""}`.trim();
    default:
      return "";
  }
}

/** Text for the live region: set when the sync status CHANGES, never for the state the page opened with. */
function useSyncAnnouncement(link: RepositoryLink | null | undefined) {
  const status = link === undefined ? undefined : (link?.syncStatus ?? null);
  const [state, setState] = useState({ status, message: "" });
  // State adjustment during render (as in AiProviderTab): no effect, no extra paint.
  if (status !== undefined && status !== state.status) {
    setState({ status, message: state.status === undefined ? "" : describeStatus(link ?? null) });
  }
  return state.message;
}

export function RepositorySection({ projectId, archived }: { projectId: string; archived: boolean }) {
  const repository = useProjectRepository(projectId);
  // The mutations live here, in the component that stays mounted: their callbacks survive the switch between the two states.
  const mutations = useRepositoryMutations(projectId);
  const status = useStatusMessage();
  const headingRef = useRef<HTMLHeadingElement>(null);
  const [editing, setEditing] = useState(false);
  const [confirmingUnlink, setConfirmingUnlink] = useState(false);
  const announcement = useSyncAnnouncement(repository.data);
  const link = repository.data;

  /** The control that had focus is gone with the old state: put focus on the section heading. */
  const focusHeading = () => headingRef.current?.focus();

  // After Unlink the heading is inert until the modal dialog is gone, so focus moves after that commit.
  const focusAfterUnlink = useRef(false);
  useEffect(() => {
    if (focusAfterUnlink.current && link === null && !confirmingUnlink) {
      focusAfterUnlink.current = false;
      headingRef.current?.focus();
    }
  });

  // Unlinked elsewhere while a dialog was open: forget it, or it would reopen on the next link.
  if (link === null && (editing || confirmingUnlink)) {
    setEditing(false);
    setConfirmingUnlink(false);
  }

  const syncError = mutations.sync.isError
    ? mutations.sync.error instanceof ApiError && mutations.sync.error.status === 429
      ? SYNC_RATE_LIMITED
      : describeWriteError(mutations.sync.error).message
    : undefined;

  function closeEdit() {
    setEditing(false);
    mutations.update.reset();
  }

  function closeUnlink() {
    setConfirmingUnlink(false);
    mutations.unlink.reset();
  }

  return (
    <section
      aria-labelledby="repository-heading"
      className="flex flex-col gap-4 rounded-lg border border-border-default bg-bg-surface p-5"
    >
      <h2 id="repository-heading" ref={headingRef} tabIndex={-1} className="focus-ring text-heading-md text-text-primary">
        Repository
      </h2>
      <div role="status" aria-label="Repository sync status" aria-live="polite" aria-atomic="true" className="sr-only">
        {announcement}
      </div>
      {link === undefined ? (
        repository.isError ? (
          <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
            <span>Could not load the repository.</span>
            <Button variant="secondary" onClick={() => void repository.refetch()}>
              Retry
            </Button>
          </div>
        ) : (
          <p className="text-body-md text-text-muted">Loading repository…</p>
        )
      ) : (
        <>
          {/* A failed refresh keeps the last known state on screen. */}
          {repository.isError ? (
            <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
              <span>Could not refresh the repository status.</span>
              <Button variant="secondary" onClick={() => void repository.refetch()}>
                Retry
              </Button>
            </div>
          ) : null}
          {link === null ? (
            <>
              <p className="text-body-md text-text-muted">
                No repository linked yet. Link one so agents can read the code. TaskPilot only clones it, unless you allow agents to push.
              </p>
              <RepositoryForm
                link={null}
                pending={mutations.link.isPending}
                error={mutations.link.error}
                onSubmit={(body, onFailure) => {
                  mutations.sync.reset();
                  mutations.link.mutate(body, {
                    onSuccess: () => {
                      // Also drops the variables, which hold the token.
                      mutations.link.reset();
                      status.show("Repository linked.", { tone: "success" });
                      focusHeading();
                    },
                    onError: onFailure,
                  });
                }}
              />
            </>
          ) : (
            <LinkedRepository
              projectId={projectId}
              link={link}
              archived={archived}
              syncPending={mutations.sync.isPending}
              syncError={syncError}
              onSync={() => mutations.sync.mutate()}
              onEdit={() => {
                mutations.update.reset();
                setEditing(true);
              }}
              onUnlink={() => {
                mutations.unlink.reset();
                setConfirmingUnlink(true);
              }}
            />
          )}
        </>
      )}
      {link ? (
        <>
          <Dialog open={editing} onClose={closeEdit} title="Edit repository">
            <RepositoryForm
              link={link}
              pending={mutations.update.isPending}
              error={mutations.update.error}
              onCancel={closeEdit}
              onSubmit={(body, onFailure) => {
                mutations.sync.reset();
                mutations.update.mutate(body, {
                  onSuccess: () => {
                    closeEdit();
                    status.show("Repository updated.", { tone: "success" });
                  },
                  onError: onFailure,
                });
              }}
            />
          </Dialog>
          <ConfirmDialog
            open={confirmingUnlink}
            title="Unlink repository"
            message={`Unlink ${link.url}? The stored token and the local clone are deleted. Nothing changes in the repository itself.`}
            confirmLabel="Unlink repository"
            pending={mutations.unlink.isPending}
            error={mutations.unlink.isError ? describeWriteError(mutations.unlink.error).message : undefined}
            onCancel={closeUnlink}
            onConfirm={() => {
              mutations.sync.reset();
              mutations.link.reset();
              mutations.unlink.mutate(undefined, {
                onSuccess: () => {
                  focusAfterUnlink.current = true;
                  setConfirmingUnlink(false);
                  status.show("Repository unlinked.", { tone: "success" });
                },
              });
            }}
          />
        </>
      ) : null}
    </section>
  );
}
