import { describe, expect, it } from 'vitest';

import { matchesFilter } from '../home-search-box/home-list-filter';
import {
  HomeListSort,
  HomeListSortKey,
  nextSort,
  sortIconOf,
  sortLabelOf,
  sortRows,
  sortTitleOf,
} from './home-list-sort';

interface Row {
  name: string;
  severity: number;
  moment?: string;
}
const rows: Row[] = [
  { name: 'cve-10', severity: 1, moment: '2026-06-29' },
  { name: 'CVE-9', severity: 0 },
  { name: 'cve-2', severity: 1, moment: '2026-06-30' },
  { name: 'CVE-2', severity: 3, moment: '2026-06-29' },
];
const sorted = (key: HomeListSortKey, reversed: boolean, list = rows) =>
  sortRows(list, { key, reversed }, { moment: (x) => x.moment, severity: (x) => x.severity, name: (x) => x.name }).map(
    (x) => x.name,
  );

describe('the sort of the home lists', () => {
  it('goes natural, reversed, off; another pill starts over', () => {
    const first = nextSort(null, 'severity');
    const second = nextSort(first, 'severity');

    expect(first).toEqual({ key: 'severity', reversed: false });
    expect(second).toEqual({ key: 'severity', reversed: true });
    expect(nextSort(second, 'severity')).toBeNull();
    expect(nextSort(second, 'name')).toEqual({ key: 'name', reversed: false });
  });

  it('sorts the severities worst first, and the ties stay in their order both ways', () => {
    expect(sorted('severity', false)).toEqual(['CVE-9', 'cve-10', 'cve-2', 'CVE-2']);
    expect(sorted('severity', true)).toEqual(['CVE-2', 'cve-10', 'cve-2', 'CVE-9']);
  });

  it('sorts the names as numbers, whatever their case', () => {
    expect(sorted('name', false)).toEqual(['cve-2', 'CVE-2', 'CVE-9', 'cve-10']);
    expect(sorted('name', true)).toEqual(['cve-10', 'CVE-9', 'cve-2', 'CVE-2']);
  });

  it('sorts the newest first, and leaves the ones without a moment last both ways', () => {
    expect(sorted('moment', false)).toEqual(['cve-2', 'cve-10', 'CVE-2', 'CVE-9']);
    expect(sorted('moment', true)).toEqual(['cve-10', 'CVE-2', 'cve-2', 'CVE-9']);
    expect(sorted('moment', false, [...rows].reverse()).at(-1)).toBe('CVE-9');
  });

  it('gives the rows as they are while it is off, and never moves the ones it receives', () => {
    const before = [...rows];
    expect(sortRows(rows, null, { moment: () => '', severity: () => 0, name: () => '' })).toBe(rows);
    sorted('name', true);

    expect(rows).toEqual(before);
  });

  it('says what is on', () => {
    const texts = (sort: HomeListSort | null, key: HomeListSortKey) => [
      sortIconOf(sort, key),
      sortTitleOf(sort, key),
      sortLabelOf(sort),
    ];

    expect(texts(null, 'moment')).toEqual([undefined, 'Sort by moment', 'by reach']);
    expect(texts({ key: 'name', reversed: false }, 'moment')).toEqual([undefined, 'Sort by moment', 'A to Z']);
    expect(texts({ key: 'moment', reversed: false }, 'moment')).toEqual([
      'pi-arrow-down',
      'Newest first',
      'newest first',
    ]);
    expect(texts({ key: 'moment', reversed: true }, 'moment')).toEqual(['pi-arrow-up', 'Oldest first', 'oldest first']);
  });
});

describe('matchesFilter', () => {
  it('looks for the text in any of the keys', () => {
    expect(matchesFilter(' NGINX ', 'redis', 'library/Nginx')).toBe(true);
    expect(matchesFilter('nginx', 'redis', null, undefined, '')).toBe(false);
    expect(matchesFilter('  ', null)).toBe(true);
  });
});
