"use client";

import { useState, type RefObject } from "react";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { ScorePicker } from "@/components/common/ScorePicker";
import { Button } from "@/components/ui";
import type { TaskScore } from "@/lib/api/types";

export interface ScoreDialogProps {
  /** Task key of the card being promoted, or null when closed. */
  taskKey: string | null;
  /** The card has an assignee, which the move removes (ADR 0158): the dialog says so. */
  assigned: boolean;
  onConfirm: (score: TaskScore) => void;
  onCancel: () => void;
  returnFocusRef?: RefObject<HTMLElement | null>;
}

/** Backlog -> ToDo (F4, ADR 0069): the person picks the score; the analyst step is optional. Cancel leaves the card where it was. */
export function ScoreDialog({ taskKey, assigned, onConfirm, onCancel, returnFocusRef }: ScoreDialogProps) {
  return (
    <Dialog
      open={taskKey !== null}
      onClose={onCancel}
      title={`Score ${taskKey ?? ""}`}
      description={`Choose a score to move this task to ToDo. The analyst agent is optional: you can score it yourself now, and no refinement round is needed.${assigned ? " The assignee will be removed." : ""}`}
      returnFocusRef={returnFocusRef}
    >
      <ScoreForm taskKey={taskKey ?? ""} onConfirm={onConfirm} onCancel={onCancel} />
    </Dialog>
  );
}

function ScoreForm({ taskKey, onConfirm, onCancel }: { taskKey: string; onConfirm: (score: TaskScore) => void; onCancel: () => void }) {
  const [score, setScore] = useState<TaskScore | null>(null);
  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        if (score !== null) onConfirm(score);
      }}
    >
      <ScorePicker value={score} onChange={setScore} label={`Score for ${taskKey}`} hint="Story points: 1, 2, 3, 5, 8 or 13." />
      <DialogActions>
        <Button variant="secondary" onClick={onCancel}>
          Cancel
        </Button>
        <Button type="submit" disabled={score === null}>
          Move to ToDo
        </Button>
      </DialogActions>
    </form>
  );
}
