export type WorkProgress = {
  counts: string;
  percentage: string | null;
};

/** The percentage denominator is A-PRJ-06: finished non-cancelled children / non-cancelled children. */
export function workProgress(finished: number, unfinished: number, cancelled: number): WorkProgress {
  const counted = finished + unfinished;
  return {
    counts: `${unfinished} unfinished, ${finished} finished, ${cancelled} cancelled`,
    percentage: counted === 0
      ? null
      : `${finished} of ${counted} non-cancelled orders finished (${Math.round((finished / counted) * 100)}%). Cancelled orders are not in this percentage.`,
  };
}
