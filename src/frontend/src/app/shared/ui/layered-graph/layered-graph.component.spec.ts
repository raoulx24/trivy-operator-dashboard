import { TestBed } from '@angular/core/testing';
import { describe, expect, it } from 'vitest';

import { LayeredGraphComponent } from './layered-graph.component';
import { LayeredGraphNodeView } from './layered-graph.types';

// 12 images; each has 3 packages of its own (of 36), and each package a namespace (of 4)
const IMAGES = Array.from({ length: 12 }, (_, i) => `i${i}`);
const PACKAGES = Array.from({ length: 36 }, (_, i) => `p${i}`);
const NAMESPACES = ['n0', 'n1', 'n2', 'n3'];
const NODES = [IMAGES, PACKAGES, NAMESPACES].flatMap((ids, column) => ids.map((id) => ({ id, column, label: id })));
const EDGES = PACKAGES.flatMap((id, i) => [
  { from: `i${Math.floor(i / 3)}`, to: id },
  { from: id, to: `n${i % 4}` },
]);

describe.each(['columns', 'rows'] as const)('the places of the nodes with a selection (%s)', (orientation) => {
  // the graph is not rendered: the places are computed from the inputs
  function setup(subColumns = 1) {
    const { componentRef, componentInstance } = TestBed.createComponent(LayeredGraphComponent);
    const inputs = {
      columns: ['Images', 'Packages', 'Namespaces'].map((label) => ({ label, width: 60, subColumns })),
      nodes: NODES,
      edges: EDGES,
      multiSelect: true,
      orientation,
    };
    Object.entries(inputs).forEach(([name, value]) => componentRef.setInput(name, value));
    const views = () => (componentInstance as unknown as { nodeViews: () => LayeredGraphNodeView[] }).nodeViews();
    const across = (view: LayeredGraphNodeView) => (orientation === 'rows' ? view.x : view.y);

    return {
      // the place of each node of a column, by id
      places: (column: number, ...selected: string[]) => {
        componentRef.setInput('selectedNodes', selected);

        return Object.fromEntries(
          views()
            .filter((view) => view.column === column)
            .map((view) => [view.id, across(view)]),
        );
      },
    };
  }

  it('do not change in the column that is browsed', () => {
    const graph = setup();
    const before = graph.places(1);

    for (const id of PACKAGES) expect(graph.places(1, id)).toEqual(before);
  });

  it('do not change in a second column that is browsed, among the nodes linked to the first', () => {
    const graph = setup();
    const before = graph.places(1, 'i5');

    // in any order of the selection: some owners give it back in their own
    for (const id of ['p15', 'p16', 'p17']) {
      expect(graph.places(1, id, 'i5')).toEqual(before);
      expect(graph.places(1, 'i5', id)).toEqual(before);
    }
  });

  it('do not change in the first column when its node is replaced while a second one is selected', () => {
    const graph = setup();
    const before = graph.places(0);

    // n0 is linked to all of these
    expect(graph.places(0, 'i0')).toEqual(before);
    expect(graph.places(0, 'n0', 'i0')).toEqual(before);
    expect(graph.places(0, 'i4', 'n0')).toEqual(before);
    expect(graph.places(0, 'i8', 'n0')).toEqual(before);
  });

  it('bring the linked nodes in line with the selected one', () => {
    const graph = setup();
    const line = graph.places(0, 'i5')['i5'];
    const packages = graph.places(1, 'i5');
    const linked = ['p15', 'p16', 'p17'].map((id) => packages[id]).sort((a, b) => a - b);

    expect(Math.abs(linked[1] - line)).toBeLessThanOrEqual(orientation === 'rows' ? 35 : 20);
    expect(linked[2] - linked[0]).toBe(orientation === 'rows' ? 140 : 80);
  });

  it.each([1, 2])('never put two nodes in one place (%i sub-columns)', (subColumns) => {
    const graph = setup(subColumns);
    for (const id of [...IMAGES, ...PACKAGES, ...NAMESPACES]) {
      for (const column of [0, 1, 2]) {
        const counts = new Map<number, number>();
        for (const place of Object.values(graph.places(column, id))) counts.set(place, (counts.get(place) ?? 0) + 1);
        expect(Math.max(...counts.values())).toBeLessThanOrEqual(subColumns);
      }
    }
  });
});
