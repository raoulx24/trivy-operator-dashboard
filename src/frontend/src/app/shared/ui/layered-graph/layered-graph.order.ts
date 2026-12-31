import { LayeredGraphEdge, LayeredGraphNode } from './layered-graph.types';

// the graph without its drawing: its nodes and edges cleaned, the paths through the nodes, and the order of the nodes in
// the columns

// the rounds of the crossing reduction (one round: left to right, then right to left)
const SWEEPS = 4;

// a node of a column as it is placed, or the "+n more" node of the column
export interface Item {
  id: string;
  column: number;
  // the ids of the nodes: one for a node, the hidden ones for a "+n more" node
  members: string[];
  more: boolean;
}

export interface LayeredGraph {
  // by id
  nodes: Map<string, LayeredGraphNode>;
  // from, to
  edges: [string, string][];
  // the nodes each node leads to, and the ones that lead to it
  out: Map<string, string[]>;
  into: Map<string, string[]>;
}

// an edge between two items, with the edges of the input it stands for
export interface MergedEdge {
  from: Item;
  to: Item;
  underlying: [string, string][];
}

// the input, cleaned: the nodes with a known column (the first of an id wins), the edges between two known nodes, from a
// column to one further right (once each)
export function buildGraph(
  nodeList: LayeredGraphNode[],
  edgeList: LayeredGraphEdge[],
  columnCount: number,
): LayeredGraph {
  const nodes = new Map<string, LayeredGraphNode>();
  for (const node of nodeList) {
    if (node.column >= 0 && node.column < columnCount && !nodes.has(node.id)) nodes.set(node.id, node);
  }

  const out = new Map<string, string[]>();
  const into = new Map<string, string[]>();
  const seen = new Set<string>();
  const edges: [string, string][] = [];
  for (const edge of edgeList) {
    const from = nodes.get(edge.from);
    const to = nodes.get(edge.to);
    const key = `${edge.from}\u0000${edge.to}`;
    if (!from || !to || from.column >= to.column || seen.has(key)) continue;

    seen.add(key);
    edges.push([edge.from, edge.to]);
    out.set(edge.from, [...(out.get(edge.from) ?? []), edge.to]);
    into.set(edge.to, [...(into.get(edge.to) ?? []), edge.from]);
  }

  return { nodes, edges, out, into };
}

// the nodes of each column that stay after the cap (and the "+n more" node), in the order of the input; caps: one for all
// the columns, or one for each
export function capColumns(
  nodes: LayeredGraphNode[],
  columnCount: number,
  caps: number | (number | null)[] | null,
): Item[][] {
  return Array.from({ length: columnCount }, (_, column) => {
    const own = nodes.filter((n) => n.column === column);
    const raw = Array.isArray(caps) ? caps[column] : caps;
    const cap = raw === null || raw === undefined || Number.isNaN(raw) ? null : Math.max(0, Math.floor(raw));
    const asItem = (n: LayeredGraphNode): Item => ({ id: n.id, column, members: [n.id], more: false });

    if (cap === null || own.length <= cap + 1) return own.map(asItem);

    // the heaviest stay (the order of the input breaks a tie)
    const keep = new Set(
      own
        .map((n, index) => ({ n, index }))
        .sort((a, b) => (b.n.weight ?? 0) - (a.n.weight ?? 0) || a.index - b.index)
        .slice(0, cap)
        .map((entry) => entry.n.id),
    );
    const hidden = own.filter((n) => !keep.has(n.id)).map((n) => n.id);

    return [
      ...own.filter((n) => keep.has(n.id)).map(asItem),
      { id: `\u0000more-${column}`, column, members: hidden, more: true },
    ];
  });
}

// the nodes on a path through the selected ones (through all of them): everything that leads to a selected node, and
// everything it leads to, for each of them; null when nothing is selected
export function nodesOnPath(graph: LayeredGraph, selected: string[]): Set<string> | null {
  if (selected.length === 0) return null;

  const [first, ...others] = selected.map((id) => reach(graph, id));

  return new Set([...first].filter((id) => others.every((set) => set.has(id))));
}

// the node and everything that leads to it or that it leads to (through any number of columns)
export function reach(graph: LayeredGraph, start: string): Set<string> {
  const { out, into } = graph;
  const result = new Set<string>([start]);
  for (const next of [out, into]) {
    const queue = [start];
    for (let id = queue.shift(); id !== undefined; id = queue.shift()) {
      for (const other of next.get(id) ?? []) {
        if (!result.has(other)) {
          result.add(other);
          queue.push(other);
        }
      }
    }
  }

  return result;
}

// the selection after a click on a node (multi select); null when the click is ignored. The selected nodes are always
// on one path (each leads to the next, in any of the columns after it, not only the one right after)
export function nextSelection(graph: LayeredGraph, current: string[], id: string): string[] | null {
  const { nodes } = graph;
  const columnOf = (other: string): number => nodes.get(other)!.column;

  // the nodes stay on one path, so removing one leaves a valid selection
  if (current.includes(id)) return current.filter((other) => other !== id);
  if (current.length === 0) return [id];

  const rest = current.filter((other) => columnOf(other) !== columnOf(id));
  const occupied = rest.length < current.length;
  const linked = reach(graph, id);
  if (!occupied && !rest.every((other) => linked.has(other))) return null;

  // what stays is what is on a path with the clicked node
  return [id, ...rest.filter((other) => linked.has(other))];
}

// the selected node whose column stays still, while the others line up with it: the one in the column where the selection
// began (previousColumn), for as long as that column has one. The order of the selection does not tell it, as the owners
// can give it back in another one. Otherwise the last one of the selection (the oldest, see nextSelection)
export function anchorOf(graph: LayeredGraph, selected: string[], previousColumn: number | null): string | null {
  return selected.find((id) => graph.nodes.get(id)?.column === previousColumn) ?? selected.at(-1) ?? null;
}

// where the middle block of a layer goes, so that it is centered on a line but the layer stays in the graph: the start of
// the block (px), and how many of the places of the other nodes are before it (the rest are after). A place is a row of a
// column (or a node across, in rows), `size` is a place with its gap. The others are split in two halves, unless one side
// has no room. A layer that does not fit anyway (its blocks can take a place more than the layer) sticks out at the end.
export function placeMiddleBlock(
  line: number,
  middlePlaces: number,
  otherPlaces: number,
  size: number,
  gap: number,
  crossSize: number,
): { start: number; before: number } {
  // a place that is short only by the rounding of the px counts
  const whole = (value: number): number => Math.max(0, Math.floor(value + 1e-6));
  const length = middlePlaces * size - gap;
  const half = Math.ceil(otherPlaces / 2);

  const start = Math.max(0, Math.min(line - length / 2, crossSize - length));
  const roomBefore = whole(start / size);
  const roomAfter = whole((crossSize - start - length) / size);
  if (roomBefore + roomAfter >= otherPlaces) {
    return { start, before: Math.max(Math.min(half, roomBefore), otherPlaces - roomAfter) };
  }

  // too tight for that: the places of the full layer, so that none is lost to the two rests
  const capacity = whole((crossSize + gap) / size);
  const free = Math.max(0, capacity - middlePlaces);
  const origin = Math.max(0, (crossSize - (capacity * size - gap)) / 2);
  const index = Math.max(0, Math.min(Math.round((start - origin) / size), free));

  return { start: origin + index * size, before: Math.min(otherPlaces, index) };
}

// the edges between the items, by key (the ones that end in a hidden node are merged into the "+n more" node)
export function mergeEdges(columnItems: Item[][], edges: [string, string][]): Map<string, MergedEdge> {
  const itemOf = new Map<string, Item>();
  for (const column of columnItems) for (const item of column) for (const id of item.members) itemOf.set(id, item);

  const merged = new Map<string, MergedEdge>();
  for (const [from, to] of edges) {
    const a = itemOf.get(from);
    const b = itemOf.get(to);
    if (!a || !b) continue;

    const key = `${a.id}\u0000${b.id}`;
    const entry = merged.get(key) ?? { from: a, to: b, underlying: [] };
    entry.underlying.push([from, to]);
    merged.set(key, entry);
  }

  return merged;
}

// the barycenter method: each node goes where the mean height of its neighbors is, a column at a time, left to right
// and back; the "+n more" node stays last in its column
export function reduceCrossings(
  orders: Item[][],
  edges: { from: Item; to: Item }[],
  subs: number[],
  step: number,
  maxRows: number,
): void {
  const left = new Map<string, string[]>();
  const right = new Map<string, string[]>();
  for (const { from, to } of edges) {
    left.set(to.id, [...(left.get(to.id) ?? []), from.id]);
    right.set(from.id, [...(right.get(from.id) ?? []), to.id]);
  }

  // the height of the top of each node, as drawn (the same offset for all, so it compares)
  const height = new Map<string, number>();
  const measure = (column: number): void => {
    const rows = Math.ceil(orders[column].length / subs[column]);
    orders[column].forEach((item, index) => {
      height.set(item.id, ((maxRows - rows) * step) / 2 + Math.floor(index / subs[column]) * step);
    });
  };
  orders.forEach((_, column) => measure(column));

  const sort = (column: number, neighbors: Map<string, string[]>): void => {
    const keyOf = (item: Item): number => {
      const around = (neighbors.get(item.id) ?? []).map((id) => height.get(id)!);

      return around.length === 0 ? height.get(item.id)! : around.reduce((a, b) => a + b, 0) / around.length;
    };
    const keys = new Map(orders[column].map((item) => [item.id, keyOf(item)]));
    const index = new Map(orders[column].map((item, i) => [item.id, i]));

    orders[column] = orders[column].sort(
      (a, b) =>
        Number(a.more) - Number(b.more) || keys.get(a.id)! - keys.get(b.id)! || index.get(a.id)! - index.get(b.id)!,
    );
    measure(column);
  };

  for (let round = 0; round < SWEEPS; round++) {
    for (let column = 1; column < orders.length; column++) sort(column, left);
    for (let column = orders.length - 2; column >= 0; column--) sort(column, right);
  }
}
