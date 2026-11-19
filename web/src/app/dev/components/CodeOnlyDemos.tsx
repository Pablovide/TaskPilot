"use client";

import { useState } from "react";
import { ScorePicker } from "@/components/common/ScorePicker";
import { StatusMessageProvider, useStatusMessage, type StatusTone } from "@/components/common/StatusMessage";
import { Button } from "@/components/ui";
import type { TaskScore } from "@/lib/api/types";

const tones: StatusTone[] = ["info", "success", "warning", "danger"];

function StatusButtons() {
  const { show } = useStatusMessage();
  return (
    <div className="flex flex-wrap gap-2">
      {tones.map((tone) => (
        <Button key={tone} variant="secondary" onClick={() => show(`This is a ${tone} message.`, { tone })}>
          Show {tone}
        </Button>
      ))}
    </div>
  );
}

/** Code-only components that need state (not in Figma). AssigneePicker needs the API and is exercised on the board. */
export function CodeOnlyDemos() {
  const [score, setScore] = useState<TaskScore | null>(null);
  return (
    <>
      <ScorePicker value={score} onChange={setScore} hint="Optional analyst: the score is set by hand (ADR 0069)." />
      <StatusMessageProvider>
        <StatusButtons />
      </StatusMessageProvider>
    </>
  );
}
