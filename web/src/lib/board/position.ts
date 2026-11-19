// Fractional index for board order (F5). Pure module (C6): no imports.

/** Smallest gap between two positions the client will still split; below it the server (decimal) could not keep them distinct. */
export const MIN_GAP = 1e-9;

/**
 * Position for a card dropped at `index` of a column.
 * `neighbours` = the positions of the OTHER cards of the target column (the dragged card excluded), ascending as on the board.
 * `index` = where the card lands in that list (0 = top, `neighbours.length` = bottom); it is clamped.
 *
 * - empty column -> 1
 * - bottom -> last + 1
 * - between a and b -> (a + b) / 2
 * - top -> first / 2 when first > 0 (stays positive, never crosses 0), else first - 1. Documented rule, used everywhere.
 *
 * Returns null when the new position would sit closer than MIN_GAP to a neighbour (or is not finite): the caller then omits the
 * position on a cross-column move (the server appends) or skips the request and refetches on a same-column reorder. No renumbering.
 */
export function positionAt(neighbours: readonly number[], index: number): number | null {
  const n = neighbours.length;
  if (n === 0) return 1;
  const i = Math.min(Math.max(Math.trunc(Number.isFinite(index) ? index : n), 0), n);
  let result: number;
  if (i === n) {
    result = neighbours[n - 1] + 1;
  } else if (i === 0) {
    const first = neighbours[0];
    result = first > 0 ? first / 2 : first - 1;
    if (first - result < MIN_GAP) return null;
  } else {
    const a = neighbours[i - 1];
    const b = neighbours[i];
    if (b - a < MIN_GAP) return null;
    result = (a + b) / 2;
  }
  return Number.isFinite(result) ? result : null;
}

/**
 * Board filters hide cards, but positions and cache order cover the whole column. Maps a drop index counted in the VISIBLE cards
 * (dragged card excluded) to the index in the FULL column (dragged card excluded): the card lands just before the full-list card
 * that is the visible card at `visibleIndex`, or at the end when it lands after the last visible card.
 */
export function fullIndexFromVisible(fullIds: readonly string[], visibleIds: readonly string[], visibleIndex: number): number {
  if (visibleIndex >= visibleIds.length) return fullIds.length;
  const at = fullIds.indexOf(visibleIds[Math.max(visibleIndex, 0)]);
  return at < 0 ? fullIds.length : at;
}
