import { ChangeDetectionStrategy, Component, effect, inject, input, output, untracked, viewChild } from '@angular/core';

import { SeverityDto } from '@api/models/severity-dto';
import { TrivyTableComponent } from '../trivy-table/trivy-table.component';
import {
  MultiHeaderAction,
  SelectedDtosEvent,
  TrivyTableColumn,
  TrivyTableExpandRowData,
} from '../trivy-table/trivy-table.types';

import { ViewportService } from '@core/layout/viewport.service';
import { Splitter, SplitterModule } from '@openng/optimus-ui/splitter';
import { DataSet, DataSetDetail } from '@shared/abstracts/types/data-set';
import { resetSplitterSizes } from '../splitter/splitter.utils';

@Component({
  selector: 'app-generic-master-detail',
  standalone: true,
  imports: [TrivyTableComponent, SplitterModule],
  templateUrl: './generic-master-detail.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './generic-master-detail.component.scss',
})
export class GenericMasterDetailComponent<
  TDataSet extends DataSet<TDataSetDetail>,
  TDataSetDetail extends DataSetDetail,
> {
  severityDtos = input<SeverityDto[]>([]);
  activeNamespaces = input<string[]>([]);
  mainTableColumns = input.required<TrivyTableColumn[]>();
  mainTableRowExpandResponse = input<TrivyTableExpandRowData<TDataSet>>();
  isMainTableLoading = input<boolean>(true);
  detailsTableColumns = input.required<TrivyTableColumn[]>();
  singleSelectDataDto = input<TDataSet | undefined>();
  splitterStorageKey = input<string | undefined>();
  splitterPanelSizes = input<[number, number]>([35, 65]);

  refreshRequested = output<void>();

  mainTableRowExpandChange = output<TDataSet>();
  mainTableExpandCallback = output<TDataSet>();
  mainTableMultiHeaderActionRequested = output<string>();
  mainTableSelectedRowChanged = output<TDataSet | null>();

  mainTableIsClearSelectionVisible = input<boolean | undefined>(false);
  mainTableIsExportCsvVisible = input<boolean | undefined>(false);
  mainTableIsRefreshVisible = input<boolean | undefined>(false);
  mainTableIsFooterVisible = input<boolean | undefined>(false);
  mainTableSelectionMode = input<'single' | 'multiple' | undefined>(undefined);
  mainTableStyle = input<{ [klass: string]: any } | undefined>({});
  mainTableStateKey = input<string | undefined>(undefined);
  mainTableDataKey = input<string | undefined>(undefined);
  mainTableRowHeight = input<number>(39);
  mainTableRowExpansionRender = input<'table' | undefined>(undefined);
  mainTableExtraClasses = input<string | undefined>(undefined);
  mainTableMultiHeaderActions = input<MultiHeaderAction[]>([]);
  mainTableRowDimmer = input<((row: TDataSet) => boolean) | undefined>();
  mainTableRefreshValue = input<number | undefined>(undefined);
  // the fields of the main table columns not shown (see TrivyTableComponent.hiddenColumnFields)
  mainTableHiddenColumnFields = input<string[]>([]);
  // a filter of the page before the main table (e.g. its search), see TrivyTableComponent.totalRowCount / externalFilterLabel
  mainTableTotalRowCount = input<number | null>(null);
  mainTableExternalFilterLabel = input<string | null>(null);

  detailsIsClearSelectionVisible = input<boolean | undefined>(false);
  detailsIsExportCsvVisible = input<boolean | undefined>(false);
  detailsIsRefreshVisible = input<boolean | undefined>(false);
  detailsIsFooterVisible = input<boolean | undefined>(false);
  detailsSelectionMode = input<'single' | 'multiple' | undefined>(undefined);
  detailsStyle = input<{ [klass: string]: any } | undefined>({});
  detailsStateKey = input<string | undefined>(undefined);
  detailsDataKey = input<string | undefined>(undefined);
  detailsRowHeight = input<number>(39);
  detailsRowExpansionRender = input<'table' | undefined>(undefined);
  detailsExtraClasses = input<string | undefined>(undefined);
  detailsMultiHeaderActions = input<MultiHeaderAction[]>([]);
  detailsRowDimmer = input<((row: TDataSetDetail) => boolean) | undefined>();
  detailsTableRefreshValue = input<number | undefined>(undefined);
  // the fields of the details table columns not shown (see TrivyTableComponent.hiddenColumnFields)
  detailsHiddenColumnFields = input<string[]>([]);

  detailsTableMultiHeaderActionRequested = output<string>();

  dataDtos = input<TDataSet[]>([]);
  selectedDataEvent: SelectedDtosEvent<TDataSet> = { source: 'user', selectedDtos: [] };
  private lastKnownSelectedUid?: string;
  private readonly detailsTable = viewChild<TrivyTableComponent<TDataSetDetail>>('detailsTable');

  // stacked (below md or in portrait): master on top, details under it, each the full width
  protected readonly isStacked = inject(ViewportService).isStacked;
  protected readonly stackedPanelSizes: [number, number] = [50, 50];

  protected _dataDtos: TDataSet[] = [];
  protected _isMainTableLoading: boolean = this.isMainTableLoading();

  constructor() {
    effect(() => {
      this._isMainTableLoading = this.isMainTableLoading();
    });
    effect(() => {
      const dataDtos = this.dataDtos();
      this.onGetTDataDtos(dataDtos);
    });
    effect(() => {
      const value = this.singleSelectDataDto();
      if (this.lastKnownSelectedUid !== value?.uid) {
        this.setSelectedUid(value?.uid);
        // the page can give another object than the row of the table (e.g. the dto its row was copied from): the row is
        // taken, else the table would show it selected (by its data key) but not find it to scroll to it
        const row = value ? (this._dataDtos.find((dto) => dto.uid === value.uid) ?? value) : undefined;
        this.selectedDataEvent = { source: 'programmatic', selectedDtos: row ? [row] : [] };
      }
    });
  }

  onGetTDataDtos(dataDtos: TDataSet[]) {
    const lastUid = this.lastKnownSelectedUid;
    this.selectedDataEvent = { source: 'programmatic', selectedDtos: [] };
    this._dataDtos = dataDtos;

    const newSelectedDataDto = this._dataDtos.find((dto) => dto.uid === lastUid);
    this.setSelectedUid(newSelectedDataDto?.uid);

    // setTimeout(() => {
    this.selectedDataEvent = { source: 'programmatic', selectedDtos: newSelectedDataDto ? [newSelectedDataDto] : [] };
    // }, 400);

    this._isMainTableLoading = false;
  }

  onMainTableSelectionChange(event: SelectedDtosEvent<TDataSet> | null) {
    if (event == null || event.selectedDtos.length == 0) {
      this.setSelectedUid(undefined);
      this.mainTableSelectedRowChanged.emit(null);
      this.selectedDataEvent = { source: 'user', selectedDtos: [] };
      return;
    } else {
      const selectedDto = event.selectedDtos[0];
      this.setSelectedUid(selectedDto.uid);
      this.mainTableSelectedRowChanged.emit(selectedDto);
      this.selectedDataEvent = { source: 'user', selectedDtos: [selectedDto] };
    }
  }

  // the details of another row start from the top; the same row (e.g. after a refresh) keeps the scroll of its details
  private setSelectedUid(uid: string | undefined) {
    if (this.lastKnownSelectedUid === uid) return;
    this.lastKnownSelectedUid = uid;
    untracked(this.detailsTable)?.scrollToTop();
  }

  onRefreshRequested() {
    this.refreshRequested.emit();
  }

  onMainTableExpandCallback(event: TDataSet) {
    this.mainTableExpandCallback.emit(event);
  }

  onMainTableMultiHeaderActionRequested(event: string) {
    this.mainTableMultiHeaderActionRequested.emit(event);
  }

  onDetailsTableMultiHeaderActionRequested(event: string) {
    this.detailsTableMultiHeaderActionRequested.emit(event);
  }

  onMainTableRowExpandChange(event: TDataSet) {
    this.mainTableRowExpandChange.emit(event);
  }

  /** Double click on the gutter restores the default panel sizes (and the saved ones). */
  onSplitterDoubleClick(event: MouseEvent, splitter: Splitter, defaultSizes: number[]) {
    resetSplitterSizes(event, splitter, defaultSizes);
  }
}
