import { ComponentFixture, TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { PersistenceService } from '@core/persistence/persistence.service';
import { InMemoryPersistenceService } from '../../../../testing/in-memory-persistence.service';
import { TrivyTableComponent } from './trivy-table.component';
import { MultiHeaderAction, TrivyTableColumn } from './trivy-table.types';

interface Row {
  id: string;
  name: string;
  count: number;
}
const column = (field: string, more: Partial<TrivyTableColumn> = {}): TrivyTableColumn => ({
  field,
  header: field.toUpperCase(),
  isSortable: true,
  isFilterable: true,
  style: '',
  renderType: 'standard',
  ...more,
});
const COLUMNS = [column('name'), column('count')];
const rowsOf = (...values: [string, number][]): Row[] => values.map(([name, count]) => ({ id: name, name, count }));

// with its template, and the table of Optimus
describe('TrivyTableComponent', () => {
  let fixture: ComponentFixture<TrivyTableComponent<Row>>;
  let table: TrivyTableComponent<Row>;
  let persistence: PersistenceService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [{ provide: PersistenceService, useClass: InMemoryPersistenceService }],
    });
    persistence = TestBed.inject(PersistenceService);
  });

  afterEach(() => vi.restoreAllMocks());

  const set = async (inputs: Record<string, unknown>) => {
    Object.entries(inputs).forEach(([name, value]) => fixture.componentRef.setInput(name, value));
    fixture.detectChanges();
    await fixture.whenStable();
  };
  const open = async (inputs: Record<string, unknown> = {}) => {
    fixture = TestBed.createComponent<TrivyTableComponent<Row>>(TrivyTableComponent);
    table = fixture.componentInstance;
    await set({
      stateKey: 'test',
      isFlex: false,
      trivyTableColumns: COLUMNS,
      dataDtos: rowsOf(['b', 2], ['c', 1], ['a', 2]),
      ...inputs,
    });
  };
  const element = () => fixture.nativeElement as HTMLElement;
  const shown = () =>
    [...element().querySelectorAll('tbody tr')].map((x) => x.querySelector('td')?.textContent?.trim()).join('');
  const clickHeader = (field: string, ctrlKey = false) => {
    const header = [...element().querySelectorAll('th')].find((x) => x.textContent?.includes(field.toUpperCase()));
    header?.dispatchEvent(new MouseEvent('click', { bubbles: true, ctrlKey }));
    fixture.detectChanges();
  };
  const filter = (field: string, value: unknown, matchMode: string) => {
    table.trivyTable.filters[field] = [{ value, matchMode, operator: 'and' }];
    table.trivyTable._filter();
    fixture.detectChanges();
  };

  describe('the sort', () => {
    it('is ascending, descending, then none: the rows are back in the order they came in', async () => {
      await open();
      const seen = [shown()];
      for (let i = 0; i < 4; i++) {
        clickHeader('name');
        seen.push(shown());
      }

      expect(seen).toEqual(['bca', 'abc', 'cba', 'bca', 'abc']);
    });

    it('loses, on a third click with Ctrl, only that column', async () => {
      await open();
      clickHeader('count');
      clickHeader('name', true);
      expect(shown()).toBe('cab');
      clickHeader('name', true);
      expect(shown()).toBe('cba');
      clickHeader('name', true);

      expect(table.trivyTable.multiSortMeta?.map((x) => x.field)).toEqual(['count']);
      expect(shown()[0]).toBe('c');
    });

    const openAgain = async (inputs: Record<string, unknown> = {}) => {
      await open();
      clickHeader('name');
      clickHeader('name');
      fixture.destroy();
      await open(inputs);
    };

    it('is kept, and the third click works on a kept one too', async () => {
      await openAgain({ dataDtos: [] });
      await set({ dataDtos: rowsOf(['b', 2], ['c', 1], ['a', 2]) });
      expect(shown()).toBe('cba');
      clickHeader('name');

      expect(shown()).toBe('bca');
    });

    it('that is kept leaves on the third click also when the table starts with its data', async () => {
      await openAgain();
      clickHeader('name');

      expect(shown()).toBe('bca');
    });
  });

  describe('a hidden column', () => {
    it('loses its filter and its sort, the others keep theirs', async () => {
      await open();
      clickHeader('name');
      clickHeader('count', true);
      filter('count', 2, 'equals');
      expect([shown(), table['showingChip']()?.label]).toEqual(['ab', 'Showing 2 of 3']);
      await set({ hiddenColumnFields: ['count'] });

      expect([shown(), table['showingChip']()]).toEqual(['abc', null]);
      expect(table.trivyTable.multiSortMeta?.map((x) => x.field)).toEqual(['name']);
    });

    it('is not in the CSV, and is back in the table after', async () => {
      await open({ hiddenColumnFields: ['count'] });
      const exported: unknown[] = [];
      vi.spyOn(table.trivyTable, 'exportCSV').mockImplementation((options) => {
        exported.push([table.trivyTable.columns?.map((x) => x.field), options]);
      });
      table['internalCsvFileName'].set('mine.csv');
      table['onExportToCsv']('all');
      table['onExportToCsv']('filtered');

      expect(exported).toEqual([
        [['name'], { allValues: true }],
        [['name'], undefined],
      ]);
      expect(table.trivyTable.columns).toHaveLength(2);
      expect(persistence.getString(PersistenceService.csvFileNameKeyPrefix + 'default')).toBe('mine.csv');
    });

    it('is back in the table also when the export fails', async () => {
      await open({ hiddenColumnFields: ['count'] });
      vi.spyOn(table.trivyTable, 'exportCSV').mockImplementation(() => {
        throw new Error('no');
      });

      expect(() => table['onExportToCsv']('all')).toThrow('no');
      expect(table.trivyTable.columns).toHaveLength(2);
    });
  });

  describe('the Showing chip', () => {
    it('counts the search of the page and the column filters together', async () => {
      await open({ totalRowCount: 10 });
      expect(table['showingChip']()).toBeNull();

      await set({ externalFilterLabel: 'search "x"' });
      expect(table['showingChip']()).toEqual({
        label: 'Showing 3 of 10',
        title: 'search "x": 3 of 10',
        canClear: false,
      });

      filter('name', 'c', 'contains');
      expect(table['showingChip']()).toEqual({
        label: 'Showing 1 of 10',
        title: 'search "x": 3 of 10 · column filters: 1 of 3 (click: clear the column filters)',
        canClear: true,
      });
      await set({ isLoading: true });
      expect(table['showingChip']()).toBeNull();
    });

    it('clears the column filters, not the sort', async () => {
      await open();
      clickHeader('name');
      filter('name', 'c', 'contains');
      table['onClearColumnFilters']();
      fixture.detectChanges();

      expect([shown(), table['showingChip']()]).toEqual(['abc', null]);
    });
  });

  it('groups the header actions with the same menu, enabled while one of them is', async () => {
    const asked: string[] = [];
    const multiHeaderActions: MultiHeaderAction[] = [
      { label: 'Go' },
      { label: 'CSV', menu: 'Export', enabledIfRowSelected: true },
      { label: 'Scan', enabledIfDataLoaded: true },
      { label: 'JSON', menu: 'Export', enabledIfDataLoaded: true },
      { label: 'PDF', menu: 'Export', enabledIfRowSelected: true },
    ];
    await open({ multiHeaderActions });
    table.multiHeaderActionRequested.subscribe((x) => asked.push(x));
    const pills = () =>
      table['headerActionPills']().map((x) => [x.label, x.disabled, x.items?.map((i) => [i.label, i.disabled])]);

    expect(pills()).toEqual([
      ['Go', false, undefined],
      [
        'Export',
        false,
        [
          ['CSV', true],
          ['JSON', false],
          ['PDF', true],
        ],
      ],
      ['Scan', false, undefined],
    ]);
    table['headerActionPills']()[1].items?.[1].command();
    expect(asked).toEqual(['JSON']);

    await set({ dataDtos: [] });
    expect(pills().map((x) => x[1])).toEqual([false, true, true]);
  });

  describe('the selection', () => {
    const selected = () => table.selectedData().selectedDtos.map((x) => x.name);

    it('is one row, or none, from the chevron', async () => {
      await open({ selectionMode: 'single' });
      const [b, c] = table.dataDtos();
      const seen = [b, c, c].map((x) => {
        table['onSelectionChevron'](x);
        return selected();
      });

      expect(seen).toEqual([['b'], ['c'], []]);
    });

    it('grows and shrinks from the chevron, when it can be of many', async () => {
      await open({ selectionMode: 'multiple' });
      const [b, c] = table.dataDtos();
      const seen = [b, c, b].map((x) => {
        table['onSelectionChevron'](x);
        return selected();
      });

      expect(seen).toEqual([['b'], ['b', 'c'], ['c']]);
    });

    it('is always a list, and can be cleared', async () => {
      await open({ selectionMode: 'single' });
      table['onSelectionChange'](table.dataDtos()[0]);
      expect(selected()).toEqual(['b']);
      table['onSelectionChange'](null);
      expect(selected()).toEqual([]);

      table['onSelectionChange'](table.dataDtos()[0]);
      table.onTableClearSelected();
      expect(selected()).toEqual([]);
    });

    it('is scrolled to when the host makes it, at its place in the rows shown, not when the user does', async () => {
      await open({ selectionMode: 'single' });
      clickHeader('name');
      filter('name', 'b', 'notEquals');
      const scrolled = vi.spyOn(table.trivyTable, 'scrollToVirtualIndex').mockImplementation(() => undefined);
      const row = (name: string) => table.dataDtos().find((x) => x.name === name)!;
      const wait = () => new Promise((resolve) => setTimeout(resolve, 150));

      await set({ selectedData: { source: 'programmatic', selectedDtos: [row('c')] } });
      await wait();
      expect(scrolled.mock.calls).toEqual([[1]]);

      await set({ selectedData: { source: 'user', selectedDtos: [row('a')] } });
      await wait();
      expect(scrolled).toHaveBeenCalledTimes(1);

      // the user selects before the scroll is done: it is given up
      fixture.componentRef.setInput('selectedData', { source: 'programmatic', selectedDtos: [row('c')] });
      fixture.detectChanges();
      table['onSelectionChange'](row('a'));
      fixture.detectChanges();
      await wait();
      expect(scrolled).toHaveBeenCalledTimes(1);
    });

    it('is not kept with the rest of the table', async () => {
      await open({ selectionMode: 'single', dataKey: 'id' });
      clickHeader('name');
      table['onSelectionChange'](table.dataDtos()[0]);
      fixture.detectChanges();
      table.trivyTable.saveState();

      const saved = persistence.getObject(PersistenceService.trivyTableKeyPrefix + 'test');
      expect(saved?.['multiSortMeta']).toEqual([{ field: 'name', order: 1 }]);
      expect(saved).not.toHaveProperty('selection');
    });
  });

  it('offers, for a column, the values in the data: each once, in order', async () => {
    await open({
      trivyTableColumns: [
        column('name', { multiSelectType: 'arrayValues' }),
        column('count', { autoFilter: true }),
        column('id'),
      ],
      dataDtos: rowsOf(['b, a', 10], ['a,', 9], ['', 10]),
    });

    expect([...table['arrayValueOptions']()]).toEqual([['name', ['a', 'b']]]);
    expect([...table['autoFilterOptions']()]).toEqual([['count', [9, 10]]]);
  });

  it('gives a boolean column its own labels, the same list each time', async () => {
    await open();
    const tagged = column('name', { multiSelectType: 'booleans', extraFields: ['', 'Yes|No'] });
    const options = table['tagOptions'](tagged);

    expect(options.map((x) => [x.value, x.label])).toEqual(
      expect.arrayContaining([
        [true, 'Yes'],
        [false, 'No'],
      ]),
    );
    expect(table['tagOptions'](tagged)).toBe(options);
    expect(table['tagOptions'](column('name'))).toEqual([]);
  });

  it('asks for the data of an expanded row once, and collapses all with new data', async () => {
    await open({ dataKey: 'id' });
    const asked: string[] = [];
    table.rowExpandDataChange.subscribe((x) => asked.push(x.name));
    const [b] = table.dataDtos();
    const expand = () => table['onRowExpand']({ originalEvent: new Event('click'), data: b });
    expand();
    await set({ rowExpandData: { rowKey: b, colStyles: [], headerDef: [], details: [] } });
    expand();
    expect(asked).toEqual(['b']);

    table['expandedRows'].set({ b: true });
    expect(table['anyRowExpanded']()).toBe(true);
    await set({ dataDtos: rowsOf(['b', 2]) });
    expect(table['anyRowExpanded']()).toBe(false);
  });
});
