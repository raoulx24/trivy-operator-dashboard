import { describe, expect, it } from 'vitest';

import { HomeHistoryDriftNormalizedDto } from '@api/models/home-history-drift-normalized-dto';
import { toDriftBoxes, toDriftItems, toPairStats } from './home-history-drift.boxes';

const image = (digest: string, repository: string) => ({ digest, repository, tag: '1', registry: 'docker.io' });
const pair = (vulnerabilityId: string, severityId: number, isKnownExploited = false) => ({
  vulnerabilityId,
  severityId,
  isKnownExploited,
  title: `title of ${vulnerabilityId}`,
});
const entry = (addedAt: string, imageIndex: number, namespaceIndexes: number[], ...pairs: [number, number][]) => ({
  addedAt,
  imageIndex,
  namespaceIndexes,
  pairs: pairs.map(([pairIndex, count]) => ({ pairIndex, count })),
});
const DTO = {
  from: '2026-06-01',
  isAvailable: true,
  namespaceNames: ['web', 'api', 'batch'],
  images: [image('d-redis', 'redis'), image('d-nginx', 'nginx')],
  pairs: [pair('CVE-1', 2), pair('CVE-2', 0, true), pair('CVE-3', 0)],
  entries: [
    entry('2026-06-10T08:00:00Z', 1, [0], [0, 1], [1, 2]),
    // the same digest and day, another history entry
    entry('2026-06-10T20:00:00Z', 1, [1], [0, 4]),
    entry('2026-06-12T09:00:00Z', 1, [0], [0, 1], [2, 1], [1, 1]),
    entry('2026-06-09T09:00:00Z', 0, [2], [0, 3]),
  ],
} as unknown as HomeHistoryDriftNormalizedDto;

const boxesOf = (dto = DTO, day?: string) => {
  const items = toDriftItems(dto);
  return toDriftBoxes(day ? items.filter((x) => x.day === day) : items, toPairStats(items));
};

it('toDriftItems: a row per entry and pair, with what the indexes point to', () => {
  const items = toDriftItems(DTO);

  expect(items).toHaveLength(7);
  expect(items[1]).toEqual({
    image: { dto: DTO.images[1], name: 'nginx:1' },
    pair: { dto: DTO.pairs[1], key: 'CVE-2|0' },
    day: '2026-06-10',
    addedAt: '2026-06-10T08:00:00Z',
    count: 2,
    namespaceNames: ['web'],
  });
  expect(toDriftItems({ ...DTO, entries: [] })).toEqual([]);
});

it('toPairStats: the first moment and all the namespaces of a pair, in any image', () => {
  const stats = toPairStats(toDriftItems(DTO));

  expect(stats.get('CVE-1|2')).toEqual({
    firstAddedAt: '2026-06-09T09:00:00Z',
    namespaces: new Set(['web', 'api', 'batch']),
  });
  expect(stats.size).toBe(3);
});

describe('toDriftBoxes', () => {
  it('has a box per image: the most rows first, with the namespaces of all its entries', () => {
    const { imageBoxes } = boxesOf();

    expect(imageBoxes.map((x) => [x.name, x.rows.length, x.namespaces, x.namespaceNames])).toEqual([
      ['nginx:1', 5, 2, ['api', 'web']],
      ['redis:1', 1, 1, ['batch']],
    ]);
  });

  it('lists the pairs of an image by day (the last first), severity and id; one row a day, with the counts summed', () => {
    const [nginx] = boxesOf().imageBoxes;

    expect(nginx.days.map((x) => [x.day, x.rows.map((r) => `${r.vulnerabilityId} ${r.count}`)])).toEqual([
      ['2026-06-12', ['CVE-2 1', 'CVE-3 1', 'CVE-1 1']],
      ['2026-06-10', ['CVE-2 2', 'CVE-1 5']],
    ]);
  });

  it('has a box per pair: the most rows first, then the worst severity', () => {
    const { pairBoxes } = boxesOf();

    expect(pairBoxes.map((x) => [x.key, x.rows.length])).toEqual([
      ['CVE-1|2', 3],
      ['CVE-2|0', 2],
      ['CVE-3|0', 1],
    ]);
    expect(pairBoxes[1]).toMatchObject({ title: 'title of CVE-2', isKnownExploited: true });
    expect(pairBoxes[0].days.map((x) => [x.day, x.rows.map((r) => r.name)])).toEqual([
      ['2026-06-12', ['nginx:1']],
      ['2026-06-10', ['nginx:1']],
      ['2026-06-09', ['redis:1']],
    ]);
  });

  it('tells of a pair when it was first added also when only one day is shown', () => {
    const { imageBoxes, pairBoxes } = boxesOf(DTO, '2026-06-12');

    expect(imageBoxes.map((x) => x.rows.length)).toEqual([3]);
    // equal numbers of rows: by severity, then by id
    expect(pairBoxes.map((x) => x.key)).toEqual(['CVE-2|0', 'CVE-3|0', 'CVE-1|2']);
    expect(pairBoxes[2]).toMatchObject({
      firstAddedAt: '2026-06-09T09:00:00Z',
      namespaces: 3,
      namespaceNames: ['api', 'batch', 'web'],
    });
  });

  it('orders the images with as many rows by name', () => {
    const entries = [entry('2026-06-10T08:00:00Z', 0, [0], [0, 1]), entry('2026-06-10T08:00:00Z', 1, [0], [0, 1])];
    const { imageBoxes, pairBoxes } = boxesOf({ ...DTO, entries } as HomeHistoryDriftNormalizedDto);

    expect(imageBoxes.map((x) => x.name)).toEqual(['nginx:1', 'redis:1']);
    expect(pairBoxes[0].rows.map((x) => x.name)).toEqual(['nginx:1', 'redis:1']);
  });
});
