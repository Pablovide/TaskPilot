"use client";

import { useRef, useState, type DragEvent } from "react";
import { useStatusMessage } from "@/components/common/StatusMessage";
import { Button, DownloadIcon, UploadIcon, cx } from "@/components/ui";
import { formatBytes, formatDateUtc } from "@/lib/activity";
import { describeWriteError } from "@/lib/api/problem";
import { saveAttachment } from "@/lib/api/saveAttachment";
import { useUploadAttachment } from "@/lib/api/taskMutations";
import { useTaskAttachments } from "@/lib/api/tasks";
import type { Attachment, TaskWithEtag } from "@/lib/api/types";
import { useWriteFeedback } from "./useWriteFeedback";

/** Same limit as the server (`x-max-size-bytes`, R13). */
export const MAX_ATTACHMENT_BYTES = 10485760;
/** The server's `Tasks.AttachmentTooLarge` detail, word for word (tasks.yaml PayloadTooLarge example). */
export const ATTACHMENT_TOO_LARGE_MESSAGE = `The attachment exceeds the maximum allowed size of ${MAX_ATTACHMENT_BYTES} bytes.`;
export const ATTACHMENT_EMPTY_MESSAGE = "The attachment is empty. Choose a file with content.";

/** Client-side check before any request; null when the file may be sent. */
export function checkAttachment(file: { size: number }): string | null {
  if (file.size <= 0) return ATTACHMENT_EMPTY_MESSAGE;
  if (file.size > MAX_ATTACHMENT_BYTES) return ATTACHMENT_TOO_LARGE_MESSAGE;
  return null;
}

/**
 * Attachments (A7): list oldest first with a download button per file, "+ Upload" (hidden file input) and drag-and-drop onto the
 * section (plain HTML drag events), progress bar while uploading, results through the StatusMessage live region.
 */
export function AttachmentsSection({ task }: { task: TaskWithEtag }) {
  const { data, isPending, error, refetch } = useTaskAttachments(task.id);
  const upload = useUploadAttachment(task.projectId);
  const status = useStatusMessage();
  const fail = useWriteFeedback();
  const input = useRef<HTMLInputElement>(null);
  const [dragging, setDragging] = useState(false);
  const [uploading, setUploading] = useState<string | null>(null);
  const [downloading, setDownloading] = useState<string | null>(null);

  async function uploadFiles(files: File[]) {
    for (const file of files) {
      const invalid = checkAttachment(file);
      if (invalid) {
        status.show(`${file.name}: ${invalid}`, { tone: "danger" });
        continue;
      }
      setUploading(file.name);
      try {
        await upload.mutateAsync({ taskId: task.id, file });
        status.show(`Uploaded ${file.name}`, { tone: "success" });
      } catch (err) {
        status.show(`Could not upload ${file.name}: ${fail(err).message}`, { tone: "danger" });
      } finally {
        setUploading(null);
      }
    }
  }

  async function download(a: Attachment) {
    setDownloading(a.id);
    try {
      await saveAttachment(task.id, a.id, a.fileName);
    } catch (err) {
      status.show(`Could not download ${a.fileName}: ${describeWriteError(err).message}`, { tone: "danger" });
    } finally {
      setDownloading(null);
    }
  }

  const hasFiles = (e: DragEvent) => Array.from(e.dataTransfer.types).includes("Files");
  const percent = Math.round((upload.progress ?? 0) * 100);
  const busy = uploading !== null;

  return (
    <section
      aria-labelledby="attachments-heading"
      data-dragging={dragging ? "" : undefined}
      onDragEnter={(e) => {
        if (!hasFiles(e)) return;
        e.preventDefault();
        setDragging(true);
      }}
      onDragOver={(e) => {
        if (!hasFiles(e)) return;
        e.preventDefault(); // required for the drop event to fire
        e.dataTransfer.dropEffect = busy ? "none" : "copy";
      }}
      onDragLeave={(e) => {
        if (!e.currentTarget.contains(e.relatedTarget as Node | null)) setDragging(false);
      }}
      onDrop={(e) => {
        if (!hasFiles(e)) return;
        e.preventDefault();
        setDragging(false);
        if (!busy) void uploadFiles(Array.from(e.dataTransfer.files));
      }}
      className={cx(
        "flex flex-col gap-2 rounded-lg border border-dashed p-2 -m-2",
        dragging ? "border-border-focus bg-bg-brand-subtle" : "border-transparent",
      )}
    >
      <h2 id="attachments-heading" className="text-overline uppercase text-text-muted">
        Attachments
      </h2>
      {isPending ? (
        <p role="status" className="text-body-md text-text-muted">
          Loading attachments…
        </p>
      ) : error ? (
        <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
          <span>Could not load attachments.</span>
          <Button variant="secondary" onClick={() => void refetch()}>
            Retry
          </Button>
        </div>
      ) : data.length === 0 ? (
        <p className="text-body-md text-text-muted">No attachments</p>
      ) : (
        <ul className="flex flex-col gap-2">
          {data.map((a) => (
            <li key={a.id} className="flex items-start gap-2 text-body-md text-text-primary">
              <span className="flex min-w-0 flex-1 flex-col">
                <span className="truncate text-body-md-medium" title={a.fileName}>
                  {a.fileName}
                </span>
                <span className="text-caption text-text-muted">
                  {formatBytes(a.sizeBytes)} · {a.uploaderDisplayName} · {formatDateUtc(a.uploadedAt)}
                </span>
              </span>
              <Button
                variant="ghost"
                className="h-7 px-2"
                aria-label={`Download ${a.fileName}`}
                disabled={downloading === a.id}
                onClick={() => void download(a)}
              >
                <DownloadIcon />
              </Button>
            </li>
          ))}
        </ul>
      )}
      {busy ? (
        <div className="flex flex-col gap-1">
          <div
            role="progressbar"
            aria-label={`Uploading ${uploading}`}
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={percent}
            className="h-2 w-full overflow-hidden rounded-full bg-bg-muted"
          >
            <div className="h-full bg-bg-brand" style={{ width: `${percent}%` }} />
          </div>
          <p className="text-caption text-text-muted">
            Uploading {uploading}… {percent}%
          </p>
        </div>
      ) : null}
      <input
        ref={input}
        type="file"
        hidden
        aria-label="Attachment file"
        onChange={(e) => {
          const files = Array.from(e.target.files ?? []);
          e.target.value = ""; // the same file can be chosen again
          if (files.length > 0) void uploadFiles(files);
        }}
      />
      <Button variant="ghost" className="self-start" disabled={busy} onClick={() => input.current?.click()}>
        <UploadIcon />+ Upload
      </Button>
      {/* Review 1 R1-11: while an upload runs a drop is refused, so the hint says so instead of inviting it. */}
      {dragging ? (
        <p className="text-caption text-text-brand">
          {busy ? "Wait for the current upload to finish" : "Drop the file to upload it"}
        </p>
      ) : null}
    </section>
  );
}
