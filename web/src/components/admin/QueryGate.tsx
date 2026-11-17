"use client";

import type { UseQueryResult } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { Button } from "@/components/ui";
import { isForbidden, NOT_ALLOWED } from "@/lib/api/problem";

/** Loading / error (403 -> "not allowed") / ready states for a query; renders `children(data)` when data is there. */
export function QueryGate<T>({ query, what, children }: { query: UseQueryResult<T>; what: string; children: (data: T) => ReactNode }) {
  if (query.isPending) {
    return (
      <p role="status" className="text-body-md text-text-muted">
        Loading {what}…
      </p>
    );
  }
  if (query.isError) {
    return (
      <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
        <span>{isForbidden(query.error) ? NOT_ALLOWED : `Could not load ${what}.`}</span>
        {isForbidden(query.error) ? null : (
          <Button variant="secondary" onClick={() => void query.refetch()}>
            Retry
          </Button>
        )}
      </div>
    );
  }
  return <>{children(query.data)}</>;
}
