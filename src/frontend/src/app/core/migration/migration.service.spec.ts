import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';

import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { LOG_SINKS } from '../logging/log-sink';
import { PersistenceService } from '../persistence/persistence.service';
import { MigrationService, MigrationStep } from './migration.service';

const KEY = `${PersistenceService.trivyTableKeyPrefix}T`;

describe('MigrationService', () => {
  let service: MigrationService;
  let persistence: PersistenceService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: PersistenceService, useClass: InMemoryPersistenceService },
        { provide: LOG_SINKS, useValue: { write: () => undefined }, multi: true },
      ],
    });
    service = TestBed.inject(MigrationService);
    persistence = TestBed.inject(PersistenceService);
  });

  // applies one step to the table T, and gives its state after
  const migrate = (state: object | null, step: Omit<MigrationStep, 'version'>) => {
    if (state) persistence.setObject(KEY, state);
    service.applyTableMigrations('1.0', '2.0', [{ table: 'T', ...step, version: '2.0' }]);
    return persistence.getObject(KEY);
  };

  describe('which steps are applied', () => {
    const isApplied = (from: string, to: string, version: string) => {
      persistence.setString('x', 'y');
      service.applyTableMigrations(from, to, [{ version, action: 'deleteStorageKey', key: 'x' }]);
      return persistence.getString('x') === null;
    };

    it.each([
      ['1.9', '2.0', '2.0', true],
      ['1.9.3', '2.0.1', '2.0', true],
      ['1.0', '2.0', '1.4', true],
      // done at an earlier start
      ['2.0', '2.0', '2.0', false],
      ['2.0', '2.1', '2.0', false],
      // of a later version
      ['1.9', '1.10', '2.0', false],
    ])('from %s to %s, a step of %s: %s', (from, to, version, expected) => {
      expect(isApplied(from, to, version)).toBe(expected);
    });
  });

  describe('deletes', () => {
    beforeEach(() => ['trivyTable.T', 'trivyTable.U', 'splitter.T'].forEach((key) => persistence.setString(key, '{}')));
    const left = () => persistence.keysWithPrefix('').sort();

    it('all the tables, and nothing else', () => {
      migrate(null, { action: 'deleteAllTableDefinitions' });
      expect(left()).toEqual(['splitter.T']);
    });

    it('one table', () => {
      migrate(null, { action: 'deleteTableDefinition' });
      expect(left()).toEqual(['splitter.T', 'trivyTable.U']);
    });

    it('a storage key that is not a table', () => {
      migrate(null, { action: 'deleteStorageKey', key: 'splitter.T' });
      expect(left()).toEqual(['trivyTable.T', 'trivyTable.U']);
    });
  });

  describe('deleteTableField', () => {
    const step = { action: 'deleteTableField', oldFieldName: 'b' } as const;

    it('removes the column, its width, its filter and its sort', () => {
      const state = {
        columnOrder: ['a', 'b', 'c'],
        columnWidths: '10,20,30',
        filters: { a: [{ value: 1 }], b: [{ value: 2 }] },
        sortField: 'b',
        sortOrder: 1,
        multiSortMeta: [
          { field: 'b', order: 1 },
          { field: 'c', order: -1 },
        ],
      };

      expect(migrate(state, step)).toEqual({
        columnOrder: ['a', 'c'],
        columnWidths: '10,30',
        filters: { a: [{ value: 1 }] },
        multiSortMeta: [{ field: 'c', order: -1 }],
      });
    });

    // the expander has a width, but it is not in the order of the columns
    it('removes the right width when the table has an expander', () => {
      expect(migrate({ columnOrder: ['a', 'b', 'c'], columnWidths: '5,10,20,30' }, step)).toMatchObject({
        columnWidths: '5,10,30',
      });
    });

    it('leaves a table without the column as it is', () => {
      const state = { columnOrder: ['a', 'c'], columnWidths: '10,30' };
      expect(migrate(state, step)).toEqual(state);
    });
  });

  describe('addTableField', () => {
    const step = { action: 'addTableField', newFieldName: 'new', width: 99 } as const;
    const state = { columnOrder: ['a', 'b'], columnWidths: '10,20' };

    it.each([
      ['at the end', {}, ['a', 'b', 'new'], '10,20,99'],
      ['after the left anchor', { anchorLeft: 'a' }, ['a', 'new', 'b'], '10,99,20'],
      ['before the right anchor', { anchorRight: 'a' }, ['new', 'a', 'b'], '99,10,20'],
      ['at the end when the anchor is not there', { anchorLeft: 'x' }, ['a', 'b', 'new'], '10,20,99'],
    ])('adds the column and its width %s', (_, anchor, columnOrder, columnWidths) => {
      expect(migrate(state, { ...step, ...anchor })).toEqual({ columnOrder, columnWidths });
    });

    it('puts the width in the right place when the table has an expander', () => {
      const withExpander = { ...state, columnWidths: '5,10,20' };
      expect(migrate(withExpander, { ...step, anchorLeft: 'a' })).toMatchObject({ columnWidths: '5,10,99,20' });
    });

    it('does not add a column twice', () => {
      const migrated = { columnOrder: ['new', 'a'], columnWidths: '1,2' };
      expect(migrate(migrated, step)).toEqual(migrated);
    });
  });

  describe('renameTableField', () => {
    const step = { action: 'renameTableField', oldFieldName: 'old', newFieldName: 'new' } as const;
    const state = {
      columnOrder: ['a', 'old'],
      columnWidths: '10,20',
      filters: { old: [{ value: 'x' }] },
      sortField: 'old',
      sortOrder: -1,
      multiSortMeta: [{ field: 'old', order: -1 }],
    };

    it('renames the column in its place, with its filter and its sort', () => {
      expect(migrate(state, step)).toEqual({
        columnOrder: ['a', 'new'],
        columnWidths: '10,20',
        filters: { new: [{ value: 'x' }] },
        sortField: 'new',
        sortOrder: -1,
        multiSortMeta: [{ field: 'new', order: -1 }],
      });
    });

    it('drops the filter and the sort when the values changed their meaning', () => {
      expect(migrate(state, { ...step, dropFilterAndSort: true })).toEqual({
        columnOrder: ['a', 'new'],
        columnWidths: '10,20',
        filters: {},
        multiSortMeta: [],
      });
    });

    it('leaves a table that has the new column already', () => {
      const migrated = { columnOrder: ['new', 'old'], columnWidths: '1,2' };
      expect(migrate(migrated, step)).toEqual(migrated);
    });
  });

  describe('removeTableExpander', () => {
    const step = { action: 'removeTableExpander' } as const;

    it('removes the width of the expander and the expanded rows', () => {
      const state = { columnOrder: ['a', 'b'], columnWidths: '5,10,20', expandedRowKeys: { x: true } };
      expect(migrate(state, step)).toEqual({ columnOrder: ['a', 'b'], columnWidths: '10,20' });
    });

    it('keeps the widths of a table without an expander', () => {
      const state = { columnOrder: ['a', 'b'], columnWidths: '10,20' };
      expect(migrate(state, step)).toEqual(state);
    });
  });

  it('changes the "starts with" filters of every table to "contains", and no others', () => {
    persistence.setObject('trivyTable.U', { filters: { a: { value: 'x', matchMode: 'startsWith' } } });
    const state = {
      filters: {
        a: [
          { value: 'x', matchMode: 'startsWith' },
          { value: 'y', matchMode: 'equals' },
        ],
        b: [{ value: [1], matchMode: 'in' }],
      },
    };

    expect(migrate(state, { action: 'textFiltersStartsWithToContains' })).toEqual({
      filters: {
        a: [
          { value: 'x', matchMode: 'contains' },
          { value: 'y', matchMode: 'equals' },
        ],
        b: [{ value: [1], matchMode: 'in' }],
      },
    });
    expect(persistence.getObject('trivyTable.U')).toEqual({ filters: { a: { value: 'x', matchMode: 'contains' } } });
  });

  it.each([
    { action: 'deleteTableField', oldFieldName: 'a' },
    { action: 'addTableField', newFieldName: 'b' },
    { action: 'renameTableField', oldFieldName: 'a', newFieldName: 'b' },
    { action: 'removeTableExpander' },
    { action: 'textFiltersStartsWithToContains' },
  ] as const)('creates nothing for a table never saved, or unreadable ($action)', (step) => {
    expect(migrate(null, step)).toBeNull();

    persistence.setString(KEY, '{broken');
    migrate(null, step);
    expect(persistence.getString(KEY)).toBe('{broken');
  });
});
