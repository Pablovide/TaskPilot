import { downloadAttachment } from "./client";

/**
 * DownloadAttachment as a browser download: blob through the shared request wrapper (bearer + 401 refresh), object URL, a temporary
 * `<a download>` click, revoke. The name is the server's (Content-Disposition) or `fallbackName` (the list's) when the header is missing.
 */
export async function saveAttachment(taskId: string, attachmentId: string, fallbackName: string): Promise<void> {
  const { blob, fileName } = await downloadAttachment(taskId, attachmentId);
  const url = URL.createObjectURL(blob);
  try {
    const a = document.createElement("a");
    a.href = url;
    a.download = fileName ?? fallbackName;
    a.hidden = true;
    document.body.appendChild(a);
    a.click();
    a.remove();
  } finally {
    // Revoke on the next task so the browser has started the download.
    setTimeout(() => URL.revokeObjectURL(url), 0);
  }
}
