import { describe, expect, it } from 'vitest';
import { formatWall, utcIsoToWall, wallTimeToUtcIso, withDefaultDeadlineTime } from './orderDeadline';

describe('company deadline conversion', () => {
  it('converts Yerevan wall time to UTC and back', () => {
    expect(wallTimeToUtcIso('2026-10-11', '18:00', 'Asia/Yerevan')).toBe('2026-10-11T14:00:00.000Z');
    expect(utcIsoToWall('2026-10-11T14:00:00.000Z', 'Asia/Yerevan')).toEqual({ date: '2026-10-11', time: '18:00' });
    expect(utcIsoToWall('2026-12-31T20:00:00.000Z', 'Asia/Yerevan')).toEqual({ date: '2027-01-01', time: '00:00' });
    expect(formatWall('2026-10-11T14:00:00.000Z', 'Asia/Yerevan')).toContain('18:00');
  });

  it('follows daylight-saving zones and the company default time', () => {
    expect(wallTimeToUtcIso('2026-01-15', '18:00', 'America/New_York')).toBe('2026-01-15T23:00:00.000Z');
    expect(wallTimeToUtcIso('2026-07-15', '18:00', 'America/New_York')).toBe('2026-07-15T22:00:00.000Z');
    expect(withDefaultDeadlineTime('2026-10-11', '', '18:00:00')).toEqual({ date: '2026-10-11', time: '18:00' });
    expect(withDefaultDeadlineTime('2026-10-11', '09:30', '18:00')).toEqual({ date: '2026-10-11', time: '09:30' });
    expect(withDefaultDeadlineTime('', '18:00', '18:00')).toEqual({ date: '', time: '' });
  });
});
