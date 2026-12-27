import { computed, effect, inject, signal, untracked } from '@angular/core';
import { NewTabNavigationService } from '@core/services/new-tab-navigation.service';
import { PairedOptionsDto } from '@shared/ui/paired-options-selector/paired-options-selector.types';
import { Observable } from 'rxjs';
import { TrivyReport, TrivyReportDetail } from '../types/trivy-report';
import { DataPageBase } from './data-page-base';

import { PersistenceService } from '@core/persistence/persistence.service';
import { PageToolbarAction, pageToolbarDefaultSeverityIds } from '@shared/ui/page-toolbar/page-toolbar.types';
import { ReportSearchSpec, ReportSearchUtils } from '@shared/utils/report-search.utils';

export abstract class TrivyReportDataPageBase<
  TTrivyReport extends TrivyReport<TTrivyReportDetail>,
  TTrivyReportDetail extends TrivyReportDetail,
> extends DataPageBase<TTrivyReport> {}

// what the toolbar of a report page asks the backend for (the generated API params of the report endpoints)
export interface ReportToolbarQuery {
  namespaceNames?: string[];
  excludedSeverities?: string;
}

export abstract class TrivyReportMasterDetailDataPageBase<
  TTrivyReport extends TrivyReport<TTrivyReportDetail>,
  TTrivyReportDetail extends TrivyReportDetail,
> extends TrivyReportDataPageBase<TTrivyReport, TTrivyReportDetail> {
  selectedTrivyReportDto: TTrivyReport | null = null;

  protected compareNamespacedImageDtos?: PairedOptionsDto[];
  protected isTrivyReportsCompareVisible = signal<boolean>(false);
  protected compareFirstSelectedId?: string;

  protected abstract detailedPageRoute: string;

  protected abstract friendlyReportName: string;

  private readonly newTab = inject(NewTabNavigationService);

  // --- the toolbar of the page (PageToolbarComponent in the nav bar) ---
  // The namespaces and the severities are sent to the backend (it returns the reports "as if" Trivy only knew them) and
  // kept per page (the persistence of the home page); the search is applied here, on the loaded reports, and never kept.

  // the severities the page offers (the security assessments have no unknown counter); all = no severity filter
  protected readonly toolbarSeverityIdsAvailable: number[] = [0, 1, 2, 3, 4];
  // null: no namespaces group (cluster scoped reports); else the namespaces that have reports (from the backend)
  protected readonly toolbarNamespaceOptions = signal<string[] | null>(null);
  protected readonly toolbarNamespaces = signal<string[]>([]);
  // critical and high until the user picks others (as on the home page)
  protected readonly toolbarSeverityIds = signal<number[]>([...pageToolbarDefaultSeverityIds]);
  protected readonly toolbarSearch = signal<string>('');

  // the columns of each severity in the main table, hidden while the severity is filtered out (its counters are "--")
  protected readonly severityColumnFields: Record<number, string[]> = {
    0: ['criticalCount'],
    1: ['highCount'],
    2: ['mediumCount'],
    3: ['lowCount'],
    4: ['unknownCount'],
  };
  protected readonly hiddenColumnFields = computed(() => {
    const severityIds = this.toolbarSeverityIds();
    return this.toolbarSeverityIdsAvailable
      .filter((id) => !severityIds.includes(id))
      .flatMap((id) => this.severityColumnFields[id] ?? []);
  });

  protected readonly toolbarActions: PageToolbarAction[] = [
    {
      id: 'goToDetailedPage',
      label: 'Detailed',
      icon: 'pi pi-external-link',
      title: 'Open the detailed view in a new tab',
    },
  ];

  // the reports shown: the loaded ones the search keeps (an array kept as is until the data or the search change, so the
  // table does not see a new input on every check)
  protected visibleDataDtos: TTrivyReport[] = [];
  // the details of the selected report that do not have the searched text are dimmed (see ReportSearchUtils)
  protected detailsRowDimmer?: (detail: TTrivyReportDetail) => boolean;

  // what the search looks in (the fields of the rows and of the details)
  protected abstract readonly searchSpec: ReportSearchSpec<TTrivyReport, TTrivyReportDetail>;
  // the key under which the toolbar filters of the page are kept
  protected abstract readonly toolbarStateKey: string;
  // the namespaces that have reports (namespaced pages only; cluster scoped pages have no namespaces group)
  protected activeNamespacesLoader?: () => Observable<string[]>;

  private readonly persistence = inject(PersistenceService);
  // the filters of the last request: a change of the toolbar reloads only when they really differ
  private lastQueryKey?: string;
  private isToolbarRestored = false;

  constructor() {
    super();

    // a change of the namespaces or of the severities: kept, and the reports are asked again
    effect(() => {
      const namespaces = this.toolbarNamespaces();
      const severityIds = this.toolbarSeverityIds();
      if (!this.isToolbarRestored) return;

      untracked(() => {
        this.persistence.setObject(this.toolbarKey('namespaces'), namespaces);
        this.persistence.setObject(this.toolbarKey('severities'), severityIds);
        if (this.queryKey() !== this.lastQueryKey) {
          this.getTableDataDtos();
        }
      });
    });

    // the search: applied to the loaded reports and to the details of the selected one
    effect(() => {
      this.toolbarSearch();
      untracked(() => this.applySearch());
    });
  }

  protected override initialize(): void {
    this.restoreToolbar();
    this.loadNamespaceOptions();

    super.initialize();
  }

  public override onRefreshRequested() {
    this.loadNamespaceOptions();

    super.onRefreshRequested();
  }

  protected override getTableDataDtos(): void {
    this.lastQueryKey = this.queryKey();

    super.getTableDataDtos();
  }

  protected override onGetDataDtos(dtos: TTrivyReport[]) {
    this.compareNamespacedImageDtos = [];

    super.onGetDataDtos(dtos);

    this.applySearch();
  }

  // the params of the report endpoint: the namespaces (none = all) and the severities left out (none = all)
  protected toolbarQuery(): ReportToolbarQuery {
    const namespaces = this.toolbarNamespaces();
    const severityIds = this.toolbarSeverityIds();
    const excluded = this.toolbarSeverityIdsAvailable.filter((id) => !severityIds.includes(id));

    return {
      namespaceNames: this.activeNamespacesLoader && namespaces.length ? namespaces : undefined,
      excludedSeverities: excluded.length ? excluded.join(',') : undefined,
    };
  }

  // the reports the search runs on (the aggregate pages keep their view dtos, not the dtos)
  protected searchSource(): TTrivyReport[] {
    return this.dataDtos;
  }

  protected applySearch() {
    this.visibleDataDtos = ReportSearchUtils.filterReports(this.searchSource(), this.searchSpec, this.toolbarSearch());
    this.updateDetailsRowDimmer();
  }

  protected onMainTableSelectedRowChanged(event: TTrivyReport | null) {
    this.selectedTrivyReportDto = event;
    this.updateDetailsRowDimmer();
  }

  private updateDetailsRowDimmer() {
    this.detailsRowDimmer = ReportSearchUtils.detailDimmer(
      this.searchSpec,
      this.selectedTrivyReportDto,
      this.toolbarSearch(),
    );
  }

  protected onToolbarActionRequested(action: string) {
    this.onMainTableMultiHeaderActionRequested(action);
  }

  protected hasSeverities(report: TTrivyReport): boolean {
    return (
      report.criticalCount > 0 ||
      report.highCount > 0 ||
      report.mediumCount > 0 ||
      report.lowCount > 0 ||
      (report.unknownCount ?? 0) > 0
    );
  }

  protected onMainTableMultiHeaderActionRequested(event: string) {
    switch (event) {
      case 'goToDetailedPage':
        this.goToDetailedPage();
        break;

      case 'Compare with...':
        this.goToComparePage();
        break;

      default:
        this.log.warn('Unhandled action.', { data: event, toast: false });
    }
  }

  private goToDetailedPage() {
    this.newTab.open([this.detailedPageRoute]);
  }

  private goToComparePage() {
    if (!this.selectedTrivyReportDto) return;
    if (!this.hasSeverities(this.selectedTrivyReportDto)) {
      this.log.info('Nothing to compare', {
        source: this.friendlyReportName,
        data: 'The selected item has no details, so there is nothing to compare...',
        toast: true,
      });

      return;
    }

    this.compareNamespacedImageDtos = this.prepareCompareDataDtos();
    this.compareFirstSelectedId = this.selectedTrivyReportDto.uid;
    this.isTrivyReportsCompareVisible.set(true);
  }

  protected abstract prepareCompareDataDtos(): PairedOptionsDto[];

  // --- toolbar state ---

  private toolbarKey(name: string): string {
    return `pageToolbar.${this.toolbarStateKey}.${name}`;
  }

  private queryKey(): string {
    return JSON.stringify(this.toolbarQuery());
  }

  // the kept filters (a severity the page does not offer is dropped; none left = the default, critical and high)
  private restoreToolbar() {
    const namespaces = this.persistence.getObject<unknown>(this.toolbarKey('namespaces'));
    if (Array.isArray(namespaces)) {
      this.toolbarNamespaces.set(namespaces.filter((x): x is string => typeof x === 'string'));
    }

    const severities = this.persistence.getObject<unknown>(this.toolbarKey('severities'));
    const available = this.toolbarSeverityIdsAvailable;
    const restored = Array.isArray(severities)
      ? severities.filter((x): x is number => typeof x === 'number' && available.includes(x))
      : [];
    this.toolbarSeverityIds.set(
      restored.length
        ? [...restored].sort((a, b) => a - b)
        : pageToolbarDefaultSeverityIds.filter((id) => available.includes(id)),
    );

    this.isToolbarRestored = true;
  }

  // the namespaces that have reports; a kept namespace that has none anymore is dropped (it would show nothing)
  private loadNamespaceOptions() {
    const loader = this.activeNamespacesLoader;
    if (!loader) return;

    loader().subscribe({
      next: (namespaces) => {
        const options = [...namespaces].sort();
        this.toolbarNamespaceOptions.set(options);

        const kept = this.toolbarNamespaces().filter((x) => options.includes(x));
        if (kept.length !== this.toolbarNamespaces().length) {
          this.toolbarNamespaces.set(kept);
        }
      },
      error: (err) => this.log.error('Error on getting the namespaces.', { error: err }),
    });
  }
}
