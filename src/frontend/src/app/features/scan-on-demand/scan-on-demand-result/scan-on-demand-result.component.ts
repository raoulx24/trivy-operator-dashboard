import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  model,
  output,
  signal,
  untracked,
} from '@angular/core';

import { HttpClient, HttpHeaders } from '@angular/common/http';
import { FormsModule } from '@angular/forms';
import { map, Observable } from 'rxjs';

import { SelectModule } from '@openng/optimus-ui/select';
import { TagModule } from '@openng/optimus-ui/tag';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';

import { OnDemandScanDto } from '@api/models/on-demand-scan-dto';
import { OnDemandScanResultDto } from '@api/models/on-demand-scan-result-dto';
import { ExposedSecretReportsService } from '@api/services/exposed-secret-reports.service';
import { SbomReportService } from '@api/services/sbom-report.service';
import { ScanOnDemandService } from '@api/services/scan-on-demand.service';
import { VulnerabilityReportsService } from '@api/services/vulnerability-reports.service';
import { ToolbarPanelDirective } from '@core/layout/toolbar/toolbar-panel.directive';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { injectLogger } from '@core/logging/inject-logger';
import {
  exposedSecretReportComparedTableColumns,
  exposedSecretReportCompareSearchSpec,
  exposedSecretReportDetailColumns,
} from '@features/trivy-reports/exposed-secrets/exposed-secret-reports.constants';
import {
  vulnerabilityReportComparedTableColumns,
  vulnerabilityReportCompareSearchSpec,
  vulnerabilityReportDetailColumns,
} from '@features/trivy-reports/vulnerability/vulnerability-reports.constants';
import { TrivyReportComparable, TrivyReportComparableDetail } from '@shared/abstracts/types/trivy-report';
import { FriendlyTimePipe } from '@shared/pipes/local-time.pipe';
import { SeverityCssStyleByIdPipe } from '@shared/pipes/severity-css-style-by-id.pipe';
import { VulnerabilityCountPipe } from '@shared/pipes/vulnerability-count.pipe';
import { GenericSbomComponent } from '@shared/ui/generic-sbom/generic-sbom.component';
import {
  genericSbomReportComparedColumns,
  genericSbomReportCompareSearchSpec,
} from '@shared/ui/generic-sbom/generic-sbom.constants';
import { GenericSbomReportDto } from '@shared/ui/generic-sbom/generic-sbom.types';
import { PageToolbarSubjectDirective } from '@shared/ui/page-toolbar/page-toolbar-slots.directive';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { PageToolbarAction, PageToolbarView } from '@shared/ui/page-toolbar/page-toolbar.types';
import { PairedOptionsDto } from '@shared/ui/paired-options-selector/paired-options-selector.types';
import { TrivyReportsCompareDialogComponent } from '@shared/ui/trivy-reports-compare-dialog/trivy-reports-compare-dialog.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { MultiHeaderAction, TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { CompareSearchSpec } from '@shared/utils/report-search.utils';

import {
  previousDigests,
  reportTypeLabel,
  scanReports,
  scanStateColor,
  shortDigest,
  shortImageName,
} from '../scan-on-demand.constants';

interface ResultTab {
  type: string;
  label: string;
  // requested but not produced by trivy-operator (or not requested at all, for an older result): not selectable
  isDisabled: boolean;
}

const TAB_ORDER = ['VulnerabilityReport', 'ExposedSecretReport', 'SbomReport'];

type CompareType = 'VulnerabilityReport' | 'ExposedSecretReport' | 'SbomReport';
type ComparableReport = TrivyReportComparable<TrivyReportComparableDetail>;

// where the right side of the compare comes from
type CompareSource = 'running' | 'scanned';

// one right-side option, whatever its source
interface CompareCandidate {
  // the option's id: the minimal dto's uid (running) or the digest (scanned)
  uid: string;
  // what to fetch
  digest: string;
  // running: namespace; scanned: image reference (e.g. docker.io/library/nginx:latest)
  firstOption: string;
  // running: image:tag; scanned: when it was scanned
  secondOption: string;
  // scanned: the short digest (in the list only)
  secondOptionDetail?: string;
  // for messages
  label: string;
}

// the fields the three grouped-by-image/minimal dtos have in common
interface RunningImageMinimalDto {
  uid: string;
  digest: string;
  namespaceNames: string[];
  imageName: string;
  imageTag: string;
}

// not 'Compare with...': generic-sbom handles that one itself (its own compare, among the cluster images)
const COMPARE_RUNNING_ACTION_LABEL = 'Compare with running...';
const COMPARE_SCANNED_ACTION_LABEL = 'Compare with scanned...';
const COMPARE_SOURCES: Record<string, CompareSource> = {
  [COMPARE_RUNNING_ACTION_LABEL]: 'running',
  [COMPARE_SCANNED_ACTION_LABEL]: 'scanned',
};

// the sbom exports, by action label: as on the SBOM page, but from the scan result (the image is not in the cluster)
const SBOM_EXPORTS: Record<string, { format: 'cyclonedx' | 'spdx'; contentType: 'json' | 'xml' }> = {
  'Export CycloneDX JSON': { format: 'cyclonedx', contentType: 'json' },
  'Export CycloneDX XML': { format: 'cyclonedx', contentType: 'xml' },
  'Export SPDX': { format: 'spdx', contentType: 'json' },
};

// e.g. docker.io/library/nginx:1.29, library/nginx -> nginx
const repositoryName = (image: string): string =>
  (image.split('/').pop() ?? image).split('@')[0].split(':')[0].toLowerCase();

// one scan result: its toolbar (in the nav bar: the scan switcher, one select button option per requested report type,
// the actions; the details of the scan in the panel of the toolbar) and the selected report
// the content of a report exists only while it is selected: the graph needs a visible container to lay out
@Component({
  selector: 'app-scan-on-demand-result',
  standalone: true,
  imports: [
    FormsModule,
    SelectModule,
    TagModule,
    PopoverDirective,
    PageToolbarComponent,
    PageToolbarSubjectDirective,
    ToolbarDirective,
    ToolbarPanelDirective,
    FriendlyTimePipe,
    SeverityCssStyleByIdPipe,
    VulnerabilityCountPipe,
    GenericSbomComponent,
    TrivyReportsCompareDialogComponent,
    TrivyTableComponent,
  ],
  templateUrl: './scan-on-demand-result.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block h-full' },
})
export class ScanOnDemandResultComponent {
  result = input.required<OnDemandScanResultDto>();
  // the scan the result came from (its requested types); undefined once that scan record expired
  scan = input<OnDemandScanDto | undefined>();

  // the scans list, for the switcher: its completed scans
  scans = input<OnDemandScanDto[]>([]);
  // false: re-scan and delete are greyed out (SCAN_ON_DEMAND_WRITE_POLICY), with the reason as their tooltip
  canChange = input<boolean>(true);
  changeDisabledReason = input<string | undefined>();

  // the digest of the completed scan picked in the switcher
  scanSelected = output<string>();
  allScansRequested = output<void>();
  rescanRequested = output<void>();
  deleteRequested = output<void>();

  // the actions of the toolbar
  protected readonly toolbarActions = computed<PageToolbarAction[]>(() => {
    const disabled = !this.canChange();
    const title = disabled ? this.changeDisabledReason() : undefined;
    return [
      { id: 'rescan', label: 'Re-scan', icon: 'pi pi-refresh', disabled, title },
      { id: 'delete', label: 'Delete', icon: 'pi pi-trash', disabled, title },
      { id: 'allScans', label: 'All scans', icon: 'pi pi-list', title: 'Back to all the scans' },
    ];
  });

  protected onToolbarAction(action: string) {
    switch (action) {
      case 'rescan':
        this.rescanRequested.emit();
        break;
      case 'delete':
        this.deleteRequested.emit();
        break;
      case 'allScans':
        this.allScansRequested.emit();
        break;
    }
  }

  private readonly vulnerabilityReportsService = inject(VulnerabilityReportsService);
  private readonly exposedSecretReportsService = inject(ExposedSecretReportsService);
  private readonly sbomReportService = inject(SbomReportService);
  private readonly scanOnDemandService = inject(ScanOnDemandService);
  private readonly http = inject(HttpClient);
  private readonly log = injectLogger('Scan on demand');

  readonly vulnerabilityColumns: TrivyTableColumn[] = [...vulnerabilityReportDetailColumns];
  readonly exposedSecretColumns: TrivyTableColumn[] = [...exposedSecretReportDetailColumns];
  // the header actions of the tables are pills: the two compares are one Compare pill with a menu, the exports one Export pill
  private readonly compareActions: MultiHeaderAction[] = [
    { label: COMPARE_RUNNING_ACTION_LABEL, icon: 'pi pi-copy', enabledIfDataLoaded: true, menu: 'Compare' },
    { label: COMPARE_SCANNED_ACTION_LABEL, icon: 'pi pi-copy', enabledIfDataLoaded: true, menu: 'Compare' },
  ];
  readonly tableActions: MultiHeaderAction[] = [...this.compareActions];
  readonly sbomActions: MultiHeaderAction[] = [
    ...this.compareActions,
    ...Object.keys(SBOM_EXPORTS).map((label) => ({
      label,
      icon: 'pi pi-file-export',
      enabledIfDataLoaded: true,
      menu: 'Export',
    })),
  ];

  // the generated contract marks the reports as always present; the backend sends null for the missing ones
  readonly vulnerabilityReport = computed(() => this.result().vulnerabilityReport ?? undefined);
  readonly exposedSecretReport = computed(() => this.result().exposedSecretReport ?? undefined);
  readonly sbomReport = computed<GenericSbomReportDto | undefined>(() => this.result().sbomReport ?? undefined);

  readonly tabs = computed<ResultTab[]>(() => {
    const present: Record<string, boolean> = {
      VulnerabilityReport: !!this.vulnerabilityReport(),
      ExposedSecretReport: !!this.exposedSecretReport(),
      SbomReport: !!this.sbomReport(),
    };
    const requested = this.scan()?.requestedReportTypes ?? TAB_ORDER.filter((x) => present[x]);

    return TAB_ORDER.filter((x) => requested.includes(x) || present[x]).map((type) => ({
      type,
      label: this.tabLabel(type),
      isDisabled: !present[type],
    }));
  });

  // the view of the toolbar: the report shown (one not produced can not be picked)
  protected readonly reportView = computed<PageToolbarView>(() => ({
    caption: 'Report',
    options: this.tabs().map((tab) => ({ id: tab.type, label: tab.label, disabled: tab.isDisabled })),
  }));

  readonly scanOptions = computed(() =>
    this.scans()
      .filter((x) => x.state === 'Completed' && !!x.imageDigest)
      .map((x) => ({
        id: x.id,
        digest: x.imageDigest as string,
        label: x.image,
        shortLabel: shortImageName(x.image),
        createdAt: x.createdAt,
        reports: scanReports(x),
        color: scanStateColor(x.state),
      })),
  );

  // the previous scan of the same image reference resolved another digest (a mutable tag): that digest
  readonly previousDigest = computed(() => previousDigests(this.scans()).get(this.result().lastScanId));

  // the tab shown; a model, so the page keeps it while this component is made again for another image
  readonly activeTab = model<string>(TAB_ORDER[0]);

  // #region compare: this result's report (fixed, left) with a running image's or another scan result's one (right),
  // fetched when selected
  readonly isCompareVisible = signal<boolean>(false);
  readonly compareType = signal<CompareType | undefined>(undefined);
  readonly compareSource = signal<CompareSource>('running');
  // scanned: the image first (wider: full references), then when / which digest
  readonly isCompareFirstSelectorLonger = computed(() => this.compareSource() === 'scanned');
  readonly compareFirstPlaceholder = computed(() =>
    this.compareSource() === 'scanned' ? 'Select image' : 'Select namespace',
  );
  readonly compareSecondPlaceholder = computed(() =>
    this.compareSource() === 'scanned' ? 'Select moment/digest' : 'Select image',
  );
  readonly compareOptions = signal<PairedOptionsDto[] | undefined>(undefined);
  readonly compareSecondId = signal<string | undefined>(undefined);
  readonly compareSecondDto = signal<ComparableReport | undefined>(undefined);
  private compareCandidates: CompareCandidate[] = [];
  private requestedSecondUid?: string;

  readonly compareFirstDto = computed<ComparableReport | undefined>(() => {
    switch (this.compareType()) {
      case 'VulnerabilityReport':
        return this.vulnerabilityReport();
      case 'ExposedSecretReport':
        return this.exposedSecretReport();
      case 'SbomReport':
        return this.sbomReport();
      default:
        return undefined;
    }
  });
  readonly compareFirstLabel = computed(() => `${this.result().image ?? this.result().digest} (scan on demand)`);
  readonly compareColumns = computed<TrivyTableColumn[]>(() => {
    switch (this.compareType()) {
      case 'VulnerabilityReport':
        return [...vulnerabilityReportComparedTableColumns];
      case 'ExposedSecretReport':
        return [...exposedSecretReportComparedTableColumns];
      case 'SbomReport':
        return [...genericSbomReportComparedColumns];
      default:
        return [];
    }
  });
  readonly compareSearchSpec = computed<CompareSearchSpec<any> | undefined>(() => {
    switch (this.compareType()) {
      case 'VulnerabilityReport':
        return vulnerabilityReportCompareSearchSpec;
      case 'ExposedSecretReport':
        return exposedSecretReportCompareSearchSpec;
      case 'SbomReport':
        return genericSbomReportCompareSearchSpec;
      default:
        return undefined;
    }
  });
  // also the prefix of the compared table's state key, so not the one of the reports pages
  readonly compareReportsName = computed(() => {
    const type = this.compareType();
    return type ? `Scan On Demand - ${reportTypeLabel(type)}` : '';
  });
  // #endregion

  constructor() {
    // the tabs changed (another result, or the same one with a reloaded scan record): the tab shown stays when the result
    // has that report, otherwise the first tab that has one; the tab shown is read untracked, so a tab switch does not
    // run this
    effect(() => {
      const tabs = this.tabs();
      const current = untracked(() => this.activeTab());
      if (tabs.some((x) => x.type === current && !x.isDisabled)) {
        return;
      }
      this.activeTab.set(tabs.find((x) => !x.isDisabled)?.type ?? TAB_ORDER[0]);
    });
  }

  onScanChange(id: string | undefined) {
    const option = this.scanOptions().find((x) => x.id === id);
    if (option) {
      this.scanSelected.emit(option.digest);
    }
  }

  onTabChange(value: string | number | undefined) {
    if (typeof value === 'string') {
      this.activeTab.set(value);
    }
  }

  // #region compare
  onTableAction(type: CompareType, action: string) {
    if (COMPARE_SOURCES[action]) {
      this.openCompare(type, COMPARE_SOURCES[action]);
    } else if (type === 'SbomReport' && SBOM_EXPORTS[action]) {
      this.exportSbom(SBOM_EXPORTS[action].format, SBOM_EXPORTS[action].contentType);
    }
  }

  // as text, so the file is what the backend wrote (json or xml)
  private exportSbom(format: 'cyclonedx' | 'spdx', contentType: 'json' | 'xml') {
    const result = this.result();
    const path =
      format === 'cyclonedx'
        ? ScanOnDemandService.GetOnDemandScanResultCycloneDxPath
        : ScanOnDemandService.GetOnDemandScanResultSpdxPath;
    const url = `${this.scanOnDemandService.rootUrl}${path.replace('{digest}', encodeURIComponent(result.digest))}`;
    const mimeType = contentType === 'xml' ? 'application/xml' : 'application/json';

    this.http.get(url, { headers: new HttpHeaders({ Accept: mimeType }), responseType: 'text' }).subscribe({
      next: (body) => {
        const link = document.createElement('a');
        link.href = window.URL.createObjectURL(new Blob([body], { type: mimeType }));
        link.download = `sbom_${format}_${shortImageName(result.image ?? result.digest)}.${contentType}`;
        link.click();
        window.URL.revokeObjectURL(link.href);
      },
      error: (error: unknown) => this.log.error('The SBOM could not be exported.', { error }),
    });
  }

  onCompareSecondRequested(uid: string) {
    // the compare asks again on every change while the ids differ (the sbom minimal uid is not the image dto's)
    if (uid === this.requestedSecondUid) {
      return;
    }

    const type = this.compareType();
    const candidate = this.compareCandidates.find((x) => x.uid === uid);
    if (!type || !candidate) {
      return;
    }

    this.requestedSecondUid = uid;
    this.loadCompareReport(type, this.compareSource(), candidate.digest).subscribe({
      next: (dto) => {
        if (this.requestedSecondUid === uid) {
          this.compareSecondDto.set(dto);
        }
      },
      error: (error: unknown) => {
        this.requestedSecondUid = undefined;
        this.log.error(`The ${reportTypeLabel(type)} of ${candidate.label} could not be loaded.`, { error });
      },
    });
  }

  private openCompare(type: CompareType, source: CompareSource) {
    this.compareType.set(type);
    this.compareSource.set(source);
    this.compareOptions.set(undefined);
    this.compareSecondId.set(undefined);
    this.compareSecondDto.set(undefined);
    this.compareCandidates = [];
    this.requestedSecondUid = undefined;

    if (source === 'scanned') {
      this.showCompare(type, this.scannedCandidates(type), this.scannedPreselection(type));
      return;
    }

    this.loadRunningCandidates(type).subscribe({
      next: (running) => {
        if (this.compareType() !== type || this.compareSource() !== 'running') {
          return;
        }

        // one row per namespace of an image (the same uid in each), as in the compare of the vulnerability reports
        const candidates = running.flatMap((x) =>
          x.namespaceNames.map((namespaceName) => ({
            uid: x.uid,
            digest: x.digest,
            firstOption: namespaceName,
            secondOption: `${x.imageName}:${x.imageTag}`,
            label: `${x.imageName}:${x.imageTag}`,
          })),
        );
        // best effort: the only running image of the same repository (e.g. nginx:1.29 scanned, nginx:1.27 running);
        // counted on the images, not on the rows (one per namespace)
        const repository = repositoryName(this.result().image ?? '');
        const sameRepository = running.filter((x) => repositoryName(x.imageName) === repository);

        this.showCompare(
          type,
          candidates,
          repository && sameRepository.length === 1 ? sameRepository[0].uid : undefined,
        );
      },
      error: (error: unknown) =>
        this.log.error(`The running images with ${reportTypeLabel(type)} could not be loaded.`, { error }),
    });
  }

  private showCompare(type: CompareType, candidates: CompareCandidate[], preselectedUid: string | undefined) {
    if (candidates.length === 0) {
      const what = this.compareSource() === 'running' ? 'running image' : 'other scan result';
      this.log.info(`No ${what} has ${reportTypeLabel(type)} to compare with.`, { toast: true });
      return;
    }

    this.compareCandidates = candidates;
    this.compareOptions.set(
      candidates.map((x) => ({
        uid: x.uid,
        firstOption: x.firstOption,
        secondOption: x.secondOption,
        secondOptionDetail: x.secondOptionDetail,
      })),
    );
    this.compareSecondId.set(preselectedUid);
    this.isCompareVisible.set(true);
  }

  // the other completed scans that produced the type, one per digest (its latest scan: the result holds its reports);
  // not the digest shown
  private scannedCandidates(type: CompareType): CompareCandidate[] {
    const latestByDigest = new Map<string, OnDemandScanDto>();

    for (const scan of this.scans()) {
      const digest = scan.imageDigest;
      if (
        scan.state !== 'Completed' ||
        !digest ||
        digest === this.result().digest ||
        !scan.producedReportTypes.includes(type)
      ) {
        continue;
      }
      const latest = latestByDigest.get(digest);
      if (!latest || Date.parse(scan.createdAt) > Date.parse(latest.createdAt)) {
        latestByDigest.set(digest, scan);
      }
    }

    return [...latestByDigest.values()].map((x) => {
      const digest = x.imageDigest as string;
      return {
        uid: digest,
        digest,
        firstOption: x.image,
        secondOption: new Date(x.finishedAt ?? x.createdAt).toLocaleString(),
        secondOptionDetail: shortDigest(digest),
        label: `${shortImageName(x.image)} @ ${shortDigest(digest)}`,
      };
    });
  }

  // the newest other digest of the same image reference (a mutable tag scanned again)
  private scannedPreselection(type: CompareType): string | undefined {
    const image = this.result().image;
    if (!image) {
      return undefined;
    }

    const digests = new Set(
      this.scannedCandidates(type)
        .filter((x) => x.firstOption === image)
        .map((x) => x.digest),
    );

    return (
      this.scans()
        .filter((x) => x.image === image && !!x.imageDigest && digests.has(x.imageDigest))
        .sort((a, b) => Date.parse(b.createdAt) - Date.parse(a.createdAt))[0]?.imageDigest ?? undefined
    );
  }

  private loadRunningCandidates(type: CompareType): Observable<RunningImageMinimalDto[]> {
    switch (type) {
      case 'VulnerabilityReport':
        return this.vulnerabilityReportsService.getVulnerabilityReportImageMinimalDtos();
      case 'ExposedSecretReport':
        return this.exposedSecretReportsService.getExposedSecretReportImageMinimalDtos();
      case 'SbomReport':
        return this.sbomReportService.getSbomReportImageMinimalDtos();
    }
  }

  private loadCompareReport(type: CompareType, source: CompareSource, digest: string): Observable<ComparableReport> {
    if (source === 'scanned') {
      return this.scanOnDemandService.getOnDemandScanResult({ digest }).pipe(
        map((result) => {
          const report =
            type === 'VulnerabilityReport'
              ? result.vulnerabilityReport
              : type === 'ExposedSecretReport'
                ? result.exposedSecretReport
                : result.sbomReport;
          if (!report) {
            throw new Error(`The scan result of ${digest} has no ${reportTypeLabel(type)}.`);
          }
          return report as ComparableReport;
        }),
      );
    }

    switch (type) {
      case 'VulnerabilityReport':
        return this.vulnerabilityReportsService.getVulnerabilityReportImageDtoByDigest({ digest });
      case 'ExposedSecretReport':
        return this.exposedSecretReportsService.getExposedSecretReportImageDtoByDigest({ digest });
      case 'SbomReport':
        return this.sbomReportService.getSbomReportImageDtoByDigest({ digest });
    }
  }
  // #endregion

  private tabLabel(type: string): string {
    const count =
      type === 'VulnerabilityReport'
        ? this.vulnerabilityReport()?.details.length
        : type === 'ExposedSecretReport'
          ? this.exposedSecretReport()?.details.length
          : this.sbomReport()?.details.length;

    return count === undefined ? reportTypeLabel(type) : `${reportTypeLabel(type)} ${count}`;
  }
}
