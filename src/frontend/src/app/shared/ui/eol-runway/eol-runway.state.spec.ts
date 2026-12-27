import { describe, expect, it } from 'vitest';

import { eolRelative, eolStateOf, parseEolDay } from './eol-runway.state';

const DAY = 86_400_000;
const TODAY = Date.parse('2026-06-30T00:00:00Z');
const inDays = (days: number): number => TODAY + days * DAY;

describe('end of life state', () => {
  it('reads a day as midnight UTC, also from a longer date', () => {
    expect(parseEolDay('2026-06-30')).toBe(TODAY);
    expect(parseEolDay('2026-06-30T23:59:59+02:00')).toBe(TODAY);
    expect([null, undefined, '', 'soon', '2026-13-01'].map(parseEolDay)).toEqual(Array(5).fill(undefined));
  });

  it.each([
    [-1, undefined, 'eol'],
    [0, undefined, 'eol'],
    [1, undefined, 'risky'],
    [29, -100, 'risky'],
    [30, undefined, 'supported'],
    [30, 0, 'eoas'],
    [30, 1, 'supported'],
  ])('ending in %s days, active support in %s days: %s', (eol, eoas, state) => {
    expect(eolStateOf(inDays(eol), eoas === undefined ? undefined : inDays(eoas), TODAY)).toBe(state);
  });

  it('takes other days of risk', () => {
    expect(eolStateOf(inDays(60), undefined, TODAY, 90)).toBe('risky');
  });

  it.each([
    [0, 'today'],
    [1, 'in 1 day'],
    [-1, '1 day ago'],
    [59, 'in 59 days'],
    [60, 'in 2 months'],
    [-300, '10 months ago'],
    [700, 'in 23 months'],
    [731, 'in 2y 0m'],
    [-1000, '2y 9m ago'],
  ])('%s days from today is "%s"', (days, text) => {
    expect(eolRelative(inDays(days), TODAY)).toBe(text);
  });
});
