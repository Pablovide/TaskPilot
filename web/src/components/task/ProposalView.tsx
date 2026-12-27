"use client";

import { useState } from "react";
import { FormMessage } from "@/components/common/FormMessage";
import { Badge, Button, DownloadIcon } from "@/components/ui";
import { saveProposalPatch, useAgentRunProposal } from "@/lib/api/agents";
import { hasPushedCommit, proposalNote } from "@/lib/api/delivery";
import { gitApplyCommand, splitTestSummary } from "@/lib/api/pipeline";
import type { AgentRunDelivery, TaskWithEtag } from "@/lib/api/types";
import { DeliveryLine, type DeliveryRetry } from "./DeliveryLine";
import { DiffViewer } from "./DiffViewer";
import { useWriteFeedback } from "./useWriteFeedback";

const KIND_TONE = { Create: "success", Modify: "neutral", Delete: "danger", ReplaceFile: "neutral" } as const;

export interface ProposalViewProps {
  task: TaskWithEtag;
  runId: string;
  delivery: AgentRunDelivery | null;
  /** Host of the linked repository. */
  host: string | undefined;
  retry: DeliveryRetry;
}

/**
 * Proposal view (P10, C21): the plan and steps, the design notes (Full), the validation text with its fixed first line, the files with their edit kind and +/- counts, the in-house diff viewer, "Download
 * patch" (blob through the request wrapper, as 3.4 downloads), the delivery line when the run is delivered to Git (ADR 0164), and
 * without a pushed commit the copyable `git apply TP-<n>-run-<id>.diff`.
 */
export function ProposalView({ task, runId, delivery, host, retry }: ProposalViewProps) {
  const proposal = useAgentRunProposal(task.id, runId, true);
  const fail = useWriteFeedback();
  const [downloading, setDownloading] = useState(false);
  const [error, setError] = useState<string | undefined>();
  const [copied, setCopied] = useState<string>("");
  const command = gitApplyCommand(task.key, runId);

  if (proposal.isPending) return <p className="text-body-md text-text-muted">Loading the proposal…</p>;
  if (proposal.error || !proposal.data) {
    return (
      <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
        <span>Could not load the proposal.</span>
        <Button variant="secondary" onClick={() => void proposal.refetch()}>
          Retry
        </Button>
      </div>
    );
  }
  const p = proposal.data;
  const validation = splitTestSummary(p.testSummary);

  async function download() {
    setError(undefined);
    setDownloading(true);
    try {
      await saveProposalPatch(runId, task.key);
    } catch (err) {
      setError(fail(err).message);
    } finally {
      setDownloading(false);
    }
  }

  async function copy() {
    try {
      await navigator.clipboard.writeText(command);
      setCopied("Command copied.");
    } catch {
      setCopied("Could not copy. Select the command and copy it.");
    }
  }

  return (
    <div className="flex flex-col gap-3 rounded-md border border-border-agent bg-bg-agent-subtle p-4">
      <div className="flex flex-wrap items-center justify-end gap-2">
        <Button variant="secondary" onClick={() => void download()} disabled={downloading}>
          <DownloadIcon className="size-4" />
          {downloading ? "Downloading…" : "Download patch"}
        </Button>
      </div>
      <p className="text-caption text-text-secondary">
        {proposalNote(delivery)} Branch{" "}
        <span className="font-mono text-mono-sm">{p.branch}</span> · base{" "}
        <span className="font-mono text-mono-sm">{p.baseCommit.slice(0, 12)}</span>
      </p>
      <FormMessage message={error} />

      {delivery ? <DeliveryLine delivery={delivery} host={host} retry={retry} /> : null}

      {hasPushedCommit(delivery) ? null : (
        <div className="flex flex-wrap items-center gap-2">
          <code className="min-w-0 flex-1 truncate rounded-md border border-border-default bg-bg-surface px-3 py-2 font-mono text-mono-sm text-text-primary">
            {command}
          </code>
          <Button variant="secondary" onClick={() => void copy()} aria-label={`Copy the command ${command}`}>
            Copy
          </Button>
          <span role="status" aria-live="polite" className="text-caption text-text-muted">
            {copied}
          </span>
        </div>
      )}

      <div className="flex flex-col gap-1">
        <h3 className="text-caption-medium text-text-secondary">Plan</h3>
        <p className="whitespace-pre-wrap text-body-md text-text-primary">{p.plan}</p>
        {p.steps.length > 0 ? (
          <ol className="flex list-decimal flex-col gap-0.5 pl-5 text-body-md text-text-primary">
            {p.steps.map((s, i) => (
              <li key={i}>{s}</li>
            ))}
          </ol>
        ) : null}
      </div>

      {p.designNotes.trim() !== "" ? (
        <div className="flex flex-col gap-1">
          <h3 className="text-caption-medium text-text-secondary">Design notes</h3>
          <p className="whitespace-pre-wrap break-words text-body-md text-text-primary">{p.designNotes}</p>
        </div>
      ) : null}

      <div className="flex flex-col gap-1">
        <h3 className="text-caption-medium text-text-secondary">Validation</h3>
        <p className="rounded-md bg-bg-warning-subtle px-3 py-2 text-body-md-medium text-text-warning">{validation.headline}</p>
        {validation.body ? <p className="whitespace-pre-wrap break-words text-body-md text-text-primary">{validation.body}</p> : null}
      </div>

      <div className="flex flex-col gap-1">
        <h3 className="text-caption-medium text-text-secondary">Files</h3>
        <ul className="flex flex-col gap-1">
          {p.files.map((f, i) => (
            <li key={`${f.path}-${i}`} className="flex flex-wrap items-center gap-2 text-body-md">
              <Badge tone={KIND_TONE[f.kind]}>{f.kind === "ReplaceFile" ? "Replace file" : f.kind}</Badge>
              <span className="font-mono text-mono-sm text-text-primary">{f.path}</span>
              <span className="text-caption text-text-success">+{f.added}</span>
              <span className="text-caption text-text-danger">-{f.removed}</span>
            </li>
          ))}
        </ul>
      </div>

      <DiffViewer diff={p.diff} label={`Diff of the proposal for ${task.key}`} />
    </div>
  );
}
