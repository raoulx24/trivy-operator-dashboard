import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ButtonModule } from '@openng/optimus-ui/button';
import { TagModule } from '@openng/optimus-ui/tag';

import { ImageOverviewDto } from '@api/models/image-overview-dto';
import { ImageSeveritiesDto } from '@api/models/image-severities-dto';
import { VulnerabilityReportsHistoryDetailDto } from '@api/models/vulnerability-reports-history-detail-dto';
import { ImageOverviewService } from '@api/services/image-overview.service';
import { injectLogger } from '@core/logging/inject-logger';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { ImageUpdatesStateService } from '@core/state/image-updates-state.service';
import { IconComponent } from '@shared/ui/icon/icon.component';
import { MeterGroupComponent } from '@shared/ui/meter-group/meter-group.component';
import { MeterGroupSegment } from '@shared/ui/meter-group/meter-group.types';
import { MiniBarChartComponent } from '@shared/ui/mini-bar-chart/mini-bar-chart.component';
import { ChartTipDirective } from '@shared/ui/popover/chart-tip.directive';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { TrivyBoxComponent } from '@shared/ui/trivy-box/trivy-box.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { ImageUpdateUtils } from '@shared/utils/image-update.utils';
import { SeverityUtils } from '@shared/utils/severity.utils';
import { SeverityCssStyleByIdPipe } from '../../pipes/severity-css-style-by-id.pipe';
import { SeverityDifCssStyleByIdPipe } from '../../pipes/severity-dif-css-style-by-id.pipe';
import { imageOsTag } from './image-overview-os';
import {
  ImageOverviewHistory,
  ImageOverviewPage,
  ImageOverviewTag,
  ImageOverviewWorkloadRow,
} from './image-overview.types';

const DAY_MS = 86_400_000;

// the colors of the largest ecosystems of the SBOM meter, in order (theme vars)
const ECOSYSTEM_COLORS: readonly string[] = [
  'var(--tod-sbom-ecosystem-1)',
  'var(--tod-sbom-ecosystem-2)',
  'var(--tod-sbom-ecosystem-3)',
  'var(--tod-sbom-ecosystem-4)',
];

// the purl type as shown; "none" is the bucket of the components without a purl
function ecosystemLabel(name: string): string {
  return name === 'none' ? 'no purl' : name;
}
// px: a row of the workloads table (the default of the table, 39, and its padding, 8), and its header
const WORKLOAD_ROW_HEIGHT = 47;
const WORKLOADS_HEADER_HEIGHT = 52;

// the severities of the findings, in order (the ids of SeverityUtils)
const SEVERITIES: ReadonlyArray<{ id: number; field: keyof ImageSeveritiesDto }> = [
  { id: 0, field: 'critical' },
  { id: 1, field: 'high' },
  { id: 2, field: 'medium' },
  { id: 3, field: 'low' },
  { id: 4, field: 'unknown' },
];

// the overview of an image (a digest): the image (its tags and the findings meters), its reports, where it runs and its
// vulnerability history. Units: Trivy findings (a vulnerability in a package is one finding), as the report pages show.
@Component({
  selector: 'app-image-overview',
  imports: [
    NgTemplateOutlet,
    ButtonModule,
    TagModule,
    IconComponent,
    MeterGroupComponent,
    MiniBarChartComponent,
    PopoverDirective,
    ChartTipDirective,
    TrivyBoxComponent,
    TrivyTableComponent,
    SeverityCssStyleByIdPipe,
    SeverityDifCssStyleByIdPipe,
  ],
  templateUrl: './image-overview.component.html',
  styleUrl: './image-overview.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImageOverviewComponent {
  private readonly log = injectLogger('Image overview');
  private readonly service = inject(ImageOverviewService);
  private readonly router = inject(Router);
  private readonly imageUpdates = inject(ImageUpdatesStateService);
  private readonly mainAppInit = inject(MainAppInitService);

  readonly imageDigest = input<string | undefined>();

  protected readonly data = signal<ImageOverviewDto | undefined>(undefined);
  protected readonly isLoading = signal<boolean>(false);
  protected readonly today = signal<number>(Date.now());

  protected readonly imageNameAndTag = computed(() => {
    const dto = this.data();
    return dto ? `${dto.imageName}:${dto.imageTag}` : '';
  });

  // the digest as seen: "sha256:" and the first 12 characters (the popover and the copy have all of it)
  protected readonly shortDigest = computed(() => {
    const digest = this.data()?.imageDigest ?? '';
    const colon = digest.indexOf(':');
    return digest.length > colon + 13 ? `${digest.slice(0, colon + 13)}…` : digest;
  });

  protected readonly imageFull = computed(() => {
    const dto = this.data();
    return dto ? `${dto.imageRegistry}/${dto.imageName}:${dto.imageTag}` : '';
  });

  protected readonly osText = computed(() => {
    const os = this.data()?.os;
    return os ? [os.family, os.name].filter(Boolean).join(' ') : '';
  });

  // ---- the tags of the image box: OS, KEV/EUVD, Update, Running
  protected readonly tags = computed<ImageOverviewTag[]>(() => {
    const dto = this.data();
    if (!dto) return [];

    const tags: ImageOverviewTag[] = [];
    const today = this.today();

    const osTag = imageOsTag(dto.os, today);
    if (osTag) tags.push(osTag);

    const knownExploited = dto.vulnerabilityReport?.knownExploited ?? 0;
    if (knownExploited > 0) {
      tags.push({
        label: `KEV/EUVD · ${knownExploited}`,
        color: `var(--p-${SeverityUtils.getColor(0)}-500)`,
        isDisagreement: false,
        tip: 'Findings whose CVE is listed as known exploited (KEV or EUVD)',
        open: () => this.openPage('vulnerability-reports'),
      });
    }

    const update = this.imageUpdates.updateOf(dto.imageDigest);
    if (update) {
      tags.push({
        label: 'Update',
        color: 'var(--p-sky-500)',
        isDisagreement: false,
        tip: ImageUpdateUtils.describe(update),
        open: () => this.openPage('image-updates'),
      });
    }

    const running = dto.running;
    if (running) {
      const days = Math.max(0, Math.floor((today - Date.parse(running.firstSeenAt)) / DAY_MS));
      const firstSeen = running.firstSeenAt.slice(0, 10);
      tags.push({
        label: `Running ${running.isLowerBound ? '≥ ' : ''}${days} ${days === 1 ? 'day' : 'days'}`,
        color: 'var(--p-gray-500)',
        isDisagreement: false,
        tip: running.isLowerBound
          ? `First seen in the cluster on ${firstSeen}, when the recording started: it may run since before`
          : `First seen in the cluster on ${firstSeen}`,
      });
    }

    return tags;
  });

  // ---- the meters of the image box (findings): all of them, and the fixable ones of all of them
  protected readonly vulnerabilityTotal = computed(() => this.sum(this.data()?.vulnerabilityReport?.total));
  protected readonly fixableTotal = computed(() => this.sum(this.data()?.vulnerabilityReport?.fixable));
  protected readonly vulnerabilitySegments = computed(() => this.segments(this.data()?.vulnerabilityReport?.total));
  protected readonly fixableSegments = computed(() => this.segments(this.data()?.vulnerabilityReport?.fixable));
  protected readonly secretSegments = computed(() => this.segments(this.data()?.exposedSecretReport));

  // ---- the SBOM card (components): the largest four ecosystems, then the rest as one segment
  protected readonly ecosystemSegments = computed<MeterGroupSegment[]>(() => {
    const ecosystems = this.data()?.sbomReport?.ecosystems ?? [];
    const shown = ecosystems.slice(0, ECOSYSTEM_COLORS.length);
    const rest = ecosystems.slice(ECOSYSTEM_COLORS.length).reduce((sum, x) => sum + x.components, 0);

    return [
      ...shown.map((x, i) => ({ label: ecosystemLabel(x.name), value: x.components, color: ECOSYSTEM_COLORS[i] })),
      ...(rest > 0 ? [{ label: 'other', value: rest, color: 'var(--tod-sbom-ecosystem-other)' }] : []),
    ];
  });

  // "deb 142 · npm 51 · other 19": the meter is thin, so its values are written under it
  protected readonly ecosystemLegend = computed(() =>
    this.ecosystemSegments()
      .map((x) => `${x.label} ${x.value}`)
      .join(' · '),
  );

  // "Most depended on: openssl 3.0.11 (used by 14) · 9 without a license"
  protected readonly sbomFacts = computed(() => {
    const sbom = this.data()?.sbomReport;
    if (!sbom) return '';

    const hub = sbom.mostDependedOn;
    return [
      hub ? `Most depended on: ${hub.name}${hub.version ? ' ' + hub.version : ''} (used by ${hub.usedBy})` : '',
      sbom.withoutLicense > 0 ? `${sbom.withoutLicense} without a license` : '',
    ]
      .filter(Boolean)
      .join(' · ');
  });

  // the days of the history chart, as the history page (its max age): all highlighted. A history page opened in this tab
  // (its shared chart settings) wins over them, as on that page
  protected readonly historyDays = computed(() => this.mainAppInit.backendSettingsDto().vrHistoryMaxAgeDays);

  // ---- the vulnerability history, inferred from its snapshots (the oldest first)
  protected readonly vrHistory = computed<ImageOverviewHistory | null>(() => {
    const details = this.data()?.vrHistory?.details ?? [];
    if (!details.length) return null;

    const sorted = [...details].sort((a, b) => a.moment.localeCompare(b.moment));
    const isDrift = (d: VulnerabilityReportsHistoryDetailDto) =>
      d.addedCount.some((v) => v > 0) || d.droppedCount.some((v) => v > 0);
    const drifts = sorted.filter(isDrift);
    const last = drifts.at(-1);
    const sum = (rows: number[][]) => this.severityIds.map((id) => rows.reduce((acc, row) => acc + (row[id] ?? 0), 0));

    return {
      entries: sorted.length,
      firstSeenAt: sorted[0].moment,
      lastDrift: last ? { moment: last.moment, drift: { added: last.addedCount, dropped: last.droppedCount } } : null,
      drifts: drifts.length,
      allDrifts: {
        added: sum(drifts.map((d) => d.addedCount)),
        dropped: sum(drifts.map((d) => d.droppedCount)),
      },
      chart: sorted.map((d) => ({ moment: d.moment, addedCount: d.addedCount, droppedCount: d.droppedCount })),
    };
  });

  // ---- the report cards
  protected readonly severityIds = SEVERITIES.map((x) => x.id);
  // an exposed secret has no unknown severity
  protected readonly secretSeverityIds = [0, 1, 2, 3];

  // ---- Where it runs
  protected readonly workloadRows = computed<ImageOverviewWorkloadRow[]>(() =>
    (this.data()?.workloads ?? []).map((w) => {
      const ca = w.configAudit ?? null;
      return {
        namespaceName: w.namespaceName,
        kind: w.kind,
        name: w.name,
        critical: ca?.severities.critical ?? null,
        high: ca?.severities.high ?? null,
        medium: ca?.severities.medium ?? null,
        low: ca?.severities.low ?? null,
        configAuditUid: ca?.uid ?? null,
        isVulnerabilityReportDisabled: !w.inVulnerabilityReport,
        isExposedSecretReportDisabled: !w.inExposedSecretReport,
        isSbomReportDisabled: !w.inSbomReport,
        isConfigAuditDisabled: !ca,
      };
    }),
  );

  // the box of the table: at most 5 rows; the header of the table is estimated (not measured)
  protected readonly workloadsBoxHeight = computed(
    () => WORKLOADS_HEADER_HEIGHT + Math.min(5, Math.max(1, this.workloadRows().length)) * WORKLOAD_ROW_HEIGHT,
  );

  protected readonly namespaceCount = computed(() => new Set(this.workloadRows().map((x) => x.namespaceName)).size);

  protected readonly workloadColumns: TrivyTableColumn[] = [
    {
      field: 'namespaceName',
      header: 'Namespace',
      isFilterable: true,
      isSortable: true,
      multiSelectType: 'namespaces',
      style: 'width: 25%',
      renderType: 'standard',
    },
    {
      field: 'kind',
      header: 'Kind',
      isFilterable: true,
      autoFilter: true,
      isSortable: true,
      style: 'width: 15%',
      renderType: 'standard',
    },
    {
      field: 'name',
      header: 'Name',
      isFilterable: true,
      isSortable: true,
      style: 'width: 30%',
      renderType: 'standard',
    },
    {
      field: 'openVulnerabilityReport',
      header: 'VR',
      isFilterable: false,
      isSortable: false,
      actionSvgIcon: 'security',
      actionTitle: 'Open the vulnerability report',
      actionDisabledField: 'isVulnerabilityReportDisabled',
      style: 'width: 4rem; text-align: center;',
      renderType: 'action',
    },
    {
      field: 'openExposedSecretReport',
      header: 'ES',
      isFilterable: false,
      isSortable: false,
      actionSvgIcon: 'key_off',
      actionTitle: 'Open the exposed secret report',
      actionDisabledField: 'isExposedSecretReportDisabled',
      style: 'width: 4rem; text-align: center;',
      renderType: 'action',
    },
    {
      field: 'openSbomReport',
      header: 'SBOM',
      isFilterable: false,
      isSortable: false,
      actionSvgIcon: 'graph_3',
      actionTitle: 'Open the SBOM report',
      actionDisabledField: 'isSbomReportDisabled',
      style: 'width: 4rem; text-align: center;',
      renderType: 'action',
    },
    {
      field: 'openConfigAudit',
      header: 'CAR',
      isFilterable: false,
      isSortable: false,
      actionSvgIcon: 'assignment',
      actionTitle: 'Open the config audit report',
      actionDisabledField: 'isConfigAuditDisabled',
      style: 'width: 4rem; text-align: center;',
      renderType: 'action',
    },
    {
      field: 'critical',
      header: 'Config audit',
      isFilterable: false,
      isSortable: false,
      extraFields: ['high', 'medium', 'low'],
      style: 'width: 12rem',
      renderType: 'severityMultiTags',
    },
  ];

  constructor() {
    this.imageUpdates.ensureLoaded();

    effect(() => {
      const digest = this.imageDigest();
      this.data.set(undefined);
      if (digest) this.load(digest);
    });
  }

  protected copyDigest(): void {
    const digest = this.data()?.imageDigest;
    if (!digest) return;

    navigator.clipboard
      ?.writeText(digest)
      .catch((err) => this.log.warn('Could not copy the digest.', { error: err, toast: false }));
  }

  protected openPage(page: ImageOverviewPage): void {
    const digest = this.data()?.imageDigest;
    if (!digest) return;

    this.openInNewTab({ page, digest });
  }

  protected onWorkloadAction(event: { row: ImageOverviewWorkloadRow; col: string }): void {
    switch (event.col) {
      case 'openVulnerabilityReport':
        this.openPage('vulnerability-reports');
        break;
      case 'openExposedSecretReport':
        this.openPage('exposed-secret-reports');
        break;
      case 'openSbomReport':
        this.openPage('sbom-reports');
        break;
      case 'openConfigAudit':
        if (event.row.configAuditUid)
          this.openInNewTab({ page: 'config-audit-reports', uid: event.row.configAuditUid });
        break;
    }
  }

  private load(digest: string): void {
    this.isLoading.set(true);
    this.today.set(Date.now());
    this.service.getImageOverviewByDigestNamespace({ digest }).subscribe({
      next: (dto) => {
        this.data.set(dto);
        this.isLoading.set(false);
      },
      error: (err) => {
        this.isLoading.set(false);
        this.log.error('Failed to load the image overview.', { error: err, toast: false });
      },
    });
  }

  private openInNewTab(queryParams: Record<string, string>): void {
    const url = this.router.serializeUrl(this.router.createUrlTree(['/open-trivy-rep'], { queryParams }));
    window.open(url, '_blank');
  }

  private sum(dto: ImageSeveritiesDto | null | undefined): number {
    return dto ? SEVERITIES.reduce((total, s) => total + dto[s.field], 0) : 0;
  }

  private segments(dto: ImageSeveritiesDto | null | undefined): MeterGroupSegment[] {
    if (!dto) return [];

    return SEVERITIES.filter((s) => dto[s.field] > 0).map((s) => ({
      label: SeverityUtils.getCapitalizedName(s.id),
      value: dto[s.field],
      color: `var(--p-${SeverityUtils.getColor(s.id)}-500)`,
      textColor: SeverityUtils.getColor(s.id) === 'yellow' ? '#222' : '#fff',
    }));
  }
}
