import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import {
  dayRange,
  firstDayIndex,
  severityColor,
  severityName,
  severityTextColor,
  windowDaysLabel,
} from './home-collapsed';

describe('home collapsed', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-06-30T12:00:00Z'));
  });

  afterEach(() => vi.useRealTimers());

  it('lists every day of a range, both ends too', () => {
    expect(dayRange('2026-06-28T23:00:00Z', '2026-06-30')).toEqual(['2026-06-28', '2026-06-29', '2026-06-30']);
    // over the change of the hour
    expect(dayRange('2026-03-28', '2026-03-30')).toEqual(['2026-03-28', '2026-03-29', '2026-03-30']);
    expect(dayRange('2026-06-30', '2026-06-30')).toEqual(['2026-06-30']);
    expect(dayRange('2026-07-02', '2026-06-30')).toEqual([]);
    expect(dayRange(undefined, '2026-06-30')).toEqual([]);
  });

  it('finds the first day of the window', () => {
    const days = ['2026-06-28', '2026-06-30'];

    expect(firstDayIndex(days, '2026-06-28T10:00:00Z')).toBe(0);
    expect(firstDayIndex(days, '2026-06-29')).toBe(1);
    expect(firstDayIndex(days, '2026-07-01')).toBeNull();
  });

  it.each([
    ['2026-06-30T11:00:00Z', '1 day'],
    ['2026-06-29T12:00:00Z', '1 day'],
    ['2026-06-28T12:00:00Z', '2 days'],
  ])('the window since %s is %s', (since, label) => {
    expect(windowDaysLabel(since)).toBe(label);
  });

  it('names and colors the severities', () => {
    expect([0, 4, 99].map(severityName)).toEqual(['Critical', 'Unknown', '99']);
    expect(severityColor(0)).toBe('var(--p-red-500)');
    // dark on yellow
    expect([1, 2].map(severityTextColor)).toEqual(['#fff', '#222']);
  });
});
