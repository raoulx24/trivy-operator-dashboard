import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { TagModule } from 'primeng/tag';

import { ImageOverviewDto } from '@api/models/image-overview-dto';
import { ImageSeveritiesDto } from '@api/models/image-severities-dto';
import { ImageOverviewService } from '@api/services/image-overview.service';
import { injectLogger } from '@core/logging/inject-logger';
import { ImageUpdatesStateService } from '@core/state/image-updates-state.service';
import { IconComponent } from '@shared/ui/icon/icon.component';
import { MeterGroupComponent } from '@shared/ui/meter-group/meter-group.component';
import { MeterGroupSegment } from '@shared/ui/meter-group/meter-group.types';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { TrivyBoxComponent } from '@shared/ui/trivy-box/trivy-box.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { ImageUpdateUtils } from '@shared/utils/image-update.utils';
import { SeverityUtils } from '@shared/utils/severity.utils';
import { SeverityCssStyleByIdPipe } from '../../pipes/severity-css-style-by-id.pipe';
import { imageOsTag } from './image-overview-os';
import { ImageOverviewDelta, ImageOverviewPage, ImageOverviewTag, ImageOverviewWorkloadRow } from './image-overview.types';

const DAY_MS = 86_400_000;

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
    PopoverDirective,
    TrivyBoxComponent,
    TrivyTableComponent,
    SeverityCssStyleByIdPipe,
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

  readonly imageDigest = input<string | undefined>();

  protected readonly data = signal<ImageOverviewDto | undefined>(undefined);
  protected readonly isLoading = signal<boolean>(false);
  protected readonly today = signal<number>(Date.now());

  protected readonly imageNameAndTag = computed(() => {
    const dto = this.data();
    return dto ? `${dto.imageName}:${dto.imageTag}` : '';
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
        isOpenDisabled: !ca,
      };
    }),
  );

  protected readonly namespaceCount = computed(() => new Set(this.workloadRows().map((x) => x.namespaceName)).size);

  protected readonly workloadColumns: TrivyTableColumn[] = [
    { field: 'namespaceName', header: 'Namespace', isFilterable: true, isSortable: true, multiSelectType: 'namespaces', style: 'width: 25%', renderType: 'standard' },
    { field: 'kind', header: 'Kind', isFilterable: true, autoFilter: true, isSortable: true, style: 'width: 15%', renderType: 'standard' },
    { field: 'name', header: 'Name', isFilterable: true, isSortable: true, style: 'width: 30%', renderType: 'standard' },
    { field: 'critical', header: 'Config audit', isFilterable: false, isSortable: false, extraFields: ['high', 'medium', 'low'], style: 'width: 12rem', renderType: 'severityMultiTags' },
    { field: 'openConfigAudit', header: 'Open', isFilterable: false, isSortable: false, actionSvgIcon: 'assignment', actionTitle: 'Open the config audit report', actionDisabledField: 'isOpenDisabled', style: 'width: 5rem; text-align: center;', renderType: 'action' },
  ];

  // ---- the history line: the latest entry against the previous one and against the first one
  protected readonly historyVsPrevious = computed(() => {
    const history = this.data()?.vrHistory;
    return history?.previous ? this.deltas(history.latest, history.previous) : [];
  });

  protected readonly historyVsFirst = computed(() => {
    const history = this.data()?.vrHistory;
    return history && history.entries > 1 ? this.deltas(history.latest, history.first) : [];
  });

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

    navigator.clipboard?.writeText(digest).catch((err) => this.log.warn('Could not copy the digest.', { error: err, toast: false }));
  }

  protected openPage(page: ImageOverviewPage): void {
    const digest = this.data()?.imageDigest;
    if (!digest) return;

    this.openInNewTab({ page, digest });
  }

  protected onWorkloadAction(event: { row: ImageOverviewWorkloadRow; col: string }): void {
    if (event.col === 'openConfigAudit' && event.row.configAuditUid) {
      this.openInNewTab({ page: 'config-audit-reports', uid: event.row.configAuditUid });
    }
  }

  protected severityLabel(severityId: number): string {
    return SeverityUtils.getName(severityId).charAt(0);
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

  private deltas(latest: ImageSeveritiesDto, other: ImageSeveritiesDto): ImageOverviewDelta[] {
    return SEVERITIES.map((s) => ({ severityId: s.id, label: this.severityLabel(s.id), delta: latest[s.field] - other[s.field] })).filter(
      (x) => x.delta !== 0,
    );
  }
}
