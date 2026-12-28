"use client";

import { useId } from "react";
import { FormMessage } from "@/components/common/FormMessage";
import { PullRequestLink } from "@/components/common/PullRequestLink";
import { Badge, Button } from "@/components/ui";
import { canRetryDelivery, describeDelivery, shortCommit } from "@/lib/api/delivery";
import type { AgentRunDelivery } from "@/lib/api/types";

/** One retry state for every line of a run: the panel and the proposal show the same delivery. */
export interface DeliveryRetry {
  pending: boolean;
  /** Why the server would refuse it; null when it may be used. */
  disabledReason: string | null;
  error?: string;
  onRetry: () => void;
}

/** Delivery line (G8): state, branch, short commit, pull request, what to do next, and "Retry delivery" when it can help. `earlierRun` names the
 * run when the line belongs to one before the newest. */
export function DeliveryLine({ delivery, host, retry, earlierRun }: { delivery: AgentRunDelivery; host: string | undefined; retry: DeliveryRetry; earlierRun?: string }) {
  const reasonId = useId();
  const view = describeDelivery(delivery, earlierRun !== undefined);
  const disabled = retry.pending || retry.disabledReason !== null;
  return (
    <div role="group" aria-label={earlierRun ? "Delivery of an earlier run" : "Delivery"} className="flex flex-col gap-2 rounded-md border border-border-default bg-bg-surface px-3 py-2">
      {earlierRun ? <p className="text-caption-medium text-text-secondary">{earlierRun}</p> : null}
      <p className="flex flex-wrap items-center gap-2 text-body-md text-text-primary">
        <span className="text-body-md-medium">Delivery</span>
        <Badge tone={view.tone}>{view.label}</Badge>
        <span className="min-w-0 break-all font-mono text-mono-sm text-text-secondary">{delivery.branch}</span>
        {delivery.commitSha ? (
          <code className="font-mono text-mono-sm text-text-secondary" title={delivery.commitSha}>
            {shortCommit(delivery.commitSha)}
          </code>
        ) : null}
        {delivery.pullRequestNumber || delivery.pullRequestUrl ? (
          <PullRequestLink number={delivery.pullRequestNumber} url={delivery.pullRequestUrl} host={host} />
        ) : null}
      </p>
      <p className="text-body-md text-text-secondary">{view.text}</p>
      {canRetryDelivery(delivery) ? (
        <div className="flex flex-wrap items-center gap-3">
          <Button
            variant="secondary"
            aria-disabled={disabled ? true : undefined}
            aria-describedby={retry.disabledReason ? reasonId : undefined}
            onClick={() => {
              if (!disabled) retry.onRetry();
            }}
          >
            {retry.pending ? "Retrying…" : "Retry delivery"}
          </Button>
          {retry.disabledReason ? (
            <span id={reasonId} className="text-caption text-text-muted">
              {retry.disabledReason}
            </span>
          ) : null}
        </div>
      ) : null}
      <FormMessage message={retry.error} />
    </div>
  );
}
