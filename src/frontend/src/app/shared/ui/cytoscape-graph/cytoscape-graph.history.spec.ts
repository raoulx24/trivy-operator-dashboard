import cytoscape, { Core, NodeSingular } from 'cytoscape';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { GraphDeleteHistory } from './cytoscape-graph.delete-history';
import { buildElements } from './cytoscape-graph.elements';
import { GraphNavigation } from './cytoscape-graph.navigation';
import { NodeDataDto } from './cytoscape-graph.types';

// app -> web -> lib, app -> db -> (driver, lib); 'web' and 'db' are in a group
const NODES: NodeDataDto[] = [
  { id: 'app', name: 'app', dependsOn: ['web', 'db'], isMain: true },
  { id: 'web', name: 'web', dependsOn: ['lib'], groupName: 'group' },
  { id: 'db', name: 'db', dependsOn: ['driver', 'lib'], groupName: 'group' },
  { id: 'driver', name: 'driver' },
  { id: 'lib', name: 'lib' },
];

describe('GraphDeleteHistory', () => {
  let cy: Core;
  let history: GraphDeleteHistory;
  const onDeleted = vi.fn();
  const onUndeleted = vi.fn();

  beforeEach(() => {
    vi.useFakeTimers();
    onDeleted.mockClear();
    onUndeleted.mockClear();
    cy = cytoscape({ headless: true, elements: buildElements(NODES) });
    history = new GraphDeleteHistory(cy, {
      getSelectedNodes: () => cy.nodes(':selected').toArray() as NodeSingular[],
      getNodeDataDtos: () => NODES,
      onDeleted,
      onUndeleted,
    });
  });

  afterEach(() => {
    cy.destroy();
    vi.useRealTimers();
  });

  const remove = (id: string, withChildren = false) => {
    cy.nodes().unselect();
    cy.getElementById(id).select();
    history.deleteNodes(withChildren);
  };
  const shown = () =>
    cy
      .nodes()
      .filter((x) => !x.hasClass('deleted'))
      .map((x) => x.id())
      .sort();
  const shownEdges = () => cy.edges().filter((x) => !x.hasClass('deleted')).length;
  const all = ['app', 'db', 'driver', 'group', 'lib', 'web'];
  const selected = () => cy.nodes(':selected').map((x) => x.id());

  it('hides a node, and what only it kept in the graph', () => {
    remove('db');

    // the group has one node left: it goes too, and its node stays
    expect(shown()).toEqual(['app', 'lib', 'web']);
    expect(shownEdges()).toBe(2);
    expect(cy.getElementById('web').parent().length).toBe(0);
    expect(onDeleted.mock.calls[0][0].sort()).toEqual(['db', 'driver', 'group']);
    expect(selected()).toEqual([]);
  });

  it('hides a node with its children, also the ones others depend on', () => {
    remove('db', true);

    expect(shown()).toEqual(['app', 'web']);
  });

  it('hides also what led only to the nodes hidden', () => {
    cy.getElementById('web').select();
    cy.getElementById('db').select();
    history.deleteNodes(false);

    expect(shown()).toEqual([]);
  });

  it('brings back what a step hid, in its group, and selects its node', () => {
    remove('db', true);
    history.undo();
    vi.runAllTimers();

    expect(shown()).toEqual(all);
    expect(shownEdges()).toBe(5);
    expect(['web', 'db'].map((id) => cy.getElementById(id).parent().first().id())).toEqual(['group', 'group']);
    expect(selected()).toEqual(['db']);
    expect(onUndeleted).toHaveBeenCalledTimes(1);
  });

  it('keeps hidden the edges to a node that is still hidden', () => {
    remove('driver');
    remove('db');
    history.undo();

    expect(shown()).toEqual(['app', 'db', 'group', 'lib', 'web']);
    expect(shownEdges()).toBe(4);
  });

  it('redoes a step the way it was done', () => {
    remove('driver');
    remove('db', true);
    history.undo();
    history.undo();
    vi.runAllTimers();
    expect(shown()).toEqual(all);

    history.redo();
    expect(shown()).toEqual(all.filter((x) => x !== 'driver'));
    history.redo();
    expect(shown()).toEqual(['app', 'web']);
    expect(history.entries).toHaveLength(2);
    // nothing more to redo
    history.redo();
    expect(history.currentIndex).toBe(1);
  });

  it('forgets the steps undone once another is made', () => {
    remove('driver');
    history.undo();
    vi.runAllTimers();
    remove('lib');

    expect(history.entries.map((x) => x.mainNodeIds)).toEqual([['lib']]);
    history.redo();
    expect(shown()).toEqual(all.filter((x) => x !== 'lib'));
  });

  it('shows everything again, and starts over', () => {
    remove('driver');
    remove('web');
    history.showAll();

    expect(shown()).toEqual(all);
    expect([history.entries, history.currentIndex]).toEqual([[], -1]);
    history.undo();
    history.redo();
    history.showAll();
    expect(shown()).toEqual(all);
  });
});

describe('buildElements', () => {
  it('draws a group only for two nodes or more', () => {
    const groups = (nodes: NodeDataDto[]) =>
      buildElements(nodes)
        .filter((x) => x.classes === 'parentNode')
        .map((x) => x.data.id);

    expect(groups(NODES)).toEqual(['group']);
    expect(groups(NODES.slice(0, 2))).toEqual([]);
  });

  it('marks the leaves, and the severity of a node', () => {
    const classes = buildElements([
      { id: 'a', dependsOn: ['b'], severity: 0 },
      { id: 'b', dependsOn: [] },
    ]).map((x) => String(x.classes));

    expect(classes[0]).toMatch(/nodeBranch \S+0$/);
    expect(classes[2]).toMatch(/nodeLeaf$/);
  });
});

describe('GraphNavigation', () => {
  const onNavigate = vi.fn();
  let navigation: GraphNavigation;

  beforeEach(() => {
    onNavigate.mockClear();
    navigation = new GraphNavigation({
      getNodeName: (id) => (id === 'gone' ? undefined : `name of ${id}`),
      onNavigate,
    });
    navigation.init('root');
  });

  const path = () => navigation.navItems.map((x) => x.id);
  const click = (id: string) => navigation.onItemClick({ originalEvent: new Event('click'), item: { id } });

  it('adds each dive to the path, and goes back on it to a node already there', () => {
    ['a', 'b', 'c'].forEach((x) => navigation.update(x));
    expect(path()).toEqual(['a', 'b', 'c']);
    expect(navigation.navItems.map((x) => [x.label, x.class])).toEqual([
      ['name of a', 'breadcrumb-pointer'],
      ['name of b', 'breadcrumb-pointer'],
      ['name of c', 'breadcrumb-size'],
    ]);

    navigation.update('b');
    expect(path()).toEqual(['a', 'b']);
    expect(navigation.navItems[1].class).toBe('breadcrumb-size');
    navigation.update('root');
    expect(path()).toEqual([]);
  });

  it('adds nothing for a node it cannot name', () => {
    navigation.update('gone');

    expect(path()).toEqual([]);
  });

  it('navigates to the item clicked, unless it is where it is', () => {
    click('root');
    navigation.update('a');
    click('a');
    expect(onNavigate).not.toHaveBeenCalled();

    click('root');
    navigation.update('b');
    click('a');
    expect(onNavigate.mock.calls).toEqual([['root'], ['a']]);
  });

  it('has no home once cleared', () => {
    navigation.update('a');
    navigation.clear();

    expect([navigation.navHome, path()]).toEqual([undefined, []]);
  });
});
