// Pure helpers of the collapsible task sections (F1, C22). No React: unit-tested by the logic specs.
import type { TaskStatus } from "./api/types";

export type SectionId =
  | "description"
  | "attachments"
  | "refinement"
  | "agent-run"
  | "proposal"
  | "memory"
  | "comments"
  | "activity"
  | "links";

export interface SectionContext {
  taskStatus?: TaskStatus;
  /** A Queued or Running pipeline run (agent-run). */
  runActive?: boolean;
  /** Entries of a list section; undefined while loading. */
  count?: number;
  /** The run of the proposal Succeeded (proposal). */
  runSucceeded?: boolean;
}

/** A list section with more than this many entries starts collapsed. */
export const SECTION_COLLAPSE_OVER = 3;

/** Sections whose default depends on the number of entries. */
export const isCountSection = (id: SectionId) => id === "memory" || id === "comments" || id === "activity" || id === "links";

/** F1 default: true expanded, false collapsed, undefined = not known yet (a list still loading). */
export function sectionDefaults(sectionId: SectionId, context: SectionContext = {}): boolean | undefined {
  switch (sectionId) {
    case "description":
    case "attachments":
      return true;
    case "refinement":
      return context.taskStatus === "Backlog";
    case "agent-run":
      return context.runActive === true;
    case "proposal":
      // Phase 7: a Succeeded run whose task is still in Doing is the moment before the hand-back moves it to Review; the task
      // refetch after the run can land first, so the proposal opens then too.
      return context.taskStatus === "Review" || (context.runSucceeded === true && context.taskStatus === "Doing");
    default:
      return context.count === undefined ? undefined : context.count <= SECTION_COLLAPSE_OVER;
  }
}

/** C22. */
export const sectionStorageKey = (userId: string, sectionId: SectionId) => `taskpilot.section.${userId}.${sectionId}`;

export const OPEN_SECTION_EVENT = "taskpilot:open-section";

/** Asks a mounted section to expand (deep links, "Go to Cancel run"). The remembered state is not changed. */
export function openSection(sectionId: SectionId) {
  window.dispatchEvent(new CustomEvent<SectionId>(OPEN_SECTION_EVENT, { detail: sectionId }));
}

/** Expands the section, then scrolls to and focuses the element once it is rendered. */
export function revealElement(sectionId: SectionId, elementId: string) {
  openSection(sectionId);
  let tries = 20;
  const find = () => {
    const el = document.getElementById(elementId);
    if (!el) {
      if (tries-- > 0) window.setTimeout(find, 50);
      return;
    }
    el.scrollIntoView({ block: "center" });
    el.focus();
  };
  window.setTimeout(find, 0);
}
