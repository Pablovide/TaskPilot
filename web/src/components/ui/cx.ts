/** Tiny class-name joiner (no clsx/tailwind-merge dependency, see ADR 0054). */
export function cx(...parts: ReadonlyArray<string | false | null | undefined>): string {
  return parts.filter(Boolean).join(" ");
}
