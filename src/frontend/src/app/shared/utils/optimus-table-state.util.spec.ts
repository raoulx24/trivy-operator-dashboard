import { beforeEach, describe, expect, it } from 'vitest';

import { OptimusTableStateUtil } from './optimus-table-state.util';

// what the table saves
const saved = () => ({
  first: 0,
  rows: 25,
  filters: {
    name: [
      { value: 'nginx', matchMode: 'contains', operator: 'and' },
      { value: 'x', matchMode: 'notContains', operator: 'and' },
    ],
    namespace: [{ value: ['default'], matchMode: 'in', operator: 'and' }],
    none: [],
  },
  multiSortMeta: [{ field: 'name', order: 1 }],
  columnWidths: '100,200',
  columnOrder: ['name', 'namespace'],
  selection: { uid: '1' },
  expandedRowKeys: { 1: true },
});

describe('OptimusTableStateUtil', () => {
  let state: ReturnType<typeof saved>;

  beforeEach(() => (state = saved()));

  it('empties the filters: one rule per column, a list for the multi select ones', () => {
    OptimusTableStateUtil.clearTableFilters(state);

    expect(state).toEqual({
      ...saved(),
      filters: {
        name: [{ value: '', matchMode: 'contains', operator: 'and' }],
        namespace: [{ value: [], matchMode: 'in', operator: 'and' }],
        none: [],
      },
    });
  });

  it('does nothing to a table saved without filters', () => {
    const empty = {};
    OptimusTableStateUtil.clearTableFilters(empty);

    expect(empty).toEqual({});
  });

  it.each([
    ['multiSortMeta', undefined, OptimusTableStateUtil.clearTableMultiSort],
    ['columnWidths', '', OptimusTableStateUtil.clearTableColumnWidths],
    ['columnOrder', undefined, OptimusTableStateUtil.clearTableColumnOrder],
    ['selection', undefined, OptimusTableStateUtil.clearTableSelection],
    ['expandedRowKeys', undefined, OptimusTableStateUtil.clearTableExpandedRows],
  ])('clears only %s', (field, value, clear) => {
    clear(state);

    expect(state).toEqual({ ...saved(), [field]: value });
  });

  it('adds no selection or expanded rows to a table that saves none', () => {
    const table = { rows: 25 };
    OptimusTableStateUtil.clearTableSelection(table);
    OptimusTableStateUtil.clearTableExpandedRows(table);

    expect(Object.keys(table)).toEqual(['rows']);
  });
});
