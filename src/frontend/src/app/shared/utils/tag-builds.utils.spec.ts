import { describe, expect, it } from 'vitest';

import { TagBuildDto } from '@api/models/tag-build-dto';
import {
  ageInDays,
  hoursText,
  registryLeadHours,
  shortDigest,
  tagBuildAgeText,
  tagBuildMarkers,
  tagBuildSegments,
  tagBuildTipLines,
} from './tag-builds.utils';

const NOW = Date.parse('2026-06-30T00:00:00Z');
const daysAgo = (days: number): string => new Date(NOW - days * 86_400_000).toISOString();

const BLUE = 'var(--tod-rebuild-segment)';
const DARK_BLUE = 'var(--tod-rebuild-segment-alt)';
const ORANGE = 'var(--tod-rebuild-registry)';

// a build the cluster found some days ago, seen until `lastSeen` days ago (by default it is not seen again)
const build = (name: string, firstSeen: number, more: Partial<TagBuildDto> = {}): TagBuildDto => ({
  digest: `sha256:${name}`,
  clusterDigests: [`sha256:${name}`],
  firstSeenAt: daysAgo(firstSeen),
  clusterFirstSeenAt: daysAgo(firstSeen),
  clusterLastSeenAt: daysAgo(firstSeen),
  foundBy: 'Cluster',
  awaitingRescan: false,
  isDrift: false,
  isRunning: false,
  ...more,
});
const segments = (...builds: TagBuildDto[]) =>
  tagBuildSegments(builds, NOW).map((x) => [x.start, x.end, x.color, `${x.band}/${x.bands}`]);

describe('tag builds utils', () => {
  describe('the segments of a tag', () => {
    it('are none without builds, and one until today for one build', () => {
      expect(segments()).toEqual([]);
      expect(segments(build('a', 30))).toEqual([[30, 0, BLUE, '0/1']]);
    });

    it('go from each build to the next, in two blues in turn', () => {
      expect(segments(build('a', 30), build('b', 20), build('c', 5, { isRunning: true }))).toEqual([
        [30, 20, BLUE, '0/1'],
        [20, 5, DARK_BLUE, '0/1'],
        [5, 0, BLUE, '0/1'],
      ]);
    });

    it('are orange for a build that never ran here, which takes no blue', () => {
      const registryOnly = build('b', 20, { clusterFirstSeenAt: null, clusterLastSeenAt: null, clusterDigests: [] });

      expect(segments(build('a', 30), registryOnly, build('c', 5)).map((x) => x[2])).toEqual([BLUE, ORANGE, DARK_BLUE]);
    });

    it('are split in stripes, the oldest on top, while an older build still runs', () => {
      expect(segments(build('a', 30, { isRunning: true }), build('b', 20, { isRunning: true }))).toEqual([
        [30, 20, BLUE, '0/1'],
        [20, 0, BLUE, '0/2'],
        [20, 0, DARK_BLUE, '1/2'],
      ]);
    });

    it('are split only until the last report that showed the older build', () => {
      expect(segments(build('a', 30, { clusterLastSeenAt: daysAgo(12) }), build('b', 20))).toEqual([
        [30, 20, BLUE, '0/1'],
        [20, 12, BLUE, '0/2'],
        [20, 12, DARK_BLUE, '1/2'],
        [12, 0, DARK_BLUE, '0/1'],
      ]);
    });

    it('join the pieces of a build that stays in its stripe', () => {
      // a runs on; b until 5 days ago; c comes 10 days ago
      const [a, b, c] = [
        build('a', 30, { isRunning: true }),
        build('b', 20, { clusterLastSeenAt: daysAgo(10) }),
        build('c', 10),
      ];

      expect(segments(a, b, c)).toEqual([
        [30, 20, BLUE, '0/1'],
        [20, 0, BLUE, '0/2'],
        [20, 10, DARK_BLUE, '1/2'],
        [10, 0, BLUE, '1/2'],
      ]);
    });

    it('move a build up a stripe when the one above it ends as another starts', () => {
      const builds = [
        build('a', 30, { clusterLastSeenAt: daysAgo(10) }),
        build('b', 20, { isRunning: true }),
        build('c', 10),
      ];

      expect(segments(...builds)).toEqual([
        [30, 20, BLUE, '0/1'],
        [20, 10, BLUE, '0/2'],
        [20, 10, DARK_BLUE, '1/2'],
        [10, 0, DARK_BLUE, '0/2'],
        [10, 0, BLUE, '1/2'],
      ]);
    });

    it('are not split when the older build only awaits a rescan', () => {
      const awaiting = build('a', 30, { isRunning: true, awaitingRescan: true, clusterLastSeenAt: daysAgo(25) });

      expect(segments(awaiting, build('b', 20))).toEqual([
        [30, 20, BLUE, '0/1'],
        [20, 0, DARK_BLUE, '0/1'],
      ]);
    });

    it('are not split when the next build holds the digests of the older one', () => {
      const next = build('b', 20, { isRunning: true, clusterDigests: ['sha256:a', 'sha256:b'] });

      expect(segments(build('a', 30, { isRunning: true }), next)).toEqual([
        [30, 20, BLUE, '0/1'],
        [20, 0, DARK_BLUE, '0/1'],
      ]);
    });
  });

  it('marks only the rebuilds the registry saw first', () => {
    const builds = [
      build('first', 30, { foundBy: 'Registry' }),
      build('cluster', 20, { isDrift: true }),
      build('registry', 10, { isDrift: true, foundBy: 'Registry' }),
      build('notHere', 5, { isDrift: true, foundBy: 'Registry', clusterFirstSeenAt: null }),
    ];

    expect(tagBuildMarkers(builds, NOW)).toEqual([
      { at: 10, kind: 'tick', label: 'Rebuilt: registry, the registry saw it first' },
      { at: 5, kind: 'tick', label: 'Rebuilt: notHere, the registry saw it first (not in the cluster)' },
    ]);
  });

  it('lists the builds newest first, with what is special about each', () => {
    const builds = [
      build('a', 30, { foundBy: 'Registry' }),
      build('b', 20, { foundBy: 'Registry', clusterFirstSeenAt: null }),
      build('c', 10, { isRunning: true }),
    ];

    expect(tagBuildTipLines(builds)).toEqual([
      '2026-06-20 · c · running',
      '2026-06-10 · b · not run here',
      '2026-05-31 · a · registry first',
    ]);
  });

  it('lists the last 6 builds, and counts the older ones', () => {
    const lines = tagBuildTipLines([8, 7, 6, 5, 4, 3, 2, 1].map((x) => build(`b${x}`, x)));

    expect(lines).toHaveLength(7);
    expect(lines[0]).toContain('b1');
    expect(lines[5]).toContain('b6');
    expect(lines[6]).toBe('and 2 older');
  });

  it('knows how long the registry was ahead, only when it saw the build first', () => {
    const seen = { registryFirstSeenAt: daysAgo(3), clusterFirstSeenAt: daysAgo(1) };

    expect(registryLeadHours(build('a', 3, { foundBy: 'Registry', ...seen }))).toBe(48);
    expect(registryLeadHours(build('a', 3, { foundBy: 'Cluster', ...seen }))).toBeNull();
    expect(registryLeadHours(build('a', 3, { foundBy: 'Registry', ...seen, clusterFirstSeenAt: null }))).toBeNull();
    // never behind
    expect(registryLeadHours(build('a', 3, { foundBy: 'Registry', ...seen, clusterFirstSeenAt: daysAgo(4) }))).toBe(0);
  });

  it.each([
    [null, ''],
    [0.4, '< 1h'],
    [1, '1h'],
    [47.4, '47h'],
    [48, '2d'],
    [84, '4d'],
  ])('writes %s hours as "%s"', (hours, text) => {
    expect(hoursText(hours)).toBe(text);
  });

  it('writes ages in whole days', () => {
    expect([0.9, 1, 2.9].map(tagBuildAgeText)).toEqual(['< 1d', '1d', '2d']);
    expect([daysAgo(1.5), daysAgo(-2), null, undefined].map((x) => ageInDays(x, NOW))).toEqual([1.5, 0, 0, 0]);
  });

  it('shortens a digest', () => {
    expect(shortDigest('sha256:0123456789abcdef')).toBe('0123456789ab');
    expect(shortDigest('0123')).toBe('0123');
  });
});
