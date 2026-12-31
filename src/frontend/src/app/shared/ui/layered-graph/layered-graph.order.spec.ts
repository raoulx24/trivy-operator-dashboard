import { describe, expect, it } from 'vitest';

import {
  Item,
  anchorOf,
  buildGraph,
  capColumns,
  mergeEdges,
  nextSelection,
  nodesOnPath,
  placeMiddleBlock,
  reach,
  reduceCrossings,
} from './layered-graph.order';
import { LayeredGraphNode } from './layered-graph.types';

const node = (id: string, column: number, weight?: number): LayeredGraphNode => ({ id, column, label: id, weight });
// 'a>b' is an edge
const edges = (...texts: string[]) => texts.map((x) => ({ from: x.split('>')[0], to: x.split('>')[1] }));

// cve1 -> nginx -> web, api; cve2 -> nginx, redis; redis -> web; cve3 -> batch (over a column)
const GRAPH = buildGraph(
  [
    node('cve1', 0),
    node('cve2', 0),
    node('cve3', 0),
    node('nginx', 1),
    node('redis', 1),
    node('web', 2),
    node('api', 2),
    node('batch', 2),
  ],
  edges('cve1>nginx', 'nginx>web', 'nginx>api', 'cve2>nginx', 'cve2>redis', 'redis>web', 'cve3>batch'),
  3,
);

describe('buildGraph', () => {
  it('leaves out the nodes without a known column, and the first of an id wins', () => {
    const { nodes } = buildGraph([node('a', 0), node('a', 1), node('b', 2), node('c', -1), node('d', 1)], [], 2);

    expect([...nodes.values()].map((x) => [x.id, x.column])).toEqual([
      ['a', 0],
      ['d', 1],
    ]);
  });

  it('keeps each edge once, only between known nodes and to the right', () => {
    const graph = buildGraph(
      [node('a', 0), node('b', 1), node('c', 1), node('d', 2)],
      edges('a>b', 'a>b', 'b>a', 'b>c', 'a>x', 'x>d', 'a>d'),
      3,
    );

    expect(graph.edges).toEqual([
      ['a', 'b'],
      ['a', 'd'],
    ]);
    expect([...graph.out]).toEqual([['a', ['b', 'd']]]);
    expect([...graph.into]).toEqual([
      ['b', ['a']],
      ['d', ['a']],
    ]);
  });
});

describe('capColumns', () => {
  const nodes = [node('a', 0, 1), node('b', 0, 5), node('x', 1), node('c', 0, 3), node('d', 0, 5)];
  const ids = (caps: number | (number | null)[] | null) =>
    capColumns(nodes, 2, caps).map((column) => column.map((x) => (x.more ? `+${x.members.join()}` : x.id)));

  it('keeps all the nodes without a cap', () => {
    expect(ids(null)).toEqual([['a', 'b', 'c', 'd'], ['x']]);
    expect(ids(NaN)).toEqual(ids(null));
  });

  it('keeps the heaviest, in the order they came in, and one node for the others', () => {
    expect(ids(2)).toEqual([['b', 'd', '+a,c'], ['x']]);
    // as heavy: the first
    expect(ids(1)).toEqual([['b', '+a,c,d'], ['x']]);
    expect(ids(0)[0]).toEqual(['+a,b,c,d']);
  });

  it('does not put a single node behind "+1 more", as it takes the same place', () => {
    expect(ids(3)[0]).toEqual(['a', 'b', 'c', 'd']);
  });

  it('can have a cap for each column', () => {
    const items = capColumns([...nodes, node('y', 1), node('z', 1)], 2, [null, 1]);
    expect(items.map((column) => column.map((x) => x.members.join()))).toEqual([
      ['a', 'b', 'c', 'd'],
      ['x', 'y,z'],
    ]);
    // a column without its own cap keeps all its nodes
    expect(ids([2.9])[0]).toEqual(['b', 'd', '+a,c']);
  });
});

describe('the paths', () => {
  const sorted = (ids: Set<string> | null) => ids && [...ids].sort();

  it('go through any number of columns, both ways, but not back', () => {
    expect(sorted(reach(GRAPH, 'nginx'))).toEqual(['api', 'cve1', 'cve2', 'nginx', 'web']);
    // not redis: it leads to web too, but not through cve1
    expect(sorted(reach(GRAPH, 'cve1'))).toEqual(['api', 'cve1', 'nginx', 'web']);
    expect(sorted(reach(GRAPH, 'batch'))).toEqual(['batch', 'cve3']);
  });

  it('are the ones through all the selected nodes', () => {
    expect(nodesOnPath(GRAPH, [])).toBeNull();
    expect(sorted(nodesOnPath(GRAPH, ['web']))).toEqual(['cve1', 'cve2', 'nginx', 'redis', 'web']);
    expect(sorted(nodesOnPath(GRAPH, ['web', 'cve1']))).toEqual(['cve1', 'nginx', 'web']);
    expect(sorted(nodesOnPath(GRAPH, ['cve3', 'web']))).toEqual([]);
  });
});

describe('nextSelection', () => {
  it('selects the first node, and removes a selected one', () => {
    expect(nextSelection(GRAPH, [], 'web')).toEqual(['web']);
    expect(nextSelection(GRAPH, ['web', 'nginx'], 'web')).toEqual(['nginx']);
  });

  it('adds a node of another column that is on a path with all of them', () => {
    expect(nextSelection(GRAPH, ['cve2'], 'web')).toEqual(['web', 'cve2']);
    expect(nextSelection(GRAPH, ['cve2', 'web'], 'redis')).toEqual(['redis', 'cve2', 'web']);
  });

  it('ignores a node that is not', () => {
    expect(nextSelection(GRAPH, ['cve1'], 'redis')).toBeNull();
    expect(nextSelection(GRAPH, ['cve2', 'api'], 'redis')).toBeNull();
  });

  it('replaces the node of the same column, with the ones that no longer go with it', () => {
    expect(nextSelection(GRAPH, ['cve1', 'web'], 'cve2')).toEqual(['cve2', 'web']);
    expect(nextSelection(GRAPH, ['nginx', 'api', 'cve2'], 'redis')).toEqual(['redis', 'cve2']);
    expect(nextSelection(GRAPH, ['cve1'], 'cve3')).toEqual(['cve3']);
  });
});

describe('anchorOf', () => {
  it('is the oldest selected node, and none without a selection', () => {
    expect(anchorOf(GRAPH, [], null)).toBeNull();
    expect(anchorOf(GRAPH, ['web', 'cve2'], null)).toBe('cve2');
  });

  it('stays in the column where the selection began, in any order of the selection', () => {
    expect(anchorOf(GRAPH, ['web', 'cve1'], 0)).toBe('cve1');
    expect(anchorOf(GRAPH, ['cve2', 'web'], 0)).toBe('cve2');
  });

  it('moves when that column has no selected node left', () => {
    expect(anchorOf(GRAPH, ['web', 'nginx'], 0)).toBe('nginx');
  });
});

// places of 40 (30 and a gap of 10); a graph of 10 places is 390 high
describe('placeMiddleBlock', () => {
  const place = (line: number, middle: number, others: number, crossSize = 390) =>
    placeMiddleBlock(line, middle, others, 40, 10, crossSize);

  it('centers the block on the line, with half of the others on each side', () => {
    expect(place(215, 1, 4)).toEqual({ start: 200, before: 2 });
    expect(place(195, 2, 3)).toEqual({ start: 160, before: 2 });
  });

  it('stops at the ends of the graph, and puts the others where there is room', () => {
    expect(place(15, 3, 4)).toEqual({ start: 0, before: 0 });
    expect(place(375, 3, 4)).toEqual({ start: 280, before: 4 });
    expect(place(55, 1, 4)).toEqual({ start: 40, before: 1 });
  });

  it('keeps a full layer in the graph, wherever the line is', () => {
    for (let middle = 1; middle <= 10; middle++) {
      for (let line = 15; line <= 375; line += 10) {
        const { start, before } = place(line, middle, 10 - middle);
        expect(start - before * 40).toBeGreaterThanOrEqual(0);
        expect(start + 10 * 40 - before * 40 - 10).toBeLessThanOrEqual(390);
      }
    }
  });

  it('sticks out only at the end when the blocks take a place more than there is', () => {
    const { start, before } = place(215, 1, 10);
    expect(start - before * 40).toBeGreaterThanOrEqual(0);
  });
});

it('mergeEdges: the edges of the hidden nodes are one, to the "+n more" node', () => {
  const { nodes, edges: all } = buildGraph(
    [node('a', 0), node('b', 1, 9), node('c', 1), node('d', 1)],
    edges('a>b', 'a>c', 'a>d'),
    2,
  );
  const columns = capColumns([...nodes.values()], 2, 1);
  const merged = [...mergeEdges(columns, [...all, ['a', 'unknown']]).values()];

  expect(merged.map((x) => [x.from.id, x.to.more, x.underlying])).toEqual([
    ['a', false, [['a', 'b']]],
    [
      'a',
      true,
      [
        ['a', 'c'],
        ['a', 'd'],
      ],
    ],
  ]);
});

describe('reduceCrossings', () => {
  const order = (columns: string[][], links: string[], subs = columns.map(() => 1)) => {
    const items = columns.map((ids, column) =>
      ids.map((id): Item => ({ id, column, members: [id], more: id.startsWith('+') })),
    );
    const byId = new Map(items.flat().map((x) => [x.id, x]));
    const rows = Math.max(...columns.map((x, i) => Math.ceil(x.length / subs[i])));
    reduceCrossings(
      items,
      edges(...links).map(({ from, to }) => ({ from: byId.get(from)!, to: byId.get(to)! })),
      subs,
      10,
      rows,
    );
    return items.map((column) => column.map((x) => x.id).join(' '));
  };

  it('puts the nodes beside the ones they are linked to', () => {
    expect(
      order(
        [
          ['a', 'b'],
          ['x', 'y'],
        ],
        ['a>y', 'b>x'],
      ),
    ).toEqual(['a b', 'y x']);
    expect(
      order(
        [
          ['a', 'b', 'c'],
          ['x', 'y', 'z'],
          ['1', '2', '3'],
        ],
        ['a>z', 'c>x', 'b>y', 'z>3', 'x>1', 'y>2'],
      ),
    ).toEqual(['a b c', 'z y x', '3 2 1']);
  });

  it('orders also the first column, by the ones after it', () => {
    expect(
      order(
        [
          ['a', 'b', 'c'],
          ['x', 'y'],
        ],
        ['a>x', 'c>x', 'b>y'],
      ),
    ).toEqual(['a c b', 'x y']);
  });

  it('changes nothing where nothing crosses', () => {
    expect(
      order(
        [
          ['a', 'b'],
          ['x', 'y', 'z'],
        ],
        ['a>x', 'a>y', 'b>z'],
      ),
    ).toEqual(['a b', 'x y z']);
    expect(
      order(
        [
          ['a', 'b'],
          ['x', 'y'],
        ],
        [],
      ),
    ).toEqual(['a b', 'x y']);
  });

  it('keeps the "+n more" node last', () => {
    expect(
      order(
        [
          ['a', 'b'],
          ['x', 'y', '+more'],
        ],
        ['a>+more', 'b>x'],
      )[1].endsWith('+more'),
    ).toBe(true);
  });

  it('counts the places as they are drawn: the columns are centered', () => {
    // y goes to the height of a, over x, which is lower as its column is shorter
    expect(
      order(
        [
          ['a', 'b', 'c'],
          ['x', 'y'],
        ],
        ['a>y'],
      )[1],
    ).toBe('y x');
  });

  it('fills the sub-columns row by row', () => {
    expect(
      order(
        [
          ['a', 'b'],
          ['1', '2', '3', '4'],
        ],
        ['a>3', 'a>4', 'b>1', 'b>2'],
        [1, 2],
      ),
    ).toEqual(['a b', '3 4 1 2']);
    // 1 and 2 are in the same row, at the same height: what is linked to them stays as it is
    expect(
      order(
        [
          ['a', 'b', 'c'],
          ['1', '2'],
        ],
        ['a>1', 'c>1', 'b>2'],
        [1, 2],
      ),
    ).toEqual(['a b c', '1 2']);
  });
});
