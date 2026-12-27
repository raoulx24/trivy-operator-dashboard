import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';

import { buildPivotGraph, pivotGraphColumns, pivotGraphHeight, pivotGraphNodeHeight } from './home-pivot-graph';
import { HomePivotState } from './home-pivot-state';
import { groupByDay, PivotEntry, PivotOption } from './home-pivot.types';

// 'day image pair' in short: '29 nginx CVE-1|0'
const entry = (text: string, isKnownExploited = false): PivotEntry => {
  const [day, name, pairKey] = text.split(' ');
  const [vulnerabilityId, severityId] = pairKey.split('|');
  return {
    day: `2026-06-${day}`,
    digest: `sha256:${name}`,
    name,
    pairKey,
    vulnerabilityId,
    severityId: Number(severityId),
    isKnownExploited,
  };
};
const D29 = '2026-06-29';
const D30 = '2026-06-30';
const NGINX = 'sha256:nginx';
const REDIS = 'sha256:redis';

describe('HomePivotState', () => {
  const entries = signal<PivotEntry[]>([]);
  const isExpanded = signal(true);
  let state: HomePivotState;

  beforeEach(() => {
    entries.set([
      entry('29 nginx CVE-1|0'),
      entry('30 redis CVE-1|0', true),
      entry('30 nginx CVE-2|1'),
      entry('29 redis CVE-10|2'),
    ]);
    isExpanded.set(true);
    state = TestBed.runInInjectionContext(() => new HomePivotState(entries, isExpanded, signal(D30)));
  });

  const values = (options: PivotOption[]) => options.map((x) => x.value);
  const offered = () => ({
    days: values(state.dayOptions()),
    images: values(state.imageOptions()),
    pairs: values(state.pairOptions()),
  });

  it('offers everything while nothing is selected', () => {
    expect(offered()).toEqual({
      days: [D30, D29],
      images: [NGINX, REDIS],
      pairs: ['CVE-1|0', 'CVE-10|2', 'CVE-2|1'],
    });
    expect(state.dayOptions().map((x) => x.note)).toEqual(['today', '1 day ago']);
  });

  it('offers in each select what agrees with the other two', () => {
    state.pickImage(NGINX);
    expect(offered()).toEqual({ days: [D30, D29], images: [NGINX, REDIS], pairs: ['CVE-1|0', 'CVE-2|1'] });

    state.pickDay(D29);
    expect(offered()).toEqual({ days: [D30, D29], images: [NGINX, REDIS], pairs: ['CVE-1|0'] });

    state.pickPair('CVE-1|0');
    expect(offered()).toEqual({ days: [D29], images: [NGINX], pairs: ['CVE-1|0'] });

    state.pickImage(null);
    expect(state.selection()).toEqual({ digest: null, pairKey: 'CVE-1|0', day: D29 });
  });

  it('is no selection once every side is cleared', () => {
    state.pickDay(D29);
    state.pickImage(NGINX);
    state.pickDay(null);
    expect(state.selection()).toEqual({ digest: NGINX, pairKey: null, day: null });
    state.pickImage(null);

    expect(state.selection()).toBeNull();
  });

  it('marks an image as exploited when any of its entries is', () => {
    entries.update((x) => [entry('28 redis CVE-3|0'), ...x]);

    expect(state.imageOptions().map((x) => [x.label, x.isKnownExploited])).toEqual([
      ['nginx', false],
      ['redis', true],
    ]);
  });

  it('lists the same vulnerability by severity, the worst first', () => {
    entries.set([entry('30 nginx CVE-1|3'), entry('30 nginx CVE-1|1')]);

    expect(values(state.pairOptions())).toEqual(['CVE-1|1', 'CVE-1|3']);
  });

  it('a click on a line selects it, and once more clears it but not the day', () => {
    state.pickDay(D30);
    expect(state.selectLine(REDIS, 'CVE-1|0')).toBe(true);
    expect(state.isSelected(REDIS, 'CVE-1|0')).toBe(true);
    expect(state.isSelected(REDIS, 'CVE-10|2')).toBe(false);
    expect(state.selectLine(NGINX, 'CVE-1|0')).toBe(true);
    expect(state.selection()).toEqual({ digest: NGINX, pairKey: 'CVE-1|0', day: D30 });

    expect(state.selectLine(NGINX, 'CVE-1|0')).toBe(false);
    expect(state.selection()).toEqual({ digest: null, pairKey: null, day: D30 });
  });

  it('a click on a day of the heatmap starts over with that day, and once more clears it', () => {
    state.pickImage(NGINX);
    state.pickHeatmapDay(D29);
    expect(state.selection()).toEqual({ digest: null, pairKey: null, day: D29 });
    expect(state.selectedDay()).toBe(D29);

    state.pickHeatmapDay(D30);
    expect(state.selectedDay()).toBe(D30);
    state.pickHeatmapDay(D30);
    expect(state.selection()).toBeNull();
  });

  it('the heatmap lets every day be clicked, whatever is selected', () => {
    state.pickPair('CVE-2|1');

    expect(state.heatmapDays()).toEqual([D29, D30]);
    expect(values(state.dayOptions())).toEqual([D30]);
  });

  it('forgets the selection when the widget is collapsed', () => {
    state.pickImage(NGINX);
    TestBed.tick();
    expect(state.selection()).not.toBeNull();

    isExpanded.set(false);
    TestBed.tick();
    expect(state.selection()).toBeNull();
  });
});

describe('the graph of a pivot', () => {
  const image = (name: string, pairs: string[], namespaceNames: string[] = []) => ({
    digest: name,
    name,
    rows: pairs.map((pairKey) => ({ pairKey })),
    namespaceNames,
  });
  const pair = (key: string, severityId: number, digests: string[], isKnownExploited = false) => ({
    key,
    vulnerabilityId: key,
    severityId,
    isKnownExploited,
    rows: digests.map((digest) => ({ digest })),
  });

  it('goes from the vulnerabilities to the images to the namespaces, each edge once', () => {
    const graph = buildPivotGraph(
      [image('nginx', ['CVE-1', 'CVE-1', 'CVE-2'], ['web', 'api']), image('redis', ['CVE-1'], ['web'])],
      [pair('CVE-1', 0, ['nginx', 'redis', 'nginx'], true), pair('CVE-2', 7, ['nginx'])],
      (digest) => digest === 'redis',
    );

    expect(graph.nodes.map((x) => [x.id, x.column, x.value, x.tag])).toEqual([
      ['p:CVE-1', 0, 2, ['C', 'exploited']],
      ['p:CVE-2', 0, 1, ['?']],
      // its 2 vulnerabilities and 2 namespaces
      ['i:nginx', 1, 4, null],
      ['i:redis', 1, 2, 'update'],
      ['n:web', 2, 2, undefined],
      ['n:api', 2, 1, undefined],
    ]);
    expect(graph.edges.map((x) => `${x.from} > ${x.to}`)).toEqual([
      'p:CVE-1 > i:nginx',
      'p:CVE-1 > i:redis',
      'p:CVE-2 > i:nginx',
      'i:nginx > n:web',
      'i:nginx > n:api',
      'i:redis > n:web',
    ]);
    expect([graph.hasNamespaces, graph.namespaceCount]).toEqual([true, 2]);
  });

  it('has the color of the severity, the one of unknown for the others', () => {
    const colors = buildPivotGraph([], [pair('a', 3, []), pair('b', 5, []), pair('c', -1, [])]).nodes.map(
      (x) => x.color,
    );

    expect(colors).toEqual([3, 4, 4].map((x) => `var(--tod-layered-graph-severity-${x})`));
  });

  it('has no layer of namespaces without them', () => {
    expect(buildPivotGraph([image('nginx', ['CVE-1'])], [])).toMatchObject({ hasNamespaces: false, namespaceCount: 0 });
    expect(pivotGraphColumns(false).map((x) => [x.label, x.width])).toEqual([
      ['Vulnerabilities', 194],
      ['Images', 260],
    ]);
  });

  it('grows with the namespaces, in a box of a fixed height', () => {
    expect(pivotGraphColumns(true).map((x) => x.width)).toEqual([233, 312, 180]);
    expect([pivotGraphNodeHeight(false), pivotGraphNodeHeight(true)]).toEqual([30, 36]);
    // 4 + 4 + 1 rows of 36, 3 + 3 gaps of 8, 2 gaps of 32, 22 at the bottom
    expect(pivotGraphHeight()).toBe(9 * 36 + 6 * 8 + 2 * 32 + 22);
  });
});

describe('groupByDay', () => {
  it('puts together the rows of a day that are next to each other', () => {
    const rows = [D30, D30, D29].map((day, id) => ({ day, id }));

    expect(groupByDay(rows).map((x) => [x.day, x.rows.map((r) => r.id)])).toEqual([
      [D30, [0, 1]],
      [D29, [2]],
    ]);
  });
});
