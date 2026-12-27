import { describe, expect, it } from 'vitest';

import { HomeActiveVulnerabilityDto } from '@api/models/home-active-vulnerability-dto';
import {
  GroupBy,
  WaitGroup,
  sortWaitGroups,
  toWaitGroups,
  waitBucketOf,
  waitGroupDetails,
} from './home-fix-waiting.groups';

const TODAY = Date.parse('2026-06-30T12:00:00Z');

const row = (
  vulnerabilityId: string,
  packageName: string,
  imageNames: string[],
  more: Partial<HomeActiveVulnerabilityDto> = {},
): HomeActiveVulnerabilityDto => ({
  vulnerabilityId,
  packageName,
  packageKey: packageName,
  imageNames,
  imageDigests: [],
  images: imageNames.length,
  namespaceNames: ['web'],
  namespaces: 1,
  severityId: 1,
  isKnownExploited: false,
  workloads: 1,
  fixedVersion: '2',
  ...more,
});
const ROWS = [
  row('CVE-1', 'glibc', ['nginx:1', 'redis:7'], { fixSince: '2026-06-20T12:00:00Z' }),
  row('cve-1', 'openssl', ['nginx:1'], { fixSince: '2026-03-01T00:00:00Z', namespaceNames: ['api', 'web'] }),
  row('CVE-2', 'openssl', ['node:22'], { fixSince: null }),
  row('CVE-3', 'zlib', ['nginx:1', 'node:22', 'redis:7'], { fixSince: '2026-06-30T10:00:00Z' }),
];
const groupsBy = (by: GroupBy, rows = ROWS) => toWaitGroups(rows, by, TODAY);
const find = (groups: WaitGroup[], key: string) => groups.find((x) => x.key === key)!;

describe('toWaitGroups', () => {
  it.each<[GroupBy, string[]]>([
    ['id', ['id:cve-1', 'id:cve-2', 'id:cve-3']],
    ['package', ['package:glibc', 'package:openssl', 'package:zlib']],
    ['image', ['image:nginx:1', 'image:redis:7', 'image:node:22']],
  ])('groups by %s, whatever the case', (by, keys) => {
    expect(groupsBy(by).map((x) => x.key)).toEqual(keys);
  });

  it('counts each package, image and namespace of an entry once', () => {
    const group = find(groupsBy('id'), 'id:cve-1');

    expect(group.name).toBe('CVE-1');
    expect(group.rows).toHaveLength(2);
    expect([...group.packages]).toEqual(['glibc', 'openssl']);
    expect([...group.images]).toEqual(['nginx:1', 'redis:7']);
    expect([...group.namespaces]).toEqual(['web', 'api']);
  });

  it('waits since the oldest fix of its rows, in whole days', () => {
    const groups = groupsBy('id');

    expect(find(groups, 'id:cve-1').oldestFixSince).toBe('2026-03-01T00:00:00Z');
    expect(groups.map((x) => x.days)).toEqual([121, null, 0]);
  });

  it('takes the date of the rows that have one', () => {
    const [group] = groupsBy('package', [
      row('CVE-1', 'openssl', [], { fixSince: null }),
      row('CVE-2', 'openssl', [], { fixSince: '2026-06-28T12:00:00Z' }),
    ]);

    expect(group.days).toBe(2);
  });

  it('never waits less than 0 days (a clock ahead)', () => {
    expect(groupsBy('id', [row('CVE-1', 'a', [], { fixSince: '2026-07-04T00:00:00Z' })])[0].days).toBe(0);
  });
});

describe('sortWaitGroups', () => {
  const names = (groups: WaitGroup[]) => groups.map((x) => x.name);

  it('puts the longest wait first and the ones without a date last, or the most images first', () => {
    const groups = groupsBy('id');

    expect(names(sortWaitGroups(groups, 'wait'))).toEqual(['CVE-1', 'CVE-3', 'CVE-2']);
    expect(names(sortWaitGroups(groups, 'reach'))).toEqual(['CVE-3', 'CVE-1', 'CVE-2']);
    // the list given stays as it is
    expect(names(groups)).toEqual(['CVE-1', 'CVE-2', 'CVE-3']);
  });

  it('breaks a tie by the other one', () => {
    const since = (day: string) => ({ fixSince: `2026-06-${day}T00:00:00Z` });
    const groups = groupsBy('id', [
      row('a', 'p', ['1'], since('10')),
      row('b', 'p', ['1', '2'], since('10')),
      row('c', 'p', ['1', '2'], since('01')),
    ]);

    expect(names(sortWaitGroups(groups, 'wait'))).toEqual(['c', 'b', 'a']);
    expect(names(sortWaitGroups(groups, 'reach'))).toEqual(['c', 'b', 'a']);
  });
});

it('waitBucketOf: a bucket starts at its first day', () => {
  expect([0, 6, 7, 29, 30, 89, 90, 5000].map((x) => waitBucketOf(x).label)).toEqual([
    '< 7d',
    '< 7d',
    '7–30d',
    '7–30d',
    '30–90d',
    '30–90d',
    '≥ 90d',
    '≥ 90d',
  ]);
});

describe('waitGroupDetails', () => {
  it('tells, for an id, the fix of each package once', () => {
    const rows = [...ROWS, row('CVE-1', 'glibc', ['node:22'], { fixedVersion: '2' })];

    expect(waitGroupDetails(find(groupsBy('id', rows), 'id:cve-1'))).toEqual([
      'glibc → 2',
      'openssl → 2',
      '3 images · 2 ns',
      'fix known since 2026-03-01',
    ]);
  });

  it('tells the first 5 packages, and how many more', () => {
    const rows = ['a', 'b', 'c', 'd', 'e', 'f', 'g'].map((x) => row('CVE-1', x, ['i'], { fixedVersion: null }));

    expect(waitGroupDetails(groupsBy('id', rows)[0])).toEqual([
      ...['a', 'b', 'c', 'd', 'e'].map((x) => `${x} → ?`),
      '+2 more packages',
      '1 image · 1 ns',
      'fix known: no date',
    ]);
  });

  it('counts, for a package or an image, its ids and packages', () => {
    expect(waitGroupDetails(find(groupsBy('package'), 'package:zlib'))).toEqual([
      '1 id, 1 package',
      '3 images · 1 ns',
      'fix known since 2026-06-30',
    ]);
    expect(waitGroupDetails(find(groupsBy('image'), 'image:node:22')).slice(0, 2)).toEqual([
      '2 ids, 2 packages',
      'node:22',
    ]);
  });
});
