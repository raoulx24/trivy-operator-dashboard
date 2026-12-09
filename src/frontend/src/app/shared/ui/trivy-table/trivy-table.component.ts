import { CommonModule } from '@angular/common';
import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  Injector,
  input,
  model,
  OnInit,
  output,
  signal,
  untracked,
  ViewChild,
  ViewEncapsulation,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { injectLogger } from '@core/logging/inject-logger';
import { IconComponent } from '@shared/ui/icon/icon.component';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { ScrollerComponent } from '@shared/ui/scroller/scroller.component';

import { FilterService, MenuItem, SortMeta } from '@openng/optimus-ui/api';
import { ButtonModule } from '@openng/optimus-ui/button';
import { CheckboxModule } from '@openng/optimus-ui/checkbox';
import { InputTextModule } from '@openng/optimus-ui/inputtext';
import { Menu, MenuModule } from '@openng/optimus-ui/menu';
import { MultiSelectModule } from '@openng/optimus-ui/multiselect';
import { Popover, PopoverModule } from '@openng/optimus-ui/popover';
import { Table, TableModule, TableRowCollapseEvent, TableRowExpandEvent } from '@openng/optimus-ui/table';
import { TagModule } from '@openng/optimus-ui/tag';
import { PopoverDirective } from '../popover/popover.directive';

import { SeverityDto } from '@api/models/severity-dto';
import { PersistenceService } from '@core/persistence/persistence.service';
import { OptimusTableStateUtil } from '../../utils/optimus-table-state.util';
import { SeverityUtils } from '../../utils/severity.utils';
import { ImageExploitedTagComponent } from '../vulnerability-id-cell/image-exploited-tag.component';
import { VulnerabilityIdCellComponent } from '../vulnerability-id-cell/vulnerability-id-cell.component';
import { ImageUpdateTagComponent } from './image-update-tag.component';
import { PersistedTableStateDirective } from './persisted-table-state.directive';
import { TagOptionPipe } from './tag-option.pipe';
import { TagOption, TagSetName, TrivyTableTagSets } from './trivy-table-tag-sets';
import { MultiHeaderAction, SelectedDtosEvent, TrivyTableColumn, TrivyTableExpandRowData } from './trivy-table.types';

import { BooleanCssStylePipe } from '../../pipes/boolean-css-style.pipe';
import { CapitalizeFirstPipe } from '../../pipes/capitalize-first.pipe';
import { CounterIconPipe } from '../../pipes/counter-icon.pipe';
import { CronPipe } from '../../pipes/cron.pipe';
import { FriendlyTimePipe } from '../../pipes/local-time.pipe';
import { SemaphoreCssStyleByNamePipe } from '../../pipes/semaphore-css-style-by-name.pipe';
import { SeverityCssStyleByIdPipe } from '../../pipes/severity-css-style-by-id.pipe';
import { SeverityNameByIdPipe } from '../../pipes/severity-name-by-id.pipe';
import { SeverityNamesMaxDisplayPipe } from '../../pipes/severity-names-max-display.pipe';
import { UnPascalCasePipe } from '../../pipes/un-pascal-case.pipe';
import { VulnerabilityCountPipe } from '../../pipes/vulnerability-count.pipe';

import { SeverityDifCssStyleByIdPipe } from '../../pipes/severity-dif-css-style-by-id.pipe';
import { ReactiveMap } from '../../utils/reactive-map';
import { MiniBarChartComponent } from '../mini-bar-chart/mini-bar-chart.component';

@Component({
  selector: 'app-trivy-table',
  standalone: true,
  imports: [
    PillButtonComponent,
    ScrollerComponent,
    CommonModule,
    FormsModule,
    ButtonModule,
    CheckboxModule,
    InputTextModule,
    MultiSelectModule,
    PopoverModule,
    MenuModule,
    TableModule,
    PersistedTableStateDirective,
    TagModule,
    PopoverDirective,
    VulnerabilityCountPipe,
    BooleanCssStylePipe,
    CapitalizeFirstPipe,
    SeverityCssStyleByIdPipe,
    SemaphoreCssStyleByNamePipe,
    CounterIconPipe,
    CronPipe,
    FriendlyTimePipe,
    SeverityNameByIdPipe,
    SeverityNamesMaxDisplayPipe,
    UnPascalCasePipe,
    MiniBarChartComponent,
    SeverityDifCssStyleByIdPipe,
    TagOptionPipe,
    ImageExploitedTagComponent,
    ImageUpdateTagComponent,
    VulnerabilityIdCellComponent,
    IconComponent,
  ],
  templateUrl: './trivy-table.component.html',
  styleUrl: './trivy-table.component.scss',
  encapsulation: ViewEncapsulation.None,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TrivyTableComponent<TData> implements OnInit {
  private readonly log = injectLogger('Trivy table');
  // data
  dataDtos = model<TData[]>([]);
  activeNamespaces = input<string[]>([]);

  // browser storage keys
  stateKey = input<string | undefined>(undefined);
  csvStorageKey = input<string>('default');
  csvFileName = input<string>('Default.csv.FileName');

  // layout
  extraClasses = input<string | undefined>(undefined);
  style = input<{ [klass: string]: any } | undefined>({});
  rowHeight = input<number>(39);
  isFlex = input<boolean>(true);
  isLoading = input<boolean>(false);

  // columns
  trivyTableColumns = input.required<TrivyTableColumn[]>();
  // the fields of the columns not shown (e.g. the counters of the severities a page filters out). They stay in the table
  // and are only hidden when rendered: Optimus keeps the widths of the columns by position and drops from the restored
  // order a column the saved order does not name, so removing columns would spoil the saved state. A filter or a sort on
  // a column that gets hidden is cleared; the CSV leaves hidden columns out.
  hiddenColumnFields = input<string[]>([]);
  // a filter of the host before the table (e.g. the search of the page): the rows it got before that filter (the "of" of
  // the Showing chip) and, while that filter is on, its name for the tooltip (null: off). The table knows nothing more of it.
  totalRowCount = input<number | null>(null);
  externalFilterLabel = input<string | null>(null);
  protected readonly hiddenFields = computed(() => new Set(this.hiddenColumnFields()));

  // buttons & footer visibility
  isClearSelectionVisible = input<boolean | undefined>(false);
  isCollapseAllVisible = input<boolean | undefined>(false);
  isExportCsvVisible = input<boolean | undefined>(false);
  isRefreshVisible = input<boolean | undefined>(false);
  isFooterVisible = input<boolean | undefined>(false);

  // settings for multi actions button
  multiHeaderActions = input<MultiHeaderAction[]>([]);

  // row expand
  dataKey = input<string | undefined>(undefined);
  rowExpandData = input<TrivyTableExpandRowData<TData>>();
  rowExpansionRender = input<'table' | undefined>(undefined);

  // row dimmer
  rowDimmer = input<((row: TData) => boolean) | undefined>();
  readonly defaultRowDimmer = () => false;
  // false: a dimmed row cannot be selected (a click on it does nothing), it is only faded; the default keeps the rows selectable
  dimmedRowsSelectable = input<boolean>(true);

  selectionMode = input<'single' | 'multiple' | undefined>(undefined);

  refreshValue = input<number | undefined>(undefined);
  private previousRefreshValue?: number;

  // output signals
  multiHeaderActionRequested = output<string>();
  refreshRequested = output<void>();
  rowExpandActionCallback = output<TData>();
  rowExpandDataChange = output<TData>();
  rowActionRequested = output<{ row: TData; col: string }>();

  // models
  selectedData = model<SelectedDtosEvent<TData>>({ selectedDtos: [], source: 'user' });

  // view child
  @ViewChild('trivyTable') trivyTable!: Table;
  @ViewChild('csvExportOp') csvExportOp?: Popover;
  @ViewChild('csvHostAnchor') csvHostAnchor?: ElementRef<HTMLElement>;
  @ViewChild('headerActionMenu') headerActionMenu?: Menu;

  // rows expand
  protected expandedRows = signal<Record<string, boolean>>({});
  protected anyRowExpanded = computed(() => {
    return JSON.stringify(this.expandedRows()) !== '{}';
  });

  // table custom filters
  protected filterSeverityOptions: number[] = [];
  protected severityDtos: SeverityDto[] = [...SeverityUtils.severityDtos.filter((x) => x.isTrivySeverity)];

  // the header actions as pills: one per action, the actions with the same menu in one pill opening a menu of them
  protected headerActionPills = computed<HeaderActionPill[]>(() => {
    const pills: HeaderActionPill[] = [];
    for (const actionItem of this.multiHeaderActions() ?? []) {
      const disabled = this.isHeaderActionDisabled(actionItem);
      const label = this.multiHeaderActionGetLabel(actionItem);
      const icon = this.multiHeaderActionGetIcon(actionItem) || undefined;
      const command = this.multiHeaderActionGetCommand(actionItem);

      if (!actionItem.menu) {
        pills.push({ label, icon, disabled, command });
        continue;
      }

      let menuPill = pills.find((x) => x.items && x.label === actionItem.menu);
      if (!menuPill) {
        menuPill = { label: actionItem.menu, icon, disabled: true, items: [] };
        pills.push(menuPill);
      }
      menuPill.items!.push({ label, disabled, command });
      // the menu pill is enabled while one of its items is
      menuPill.disabled = menuPill.disabled && disabled;
    }
    return pills;
  });
  protected readonly headerActionMenuItems = signal<MenuItem[]>([]);

  // reads signals: call it inside a computed
  private isHeaderActionDisabled(actionItem: MultiHeaderAction): boolean {
    const dataLoaded = (this.dataDtos().length ?? 0) > 0;
    const rowSelected = this.isTableRowsSelected();

    return !!(
      (actionItem.enabledIfDataLoaded && !dataLoaded) ||
      (actionItem.enabledIfRowSelected && !rowSelected) ||
      (actionItem.specialAction === 'Clear Selection' && !rowSelected) ||
      (actionItem.specialAction === 'Clear Sort/Filters' && !this.isTableFilteredSorted()) ||
      (actionItem.specialAction === 'Collapse All' && !this.anyRowExpanded())
    );
  }

  protected isTableFilteredSorted = signal<boolean>(this.checkIfTableIsFilteredOrSorted());
  // the column filters hide rows (the label in the header)
  protected isTableFiltered = signal<boolean>(false);

  // --- sort: ascending, descending, none (a third click on a column takes it out of the sort) ---
  // Optimus sorts the rows in place, so "none" cannot come back from the array: the table keeps the order in which it got
  // each row the first time (a row object -> a number; nothing is copied) and puts the rows back in it.
  private readonly injector = inject(Injector);
  private readonly arrivalOrder = new WeakMap<object, number>();
  private arrivalCounter = 0;
  // the rows given to Optimus; reading them records the arrival of the new ones, before Optimus sorts them
  protected readonly tableRows = computed(() => {
    const rows = this.dataDtos();
    for (const row of rows) {
      if (row && typeof row === 'object' && !this.arrivalOrder.has(row as object)) {
        this.arrivalOrder.set(row as object, this.arrivalCounter++);
      }
    }
    return rows;
  });
  // the sort before the last click, to tell the third click (descending -> ascending) from the others
  private lastSortMeta: SortMeta[] = [];
  protected isTableRowsSelected = computed(() => this.selectedData().selectedDtos.length > 0);
  // the selected rows, for the 'selectionChevron' cells
  protected readonly selectedRowSet = computed(() => new Set<TData>(this.selectedData().selectedDtos));

  // custom back overlay
  protected overlayVisible = signal(false);

  // table state key for browser local storage
  protected tableStateKey?: string;

  protected internalCsvFileName = signal(this.csvFileName());
  protected flexStyles = { display: 'flex', 'flex-direction': 'column', 'flex-grow': '1' };
  protected _rowExpandMap = new ReactiveMap<TData, TrivyTableExpandRowData<TData>>();

  protected trivyTableTotalRecords = computed(() => this.dataDtos().length);
  protected trivyTableFilteredRecords = signal<number>(this.trivyTableTotalRecords());

  protected rowHeightPx = computed(() => {
    return `${this.rowHeight()}px`;
  });
  // distinct values per 'arrayValues' column (comma-joined cells), for its multiselect filter
  protected arrayValueOptions = computed(() => {
    const options = new Map<string, string[]>();

    for (const col of this.trivyTableColumns().filter((c) => c.multiSelectType === 'arrayValues')) {
      const values = this.dataDtos().flatMap((row) =>
        String((row as Record<string, unknown>)[col.field] ?? '').split(','),
      );

      options.set(col.field, [...new Set(values.map((v) => v.trim()).filter(Boolean))].sort());
    }

    return options;
  });
  // distinct values per 'autoFilter' column, for its multiselect filter
  protected autoFilterOptions = computed(() => {
    const options = new Map<string, unknown[]>();

    for (const col of this.trivyTableColumns().filter((c) => c.autoFilter)) {
      const values = this.dataDtos()
        .map((row) => (row as Record<string, unknown>)[col.field])
        .filter((v) => v !== null && v !== undefined && v !== '');

      options.set(
        col.field,
        [...new Set(values)].sort((a, b) => String(a).localeCompare(String(b), undefined, { numeric: true })),
      );
    }

    return options;
  });
  protected fullRowHeight = computed(() => {
    return this.rowHeight() + 8;
  });
  protected fullRowHeightPx = computed(() => {
    return `${this.rowHeight() + 8}px`;
  });

  private readonly filterService = inject(FilterService);
  private readonly persistence = inject(PersistenceService);
  private readonly tagOptionsByColumn = new WeakMap<TrivyTableColumn, TagOption[]>();

  constructor() {
    effect(() => {
      const hidden = this.hiddenFields();
      untracked(() => this.clearHiddenColumnsFilterSort(hidden));
    });

    // new dataDtos()
    effect(() => {
      const value = this.dataDtos();

      // expanded rows are tracked by dataKey, but their expansion data by row object: new row objects
      // would render expanded and wait for data that is never requested, so new data starts collapsed.
      this.expandedRows.set({});
      this._rowExpandMap = new ReactiveMap<TData, TrivyTableExpandRowData<TData>>();
      this.newData();
      // a filter kept from an earlier visit is applied by Optimus with the data, without its filter event
      afterNextRender(() => this.refreshFilterState(), { injector: this.injector });
    });
    // new rowExpandData (callback)
    effect(() => {
      const rowExpandDataResponse = this.rowExpandData();
      if (rowExpandDataResponse) {
        this._rowExpandMap.set(rowExpandDataResponse.rowKey, rowExpandDataResponse);
      }
    });
    // csvFileName
    effect(() => {
      this.initCsvFileName();
    });
    // selectedDataDtos
    effect(() => {
      const value = this.selectedData().selectedDtos;

      this.scrollToDto();
    });
    effect(() => {
      const value = this.refreshValue();
      // avoid changing of dataDtos()
      if (value === this.previousRefreshValue) {
        return;
      }
      if (this.isTableSorted()) {
        this.dataDtos.set([...this.dataDtos()]);
      }
      this.previousRefreshValue = value;
    });
    // filter service
    this.filterService.register('namespaceArrayIn', (value: string | null | undefined, filter: string[]) => {
      if (!filter?.length) {
        return true;
      }

      const namespaces = value?.split(',').map((ns) => ns.trim()) ?? [];

      return filter.some((selected) => namespaces.includes(selected));
    });
  }

  ngOnInit() {
    this.tableStateKey = PersistenceService.trivyTableKeyPrefix + this.stateKey();
    this.filterSeverityOptions = this.severityDtos.map((x) => x.id);
  }

  // corner counter: the field holds a number, or an array (its length is used)
  protected cornerCount(row: TData, col: TrivyTableColumn): number {
    const value = col.cornerCounter ? (row as Record<string, unknown>)[col.cornerCounter.field] : undefined;
    return Array.isArray(value) ? value.length : typeof value === 'number' ? value : 0;
  }

  // tag sets: 'booleans' multiSelectType stays supported as an alias of the boolean tag set
  protected tagOptions(col: TrivyTableColumn): TagOption[] {
    const tagSet: TagSetName | undefined = col.tagSet ?? (col.multiSelectType === 'booleans' ? 'boolean' : undefined);
    if (!tagSet) {
      return [];
    }
    const cached = this.tagOptionsByColumn.get(col);
    if (cached) {
      return cached;
    }
    const options = TrivyTableTagSets.getOptions(tagSet);
    // boolean columns can carry their own true|false labels in extraFields[1]
    const labels = tagSet === 'boolean' ? col.extraFields?.[1]?.split('|') : undefined;
    const result =
      labels?.length === 2 ? options.map((x) => ({ ...x, label: x.value ? labels[0] : labels[1] })) : options;
    // stable reference per column, the multiselect would otherwise reset on every change detection
    this.tagOptionsByColumn.set(col, result);
    return result;
  }

  // table main actions
  onTableClearSelected() {
    this.trivyTable.selection = [];
    this.trivyTable.selectionKeys = {};
    this.selectedData.set({ selectedDtos: [], source: 'user' });
  }

  protected onTableCollapseAll() {
    this.expandedRows.set({});
    // this.updateMultiHeaderActionCollapsed();
    if (this.tableStateKey) {
      const tableStateJson = this.persistence.getObject(this.tableStateKey);
      if (!tableStateJson) {
        return;
      }
      if (tableStateJson.hasOwnProperty('expandedRowKeys')) {
        delete tableStateJson.expandedRowKeys;
      }
      this.persistence.setObject(this.tableStateKey, tableStateJson);
    }
  }

  protected onRefreshData() {
    this.onTableCollapseAll();
    this.refreshRequested.emit();
  }

  // the 'selectionChevron' button: Optimus ignores the clicks on buttons for the row selection, so it toggles the row itself
  // (single: the row or nothing; multiple: the row joins or leaves the selection)
  protected onSelectionChevron(row: TData) {
    const selected = this.selectedData().selectedDtos;
    const isSelected = selected.includes(row);
    let value: TData[];
    if (this.selectionMode() === 'multiple') {
      value = isSelected ? selected.filter((x) => x !== row) : [...selected, row];
    } else {
      value = isSelected ? [] : [row];
    }
    this.selectedData.set({ selectedDtos: value, source: 'user' });
  }

  protected onSelectionChange(event: any): void {
    let value: TData[] = [];
    if (event) {
      value = this.selectionMode() === 'single' ? [event] : event;
    }
    this.selectedData.set({ selectedDtos: value, source: 'user' });
  }

  scrollToDto() {
    if (this.selectedData().source === 'programmatic' && this.selectedData().selectedDtos.length > 0) {
      const value = this.selectedData().selectedDtos[0];

      setTimeout(() => {
        const index = this.dataDtos()?.indexOf(value);
        if (index !== -1 && this.trivyTable) {
          this.trivyTable.scrollToVirtualIndex(index);
        }
      }, 100);
    }
  }

  protected onOverlayToggle() {
    this.overlayVisible.update((value) => !value);
  }

  protected onTrivyDetailsTableCallback(dto: TData) {
    this.rowExpandActionCallback.emit(dto);
  }

  // csv export
  // the popover of the CSV export, under the pill
  protected openCsvExport(event: MouseEvent, anchor: HTMLElement) {
    this.csvExportOp?.toggle(event, anchor);
  }

  // the same popover, opened by the host (the toolbar of a page has the Export action, not the table): under the anchor the host gives
  // (its Export button), else a point at the top right of the table; deferred so the click that asks for it is not taken as an outside click by the popover
  openCsvExportFromHost(hostAnchor?: HTMLElement | null) {
    const anchor = hostAnchor?.isConnected ? hostAnchor : this.csvHostAnchor?.nativeElement;
    if (!anchor) return;

    setTimeout(() => this.csvExportOp?.toggle(new MouseEvent('click'), anchor));
  }

  protected onExportToCsv(exportType: string) {
    this.persistence.setString(
      PersistenceService.csvFileNameKeyPrefix + this.csvStorageKey(),
      this.internalCsvFileName(),
    );
    switch (exportType) {
      case 'all':
        this.exportVisibleColumnsCsv({ allValues: true });
        break;
      case 'filtered':
        this.exportVisibleColumnsCsv();
        break;
    }
    if (this.csvExportOp) {
      this.csvExportOp.hide();
    }
  }
  // Optimus exports the columns of the table: the hidden ones are taken out for the export (synchronous), then put back
  private exportVisibleColumnsCsv(options?: { allValues: boolean }) {
    const table = this.trivyTable;
    const hidden = this.hiddenFields();
    const columns = table._columns;
    if (hidden.size && columns) {
      table._columns = columns.filter((column: TrivyTableColumn) => !hidden.has(column.field));
    }
    try {
      table.exportCSV(options);
    } finally {
      table._columns = columns;
    }
  }

  // a column that gets hidden keeps no filter (its values would hide rows without a visible reason) and no sort
  private clearHiddenColumnsFilterSort(hidden: Set<string>) {
    const table = this.trivyTable;
    if (!table || !hidden.size) return;

    let isFilterCleared = false;
    for (const field of hidden) {
      const meta = table.filters?.[field];
      if (!meta) continue;
      for (const constraint of Array.isArray(meta) ? meta : [meta]) {
        const value = constraint.value;
        if (value !== null && value !== undefined && !(Array.isArray(value) && value.length === 0)) {
          constraint.value = null;
          isFilterCleared = true;
        }
      }
    }
    if (isFilterCleared) {
      table._filter();
    }

    const sortMeta = table.multiSortMeta;
    const isSortChanged = !!sortMeta?.some((x) => hidden.has(x.field));
    if (isSortChanged) {
      this.applySort(sortMeta!.filter((x) => !hidden.has(x.field)));
    }

    if (isFilterCleared || isSortChanged) {
      if (this.tableStateKey) table.saveState();
      this.isTableFilteredSorted.set(this.checkIfTableIsFilteredOrSorted());
      this.isTableFiltered.set(!!table.filteredValue);
    }
  }

  private initCsvFileName() {
    const savedCsvFileName =
      this.persistence.getString(PersistenceService.csvFileNameKeyPrefix + this.csvStorageKey()) || this.csvFileName();
    this.internalCsvFileName.set(savedCsvFileName);
  }

  protected onTableStateSave() {
    if (!this.selectionMode()) {
      return;
    }
    if (!this.tableStateKey) {
      return;
    }
    const tableState = this.persistence.getObject(this.tableStateKey);
    if (!tableState) {
      return;
    }
    OptimusTableStateUtil.clearTableSelection(tableState);
    OptimusTableStateUtil.clearTableExpandedRows(tableState);
    this.persistence.setObject(this.tableStateKey, tableState);
  }

  // a header action pill: its command, or (a menu pill) the menu of its items under it
  protected onHeaderActionPill(pill: HeaderActionPill, event: MouseEvent) {
    if (!pill.items) {
      pill.command?.();
      return;
    }
    this.headerActionMenuItems.set(
      pill.items.map((item) => ({ label: item.label, disabled: item.disabled, command: () => item.command() })),
    );
    // the menu opens under the pill (the currentTarget of the click)
    this.headerActionMenu?.toggle(event);
  }

  // multiHeader actions - helpers
  private multiHeaderActionGetLabel(actionItem: MultiHeaderAction): string {
    switch (actionItem.specialAction) {
      case 'Go to Detailed \u29C9':
        return 'Detailed';
      case 'Clear Selection':
        return 'Clear Selected';
      case 'Clear Sort/Filters':
        return 'Clear Sort/Filters';
      case 'Collapse All':
        return 'Collapse All';
      default:
        return actionItem.label;
    }
  }

  protected multiHeaderActionGetCommand(actionItem: MultiHeaderAction): () => void {
    if (actionItem.specialAction) {
      switch (actionItem.specialAction) {
        case 'Go to Detailed ⧉':
          return () => this.multiHeaderActionRequested.emit('goToDetailedPage');
        case 'Clear Selection':
          return () => this.onTableClearSelected();
        case 'Clear Sort/Filters':
          return () => this.onClearSortFilters();
        case 'Collapse All':
          return () => this.onTableCollapseAll();
        default:
          this.log.warn('Unknown special action.', { data: actionItem, toast: false });
      }
    }
    return () => this.multiHeaderActionRequested.emit(actionItem.label);
  }

  private multiHeaderActionGetIcon(actionItem: MultiHeaderAction): string {
    if (actionItem.specialAction) {
      switch (actionItem.specialAction) {
        case 'Go to Detailed \u29C9':
          return 'pi pi-external-link';
        case 'Clear Selection':
          return 'pi pi-list';
        case 'Clear Sort/Filters':
          return 'pi pi-filter-slash';
        case 'Collapse All':
          return 'pi pi-angle-double-up';
        default:
          this.log.warn('Unknown special action.', { data: actionItem, toast: false });
      }
    }
    return actionItem.icon ?? '';
  }

  // various table event handlers
  protected onRowAction(rowDto: TData, columnName: string) {
    this.rowActionRequested.emit({ row: rowDto, col: columnName });
  }

  protected onRowExpand(event: TableRowExpandEvent) {
    if (!this._rowExpandMap.hasKey(event.data)) {
      this.rowExpandDataChange.emit(event.data);
    }
    this.expandedRows.set({ ...this.expandedRows() });
  }

  protected onRowCollapse(_event: TableRowCollapseEvent) {
    this.expandedRows.set({ ...this.expandedRows() });
  }

  protected onClearSortFilters() {
    OptimusTableStateUtil.clearFilters(this.trivyTable.filters);
    this.trivyTable.clear();
    this.isTableFilteredSorted.set(this.checkIfTableIsFilteredOrSorted());
    this.isTableFiltered.set(!!this.trivyTable?.filteredValue);
    // this.updateMultiHeaderActionClearSortFilters();
    if (this.tableStateKey) {
      const tableStateJson = this.persistence.getObject(this.tableStateKey);
      if (!tableStateJson) {
        return;
      }
      OptimusTableStateUtil.clearTableFilters(tableStateJson);
      OptimusTableStateUtil.clearTableMultiSort(tableStateJson);
      this.persistence.setObject(this.tableStateKey, tableStateJson);
    }
  }

  protected onSort() {
    if (this.removeSortOnThirdClick()) return;
    this.isTableFilteredSorted.set(this.checkIfTableIsFilteredOrSorted());
    this.isTableFiltered.set(!!this.trivyTable?.filteredValue);
  }

  protected onFilter() {
    this.refreshFilterState();
    this.newData();
  }

  // a column that was descending and is now ascending was clicked a third time: it leaves the sort (with Ctrl, only it;
  // the other columns keep sorting). True when the sort was changed here (onSort then runs again from it)
  private removeSortOnThirdClick(): boolean {
    const table = this.trivyTable;
    const meta = table?.multiSortMeta ?? [];
    const previous = this.lastSortMeta;
    this.lastSortMeta = meta.map((x) => ({ ...x }));

    const removed = meta.find((x) => x.order === 1 && previous.some((p) => p.field === x.field && p.order === -1));
    if (!table || !removed) return false;

    this.applySort(meta.filter((x) => x.field !== removed.field));
    return true;
  }

  // sorts by these columns; none: the rows go back to the order they came in
  private applySort(meta: SortMeta[]) {
    const table = this.trivyTable;
    this.lastSortMeta = meta.map((x) => ({ ...x }));

    if (meta.length) {
      table._multiSortMeta = meta;
      table.sortMultiple();
    } else {
      table._multiSortMeta = null;
      const order = (row: unknown) => this.arrivalOrder.get(row as object) ?? 0;
      // a new array (the value setter filters it again when the column filters are on)
      table.value = [...(table.value ?? [])].sort((a, b) => order(a) - order(b));
      table.tableService.onSort(null);
    }

    if (this.tableStateKey) table.saveState();
    this.isTableFilteredSorted.set(this.checkIfTableIsFilteredOrSorted());
  }

  // a restored sort is the one the next click starts from (so its third click is told too)
  protected onTableStateRestore() {
    this.lastSortMeta = (this.trivyTable?.multiSortMeta ?? []).map((x) => ({ ...x }));
    // the restored filters are applied with the data: the chip reads them once rendered
    afterNextRender(() => this.refreshFilterState(), { injector: this.injector });
  }

  // what the header shows of the column filters (the chip, the counts), read from the table: after a filter, after the data
  // and after a restored state (Optimus applies a restored filter without its filter event)
  private refreshFilterState() {
    const table = this.trivyTable;
    if (!table) return;

    this.trivyTableFilteredRecords.set(table.filteredValue?.length ?? this.trivyTableTotalRecords());
    this.isTableFiltered.set(!!table.filteredValue);
    this.isTableFilteredSorted.set(this.checkIfTableIsFilteredOrSorted());
  }

  // the Showing chip: the rows shown of all the rows of the host, the filter of the host and the column filters together
  protected readonly showingChip = computed(() => {
    const external = this.externalFilterLabel();
    const columnFiltered = this.isTableFiltered();
    if ((!external && !columnFiltered) || this.isLoading()) return null;

    const received = this.trivyTableTotalRecords();
    const total = this.totalRowCount() ?? received;
    const shown = columnFiltered ? this.trivyTableFilteredRecords() : received;

    const parts: string[] = [];
    if (external) parts.push(`${external}: ${received} of ${total}`);
    if (columnFiltered) parts.push(`column filters: ${shown} of ${received}`);
    const title = parts.join(' · ') + (columnFiltered ? ' (click: clear the column filters)' : '');

    return { label: `Showing ${shown} of ${total}`, title, canClear: columnFiltered };
  });

  // the chip of the column filters: clears them (not the sort, not a search of the page)
  protected onClearColumnFilters() {
    const table = this.trivyTable;
    OptimusTableStateUtil.clearFilters(table.filters);
    table._filter();
    if (this.tableStateKey) table.saveState();
    this.trivyTableFilteredRecords.set(table.filteredValue?.length ?? this.trivyTableTotalRecords());
    this.isTableFilteredSorted.set(this.checkIfTableIsFilteredOrSorted());
    this.isTableFiltered.set(!!table.filteredValue);
  }

  // is sorted or filtered helper
  protected checkIfTableIsFilteredOrSorted(): boolean {
    if (!this.trivyTable || this.isLoading()) {
      return false;
    }
    return (
      !!this.trivyTable.filteredValue ||
      (this.trivyTable.multiSortMeta == null ? false : this.trivyTable.multiSortMeta.length > 0)
    );
  }

  protected isTableSorted(): boolean {
    if (this.trivyTable) {
      return this.trivyTable.multiSortMeta == null ? false : this.trivyTable.multiSortMeta.length > 0;
    }
    return false;
  }

  // force resize event - bug as table is not properly sized and, on row expand, it doesn't look ok
  newData() {
    setTimeout(() => {
      window.dispatchEvent(new Event('resize'));
    }, 0);
  }

  protected readonly isNaN = isNaN;
}

// clear filters on reset table: https://stackoverflow.com/questions/51395624/reset-filter-value-on-optimus-table

// a header action as a pill (see headerActionPills): an action, or a menu of the actions that share its label
interface HeaderActionPill {
  label: string;
  icon?: string;
  disabled: boolean;
  command?: () => void;
  items?: { label: string; disabled: boolean; command: () => void }[];
}
