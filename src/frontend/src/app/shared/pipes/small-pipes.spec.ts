import { describe, expect, it } from 'vitest';

import { GenericObjectArraySummaryPipe } from './generic-object-array-summary.pipe';
import { FriendlyTimePipe } from './local-time.pipe';
import { UnPascalCasePipe } from './un-pascal-case.pipe';
import { WeekdayNamePipe } from './weekday-name.pipe';

describe('FriendlyTimePipe', () => {
  const pipe = new FriendlyTimePipe();
  const utc = '2026-06-30T22:15:42Z';

  it('writes the UTC time, or only the day', () => {
    expect(pipe.transform(utc).trim()).toBe('2026-06-30 22:15:42');
    expect(pipe.transform(utc, false, true).trim()).toBe('2026-06-30');
    expect(pipe.transform('2026-07-01T00:15:42+02:00').trim()).toBe('2026-06-30 22:15:42');
  });

  it('writes the local time without the seconds, and says so', () => {
    const date = new Date(utc);
    const two = (x: number) => String(x).padStart(2, '0');
    const day = `${date.getFullYear()}-${two(date.getMonth() + 1)}-${two(date.getDate())}`;

    expect(pipe.transform(utc, true)).toBe(`${day} ${two(date.getHours())}:${two(date.getMinutes())} (local)`);
  });

  it.each([undefined, '', 'yesterday'])('has no time for %s', (value) => {
    expect(pipe.transform(value)).toBe('N/A');
  });
});

describe('UnPascalCasePipe', () => {
  it.each([
    ['ConfigAuditReport', 'Config Audit Report'],
    ['XMLHttpRequest', 'XML Http Request'],
    ['clusterRBACReport', 'cluster RBAC Report'],
    ['Sha256Digest', 'Sha256 Digest'],
    ['already apart', 'already apart'],
    [null, ''],
  ])('splits %s', (text, expected) => {
    expect(new UnPascalCasePipe().transform(text)).toBe(expected);
  });

  it('leaves words out', () => {
    expect(new UnPascalCasePipe().transform('ConfigAuditReport', ['Report', 'Aud'])).toBe('Config Audit');
  });
});

describe('WeekdayNamePipe', () => {
  it('names the UTC day', () => {
    const names = ['2026-11-11', '2026-11-11T23:59:59-05:00', 'someday', '', null, undefined];

    expect(names.map((x) => new WeekdayNamePipe().transform(x))).toEqual(['Wednesday', 'Wednesday', '', '', '', '']);
  });
});

describe('GenericObjectArraySummaryPipe', () => {
  it('writes the name and the number of each object, and skips the ones without exactly one of each', () => {
    const values = [
      { name: 'a', count: 1 },
      { count: 0, title: 'b' },
      { name: 'c' },
      { a: 'x', b: 'y', n: 1 },
      null,
      7,
    ];

    expect(new GenericObjectArraySummaryPipe().transform(values)).toBe('"a": 1, "b": 0');
  });

  it.each([[null], [undefined], [[]]])('is empty for %s', (value) => {
    expect(new GenericObjectArraySummaryPipe().transform(value)).toBe('');
  });
});
