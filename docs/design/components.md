# UI components

Code: `web/src/components/ui/`. Figma Components page `8:292` (per-component node ids were not readable, MCP node reads
failed; the page id is given). Tokens: `docs/ui-design-system.md`. Live gallery (development only): `/dev/components`.

| Component | Props | Variants | Figma | A11y notes |
| --- | --- | --- | --- | --- |
| `Button` | `variant`, `state`, native button props | Primary / Secondary / Ghost / Danger x Default / Hover / Focus / Disabled; 36px high, Body/MD Medium | 8:292 Button | native `disabled`; pass `aria-describedby` to a "Available in a later iteration" hint; focus ring |
| `Input` | `label`, `hint`, `error`, native input props | Default / Focus / Error / Disabled; 40px high, 320px wide | 8:292 Input | `<label for>`; hint/error linked by `aria-describedby`; `aria-invalid` on error |
| `Badge` | `tone` | neutral / brand / agent / success / warning / danger | 8:292 Badge | text only, contrast per tokens |
| `Avatar` | `kind`, `size`, `initials`, `label` | Human / Agent / Unassigned x Sm 24 / Md 32; agent = violet + sparkle | 8:292 Avatar | `role="img"` + `aria-label` (name, "AI Agent", "Unassigned") |
| `NavItem` | `active`, `state`, `icon`, anchor props | Default / Hover / Active; 16px icon | 8:292 NavItem | `<a>`, `aria-current="page"` when active |
| `Tab` | `selected`, button props | Default / Selected (underline) | 8:292 Tab | `role="tab"`, `aria-selected`; parent supplies `role="tablist"` |
| `Toggle` | `checked`, `defaultChecked`, `onCheckedChange`, `disabled` | On / Off / Disabled; 36x20 | 8:292 Toggle | `role="switch"`, `aria-checked`; caller supplies the accessible name |
| `ColumnHeader` | `title`, `count` | - | 8:292 ColumnHeader | `<h2>`; count read as "N tasks" |
| `TaskCard` | `taskKey`, `title`, `score`, `assigneeKind`, `assigneeName`, `assigneeInitials`, `variant`, `status`, `statusTone` | Default / Agent / Blocked / Dragging; 248px wide | 8:292 TaskCard | `<article>` + `<h3>`; blocked and agent state also carried by text tag, not colour alone |
| `PipelineStage` | `name`, `status`, `detail` | done / running / pending / blocked | 8:292 PipelineStage | status stated in text; never an assignee |
| `Comment` | `author`, `authorKind`, `initials`, `meta`, `tag`, children | Human / Agent | 8:292 Comment | `<article>`; agent marked with "AI" badge and sparkle |

Helpers: `cx()` class joiner, inline SVG icons (`SparkleIcon`, `BoardIcon`, `CheckIcon`). No new packages (ADR 0054).

## Shared primitives (code-only, not in Figma)

Code: `web/src/components/common/` (ADR 0078; moved out of `admin/` for the Kanban frontend, task 3.3). Built with tokens and native elements; no Figma node exists. Admin-only `Table` and `TabBar` stay in `web/src/components/admin/`.

| Component | Props | Notes | Figma | A11y notes |
| --- | --- | --- | --- | --- |
| `Dialog` / `DialogActions` | `open`, `onClose`, `title`, `description`, `returnFocusRef` | native modal `<dialog>`; children mount only while open | code-only, not in Figma | `aria-labelledby`/`describedby`; Escape closes; focus returns to the opener |
| `ConfirmDialog` | `title`, `message`, `warning`, `confirmLabel`, `pending`, `error`, `onConfirm`, `onCancel` | deactivate user, demote admin; Cancel autofocused | code-only, not in Figma | same as `Dialog`; danger button |
| `Select` | `label`, `hint`, `error`, native select props | native `<select>`, same anatomy as `Input` | code-only, not in Figma | `<label for>`, `aria-invalid`, `aria-describedby` |
| `FormMessage`, `QueryGate` | `message`; `query`, `what` | form-level problem text; loading / error / 403 state | code-only, not in Figma | `role="alert"` / `role="status"` |

## Code-only components for the Kanban frontend (not in Figma)

Code: `web/src/components/common/` (ADR 0080, task 3.3). Tokens only; no motion, so `prefers-reduced-motion` is respected by construction.

| Component | Props | Notes | Figma | A11y notes |
| --- | --- | --- | --- | --- |
| `StatusMessageProvider` / `useStatusMessage()` | `show(text, { tone? })`; tones `info`, `success`, `warning`, `danger` | one provider mounted in the `(app)` layout, bottom-right stack of at most 3, auto-dismiss after 8 s, dismiss button | code-only, not in Figma | `role="status"` `aria-live="polite"` region; danger messages in a `role="alert"` region |
| `ScorePicker` | `value` (1, 2, 3, 5, 8, 13 or null), `onChange`, `label`, `hint`, `error`, `disabled` | pill radios, none selected by default | code-only, not in Figma | native radio group in a `<fieldset>`/`<legend>`: Tab enters, arrows move and select |
| `AssigneePicker` | `projectId`, `value` (user id), `onChange(member)`, `excludeUserId`, `label`, `disabled` | search field + list of active project members with `Avatar`; the AI Agent row is visible but disabled with "Available in a later iteration" | code-only, not in Figma | combobox + listbox, `aria-activedescendant`; ArrowUp/Down, Home/End, Enter |
| `MoveMenu` (`components/board`) | `card`, `onMove(to)` | per-card "Move to..." menu button listing the other columns; refused targets disabled with the `canDrop` reason | code-only, not in Figma | WAI-ARIA menu button: Enter/Space/ArrowDown open, arrows move, Escape closes and returns focus; the non-drag alternative (ADR 0082) |
| `ScoreDialog`, `AssignDialog`, `NewTaskDialog` (`components/board`) | `open`, `onConfirm`, `onCancel` (+ card or project) | `Dialog` around `ScorePicker` (Backlog -> ToDo), `AssigneePicker` (drop on Doing without assignee) and the title / description form (CreateTask) | code-only, not in Figma | as `Dialog`; stays open on errors; cancel puts the card back |
| Drop-zone state (`BoardColumn`) | `dropState` (`valid` / `blocked`), `blockedReason` while dragging | refused column: dashed `border-strong` border, its cards dimmed, the reason in `text-secondary` at full contrast under its header; valid column under the pointer gets the focus border and brand-subtle fill | code-only, not in Figma | reason text ("Blocked", "Done is final", "Not an allowed move") with a visually hidden "Cannot drop here:" prefix; announced on drop; no colour transition under reduced motion |
| Pending card (`BoardCard`) | `pending` | card with a move in flight: dimmed (`opacity-60`), not draggable | code-only, not in Figma | `aria-disabled="true"` on the draggable element |
| Card footer indicator (`TaskCard`) | `linkCount`, `blockedByOpen` (optional, 0 = hidden) | footer row only when one is > 0: `LinkIcon` + count, and a `Badge` warning "Blocked by n"; card height grows only then | code-only addition: Figma 8:292 / 15:293 has no slot (not verifiable, C1) | count is read as "n links" (sr-only text, icon decorative); "Blocked by n" is text, never colour alone |
| `LinksSection`, `LinkTaskDialog` (`components/task`) | `task` | outgoing groups (Blocks, Depends on, Relates to) with Remove + `ConfirmDialog`; incoming groups (Blocked by, Depended on by, Related from) read-only; dialog = search listbox first (gets focus on open), then link-type `Select` | deviation from Figma 2:257 (read in review 1): the design shows one flat "TP-08 - title" list; grouped by type and direction because A7 requires it | WAI-ARIA combobox + listbox (`aria-activedescendant`, arrows/Home/End, Enter picks, first Escape clears the search); Remove has `aria-label` "Remove link to TP-3 (blocks)" |
| `AttachmentsSection` (`components/task`) | `task` | file list (name, size, uploader, date), download button per file, "+ Upload", drop state: dashed `border-focus` + `bg-brand-subtle` (hint says "Wait for the current upload to finish" while one runs) | deviation from Figma 2:257: the design shows bordered rows with a file icon; plain rows with a download button (to align in a later design pass) | `role="progressbar"` + `aria-valuenow` while uploading; results in the `StatusMessage` live region; hidden `<input type="file" aria-label="Attachment file">` |
| `ActivityTimeline` (`components/task`) | `taskId` | avatar + "actor sentence" + relative time (absolute in `title`) + agent chip (`model · n tokens · cost`, each part only when present; cost 0 shows `local`); newest first | deviation from Figma 2:257: the design puts Comments / Task memory / Activity in tabs; stacked under Comments until task memory exists (3.7 adds the tab strip) | `<ol>`, `<time dateTime>`; comment entries link to `#comment-<id>` |
| `RefinementSection` (`components/task`, task 3.6) | `task` | Backlog: "Ask analyst" (Primary; `aria-disabled` + the C14 reason sentence), run state (`Badge` status, tokens / budget / attempt / model, one `PipelineStage` "Analyst": Queued / "Analysing · 2 min 05 s" / "Cancelling…" / Finished / "Failed: <C4 reason>"), "Cancel run" (Secondary) while active; open round = proposed score, rationale, numbered checklist (answered: agent-filled check + answer text; unanswered: inline answer box), re-evaluation note (agent-subtle) or "not asked again: <reason>" (warning-subtle); Ready round on a Backlog task: `ScorePicker` "Confirmed score" + "Confirm score" + "Promote to ToDo"; closed rounds in `<details>` with outcome, score, evaluation rationale. Other statuses: read-only history, hidden when there are no rounds | Figma 2:257 "agentRun" block (header + meta line + stage row + Cancel run on the right); the design shows a pipeline run, the analyst has a single stage; the checklist is code-only (Figma shows the questions only as comments) | sr-only `role="status"` live region announces state changes only (never the ticking time); each answer box is a labelled `Textarea` ("Answer to question n"); focus after an answer moves to the next unanswered box, else to the note (`tabIndex=-1`); disabled actions keep focus with `aria-disabled` + `aria-describedby` reason |
| Refinement comment tag (`CommentsSection`) | from `ListRefinementRounds` | agent question comments tagged "Refinement round n · question i/m", their answers "· answer i/m" (`Comment.tag`) | Figma 2:257 comment header | text tag, not colour |
| Board active-run chip (`components/board/model.ts`) | `TaskCard.activeRun` (requested contract field) | `TaskCard` status tag in agent tone: "Analysing…" (analyst Running), "Queued"; Blocked wins | Figma 15:293 TP-22 "Analyzing…", TP-16 "Queued" | text tag; absent field = no chip |

## Admin primitives (code-only, not in Figma)

Code: `web/src/components/admin/` (ADR 0078). `/admin` only.

| Component | Props | Notes | Figma | A11y notes |
| --- | --- | --- | --- | --- |
| `Table`, `THead`, `Th`, `Tr`, `Td` | `caption` | native `<table>`, hidden `<caption>` as the name | code-only, not in Figma | `scope="col"` headers |
| `TabBar` | `tabs`, `selected`, `onSelect`, `idPrefix`, `label` | tablist over `Tab`; supports a disabled tab with a description | code-only, not in Figma | roving tabindex, arrows/Home/End |
| `AiProviderTab` (`components/admin`) | none (reads `GetAiProvider`) | admin "AI provider" tab: provider Select (Commercial disabled, "Available in a later iteration"), model, endpoint, max tokens, write-only API key (Commercial only), Save, and a "Test connection" section with a `role="status"` result region; states: loading, "No provider configured yet", saved, test busy / ok / failed | code-only, not in Figma (ADR 0078, ADR 0101) | every field labelled, errors via `aria-describedby`, test result in `aria-live="polite"`, keyboard only |

## Project settings (task 3.5b, screen 06 `2:485`)

Code: `web/src/components/settings/`, route `/projects/[projectId]/settings` (ADR 0111). Figma 06 is a wireframe; these are
code-only compositions of `Button`, `Input`, `Badge`, `Avatar`, `Dialog` and `ConfirmDialog` (ADR 0078).

| Component | Props | Notes | Figma | A11y notes |
| --- | --- | --- | --- | --- |
| `MembersSection` | `projectId`, `isAdmin` | read-only teams with access and members (inactive ones flagged); "Manage in Admin" for administrators | deviation from `2:541`: no email or role columns and no add / remove (`ListProjectMembers` has neither; managed in Admin) | lists named by their headings; the avatar is hidden from assistive tech because the name follows as text |
| `RepositorySection` | `projectId`, `archived` | loading / error / not linked / linked; Edit dialog; Unlink confirmation | `2:585` shows only URL, branch, a sync line and "Sync now" | `role="status"` region "Repository sync status" announces status changes; focus goes to the heading after link and unlink |
| `RepositoryForm` | `link` (null = Link), `pending`, `error`, `onSubmit`, `onCancel` | URL with client pre-check and host hint, default branch, token with Show / Hide, "Remove token" when one is stored, warning when a kept token would go to another host | code-only, not in Figma | every field labelled; errors via `aria-describedby`; focus on the first invalid field; submit `aria-disabled` while pending; native checkbox |
| `LinkedRepository` | `projectId`, `link`, `archived`, sync state and action callbacks | definition list (URL, branch, "Token stored", status badge and failure message, last synced, short head sha, size), Sync now / Edit / Unlink, branch list | code-only, not in Figma | status is text, never colour alone; Sync now `aria-disabled` while queued or running (and on archived projects, with the reason); the scrollable branch list is focusable |

The reassign dialog's "Working branch" field offers the synced branches in a native `<datalist>` (suggestions only).
