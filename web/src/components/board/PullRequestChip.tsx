"use client";

import type { SyntheticEvent } from "react";
import { LinkIcon } from "@/components/ui";
import { pullRequestChip } from "@/lib/api/delivery";
import type { TaskCard } from "@/lib/api/types";

const keepFromCard = (event: SyntheticEvent) => event.stopPropagation();

/**
 * Pull request chip of a card in Review (G8). A link of its own above the card's link overlay: a press or a key on it never reaches
 * the sortable element, so it starts no drag and does not open the task. Plain text when the address is not on the linked host.
 */
export function PullRequestChip({ task, host }: { task: TaskCard; host: string | undefined }) {
  const chip = pullRequestChip(task, host);
  if (!chip) return null;
  const look = "mr-auto inline-flex items-center gap-1 rounded-sm border border-border-default bg-bg-surface px-1.5 py-0.5 text-caption-medium";
  if (!chip.href) return <span className={`${look} text-text-secondary`}>{chip.label}</span>;
  return (
    <a
      href={chip.href}
      target="_blank"
      rel="noopener noreferrer"
      aria-label={chip.name}
      draggable={false}
      onPointerDown={keepFromCard}
      onTouchStart={keepFromCard}
      onKeyDown={keepFromCard}
      className={`${look} focus-ring relative z-10 text-text-brand tp-hover:bg-bg-muted`}
    >
      <LinkIcon className="size-3.5" />
      {chip.label}
    </a>
  );
}
