"use client";

import { useRouter } from "next/navigation";
import { useCallback } from "react";
import { useStatusMessage } from "@/components/common/StatusMessage";
import { describeWriteError, type WriteError } from "@/lib/api/problem";

/**
 * F8 for the task detail: maps any mutation error through `describeWriteError`; a 404 (access revoked) also shows a status
 * message and leaves for the projects page. The caller shows the returned message inline.
 */
export function useWriteFeedback() {
  const router = useRouter();
  const status = useStatusMessage();
  return useCallback(
    (err: unknown): WriteError => {
      const described = describeWriteError(err);
      if (described.kind === "notFound") {
        status.show(described.message, { tone: "danger" });
        router.push("/projects");
      }
      return described;
    },
    [router, status],
  );
}
