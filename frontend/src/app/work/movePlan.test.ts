import { describe, expect, it, vi } from 'vitest';
import { ApiRequestError } from '../api/client';
import {
  commitDashboardMove,
  moveMessages,
  pickerError,
  planMove,
  savedMoveMatches,
  type MoveClock,
  type MoveRequest,
  type MoveSnapshot,
} from './movePlan';

const noon: MoveClock = {
  serverNow: '2026-10-11T08:00:00.000Z',
  timeZone: 'Asia/Yerevan',
  defaultDeadlineTime: '18:00',
};

describe('dashboard move planning', () => {
  it('keeps a future today time and asks when that time or the default has passed', () => {
    expect(planMove({
      mode: 'deadline',
      target: 'today',
      sourceColumn: 'urgent',
      order: { deadline: '2026-10-10T14:00:00.000Z' },
      clock: noon,
    })).toEqual({ kind: 'apply', deadline: null });

    const evening = { ...noon, serverNow: '2026-10-11T15:00:00.000Z' };
    expect(planMove({
      mode: 'deadline',
      target: 'today',
      sourceColumn: 'no_deadline',
      order: { deadline: null },
      clock: evening,
    })).toEqual({ kind: 'picker' });
    expect(pickerError('today', '2026-10-11', '20:00', evening, null)).toBeNull();
    expect(pickerError('today', '2026-10-10', '20:00', evening, null)).toBe(moveMessages.stayInToday);
    expect(pickerError('today', '2026-10-11', '23:00', { ...noon, serverNow: '2026-10-11T20:00:00.000Z' }, null)).toBe(moveMessages.stayInToday);
    expect(pickerError('today', '2026-10-11', '16:00', noon, '2026-10-10T14:00:00.000Z')).toBe(moveMessages.keepTodayTime);
  });

  it('uses the company-local +7 and +8 boundaries, including midnight', () => {
    expect(pickerError('next_7_days', '2026-10-12', '00:00', noon, null)).toBeNull();
    expect(pickerError('next_7_days', '2026-10-18', '23:59', noon, null)).toBeNull();
    expect(pickerError('next_7_days', '2026-10-19', '00:00', noon, null)).toBe(moveMessages.stayInNextSeven);
    expect(pickerError('later', '2026-10-19', '00:00', noon, null)).toBeNull();
    expect(pickerError('later', '2026-10-18', '23:59', noon, null)).toBe(moveMessages.stayInLater);

    const midnight = { ...noon, serverNow: '2026-10-11T20:00:00.000Z' };
    expect(pickerError('later', '2026-10-19', '00:00', midnight, null)).toBe(moveMessages.stayInLater);
    expect(pickerError('next_7_days', '2026-10-13', '00:00', midnight, null)).toBeNull();
    expect(pickerError('next_7_days', '2026-10-19', '23:59', midnight, null)).toBeNull();
    expect(pickerError('later', '2026-10-20', '00:00', midnight, null)).toBeNull();
    expect(pickerError('past_deadline', '2026-10-11', '12:00', noon, null)).toBe(moveMessages.stayInPast);
    expect(pickerError('past_deadline', '2026-10-11', '11:59', noon, null)).toBeNull();
  });

  it('clears urgency only for a deadline move and preserves it for a status move', () => {
    expect(planMove({
      mode: 'deadline',
      target: 'urgent',
      sourceColumn: 'later',
      order: { deadline: '2026-10-20T14:00:00.000Z' },
      clock: noon,
    })).toEqual({ kind: 'apply', deadline: null });
    expect(planMove({
      mode: 'status',
      target: 'on_hold',
      sourceColumn: 'in_production',
      order: { deadline: '2026-10-20T14:00:00.000Z' },
      clock: noon,
    })).toEqual({ kind: 'apply', deadline: null });
    expect(planMove({
      mode: 'status',
      target: 'awaiting_payment',
      sourceColumn: 'in_production',
      order: { deadline: null },
      clock: noon,
    }).kind).toBe('invalid');
    expect(planMove({
      mode: 'deadline',
      target: 'today',
      sourceColumn: 'today',
      order: { deadline: null },
      clock: noon,
    }).kind).toBe('noop');
  });

  it('confirms a lost response from the saved order and does not post a second time', async () => {
    const request: MoveRequest = { version: 1, mode: 'status', target: 'on_hold', deadline: null };
    const before: MoveSnapshot = { version: 1, deadline: '2026-10-20T14:00:00.000Z', isUrgent: true, workState: 'in_production' };
    const move = vi.fn(async () => {
      throw new ApiRequestError(0, 'NETWORK', 'lost');
    });
    const read = vi.fn(async () => ({ ...before, version: 2, workState: 'on_hold' }));
    const outcome = await commitDashboardMove({
      move,
      read,
      orderId: 'order-1',
      title: 'Cover',
      before,
      request,
      clock: noon,
    });
    expect(outcome).toMatchObject({ outcome: 'saved', message: 'Moved Cover.' });
    expect(move).toHaveBeenCalledTimes(1);
    expect(savedMoveMatches(await read.mock.results[0].value, request, before, noon)).toBe(true);
  });

  it('retries once when the saved version is unchanged, and stops on a conflict', async () => {
    const request: MoveRequest = { version: 4, mode: 'deadline', target: 'urgent', deadline: null };
    const before: MoveSnapshot = { version: 4, deadline: '2026-10-20T14:00:00.000Z', isUrgent: false, workState: 'pricing' };
    const move = vi.fn()
      .mockRejectedValueOnce(new ApiRequestError(503, 'UNAVAILABLE', 'lost'))
      .mockResolvedValueOnce({ changed: true });
    const read = vi.fn(async () => before);
    const outcome = await commitDashboardMove({
      move,
      read,
      orderId: 'order-1',
      title: 'Cover',
      before,
      request,
      clock: noon,
    });
    expect(outcome.outcome).toBe('saved');
    expect(move).toHaveBeenCalledTimes(2);

    const conflicted = vi.fn(async () => {
      throw new ApiRequestError(409, 'CONCURRENCY_CONFLICT', moveMessages.conflict);
    });
    const unread = vi.fn();
    const conflict = await commitDashboardMove({
      move: conflicted,
      read: unread,
      orderId: 'order-1',
      title: 'Cover',
      before,
      request,
      clock: noon,
    });
    expect(conflict.outcome).toBe('conflict');
    expect(unread).not.toHaveBeenCalled();
  });
});
