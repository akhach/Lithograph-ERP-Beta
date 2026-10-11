import { describe, expect, it } from 'vitest';
import { workProgress } from './workProgress';

describe('work progress', () => {
  it('uses finished non-cancelled orders as the numerator and all non-cancelled orders as the denominator', () => {
    const progress = workProgress(2, 1, 3);
    expect(progress.counts).toBe('1 unfinished, 2 finished, 3 cancelled');
    expect(progress.percentage).toBe('2 of 3 non-cancelled orders finished (67%). Cancelled orders are not in this percentage.');
  });

  it('does not invent a percentage when every child is cancelled', () => {
    expect(workProgress(0, 0, 2).percentage).toBeNull();
  });
});
