export const PART_SECONDS = 300;

type Recording = { id: string; from: number; to: number };

/** How many five-minute parts a recording is loaded in. */
export function partCount({ from, to }: Recording): number {
  return Math.max(1, Math.ceil((to - from) / PART_SECONDS));
}

export function partAddress({ id, from, to }: Recording, index: number): string {
  const start = from + index * PART_SECONDS;
  return `/api/replay/${id}/positions?from=${start}&to=${Math.min(to, start + PART_SECONDS)}`;
}
