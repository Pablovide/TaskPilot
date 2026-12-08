"use client";

import { useId, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { Badge, cx } from "@/components/ui";
import { parseUnifiedDiff, type DiffFile, type DiffLine } from "@/lib/api/pipeline";

const LINE_STYLE: Record<DiffLine["type"], string> = {
  add: "bg-bg-success-subtle text-text-success",
  remove: "bg-bg-danger-subtle text-text-danger",
  context: "text-text-primary",
  note: "text-text-muted italic",
};

const MARKER: Record<DiffLine["type"], string> = { add: "+", remove: "-", context: " ", note: "\\" };
const SR_MARKER: Record<DiffLine["type"], string> = { add: "added: ", remove: "removed: ", context: "", note: "" };

const KIND_TONE = { Create: "success", Modify: "neutral", Delete: "danger", ReplaceFile: "neutral" } as const;

function FileBody({ file, id }: { file: DiffFile; id: string }) {
  return (
    <div id={id} tabIndex={0} aria-label={`Diff of ${file.path}`} className="focus-ring overflow-x-auto rounded-b-md">
      {file.hunks.length === 0 ? (
        <p className="px-3 py-2 text-caption text-text-muted">No line changes (empty file or binary).</p>
      ) : (
        <table className="w-full border-collapse font-mono text-mono-sm">
          {file.hunks.map((hunk, h) => (
            <tbody key={h}>
              <tr className="bg-bg-subtle text-text-muted">
                <td colSpan={3} className="px-3 py-0.5 whitespace-pre">
                  {hunk.header}
                </td>
              </tr>
              {hunk.lines.map((line, l) => (
                <tr key={l} className={LINE_STYLE[line.type]}>
                  <td className="w-12 select-none px-2 text-right align-top text-text-muted">{line.oldLine ?? ""}</td>
                  <td className="w-12 select-none px-2 text-right align-top text-text-muted">{line.newLine ?? ""}</td>
                  <td className="whitespace-pre px-2">
                    <span aria-hidden="true" className="select-none">
                      {MARKER[line.type]}
                    </span>
                    <span className="sr-only">{SR_MARKER[line.type]}</span>
                    {line.text}
                  </td>
                </tr>
              ))}
            </tbody>
          ))}
        </table>
      )}
    </div>
  );
}

/**
 * In-house unified diff viewer (P10, no package): monospace, old / new line numbers, added and removed lines through the success /
 * danger tokens (plus a screen-reader word, colour is never the only signal), one collapsible block per file. Keyboard: Tab reaches
 * each file header button, Enter / Space toggle it, ArrowDown / ArrowUp or j / k move between file headers; the body of an open
 * file is a focusable scroll region (long lines scroll horizontally).
 */
export function DiffViewer({ diff, label = "Proposed changes" }: { diff: string; label?: string }) {
  const files = useMemo(() => parseUnifiedDiff(diff), [diff]);
  const [collapsed, setCollapsed] = useState<ReadonlySet<number>>(() => new Set());
  const headers = useRef<(HTMLButtonElement | null)[]>([]);
  const baseId = useId();

  if (files.length === 0) {
    return <p className="text-body-md text-text-muted">The diff is empty.</p>;
  }

  function onKeyDown(e: KeyboardEvent<HTMLDivElement>) {
    const target = e.target as HTMLElement;
    const index = headers.current.findIndex((h) => h === target);
    if (index < 0) return; // only from a file header, so j / k never steal typing elsewhere
    let next = -1;
    if (e.key === "ArrowDown" || e.key === "j") next = Math.min(index + 1, files.length - 1);
    else if (e.key === "ArrowUp" || e.key === "k") next = Math.max(index - 1, 0);
    else if (e.key === "Home") next = 0;
    else if (e.key === "End") next = files.length - 1;
    if (next < 0) return;
    e.preventDefault();
    headers.current[next]?.focus();
  }

  const toggle = (i: number) =>
    setCollapsed((prev) => {
      const next = new Set(prev);
      if (next.has(i)) next.delete(i);
      else next.add(i);
      return next;
    });

  return (
    <div role="group" aria-label={label} className="flex flex-col gap-3" onKeyDown={onKeyDown}>
      <p className="text-caption text-text-muted">
        {files.length === 1 ? "1 file" : `${files.length} files`}. Arrow keys or j / k move between files; Enter or Space folds one.
      </p>
      {files.map((file, i) => {
        const open = !collapsed.has(i);
        const bodyId = `${baseId}-file-${i}`;
        return (
          <div key={`${file.path}-${i}`} className="rounded-md border border-border-default bg-bg-surface">
            <h4>
              <button
                ref={(el) => {
                  headers.current[i] = el;
                }}
                type="button"
                aria-expanded={open}
                aria-controls={bodyId}
                onClick={() => toggle(i)}
                className={cx(
                  "focus-ring flex w-full items-center gap-2 rounded-t-md px-3 py-2 text-left",
                  open ? "border-b border-border-default bg-bg-subtle" : "rounded-b-md",
                )}
              >
                <span aria-hidden="true" className="text-text-muted">
                  {open ? "▾" : "▸"}
                </span>
                <span className="min-w-0 flex-1 truncate font-mono text-mono-sm text-text-primary">{file.path}</span>
                <Badge tone={KIND_TONE[file.kind]}>{file.kind === "ReplaceFile" ? "Replace file" : file.kind}</Badge>
                <span className="text-caption text-text-success">+{file.added}</span>
                <span className="text-caption text-text-danger">-{file.removed}</span>
              </button>
            </h4>
            {open ? <FileBody file={file} id={bodyId} /> : null}
          </div>
        );
      })}
    </div>
  );
}
