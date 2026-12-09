import { ChangeDetectionStrategy, Component, computed, effect, inject, OnInit, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';

import { SelectModule } from '@openng/optimus-ui/select';

import { ClusterComplianceReportDetailDto } from '@api/models/cluster-compliance-report-detail-dto';
import { ClusterComplianceReportDto } from '@api/models/cluster-compliance-report-dto';
import { ClusterComplianceReportService } from '@api/services/cluster-compliance-report.service';
import { ToolbarPanelDirective } from '@core/layout/toolbar/toolbar-panel.directive';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { PersistenceService } from '@core/persistence/persistence.service';
import { DataPageBase } from '@shared/abstracts/pages/data-page-base';
import { CronPipe } from '@shared/pipes/cron.pipe';
import { FriendlyTimePipe } from '@shared/pipes/local-time.pipe';
import {
  PageToolbarFilterDirective,
  PageToolbarSubjectDirective,
} from '@shared/ui/page-toolbar/page-toolbar-slots.directive';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { pageToolbarDefaultSeverityIds } from '@shared/ui/page-toolbar/page-toolbar.types';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { ReportSearchUtils } from '@shared/utils/report-search.utils';
import { SeverityUtils } from '@shared/utils/severity.utils';

import { clusterComplianceReportDetailColumns } from '../cluster-compliance-reports.constants';

// a spec of the select of the toolbar: its title, with its name and its checks under it
interface ComplianceSpecOption {
  uid: string;
  title: string;
  name: string;
  checks: string;
  color: string;
}

const STATE_KEY_PREFIX = 'pageToolbar.Cluster Compliance Reports.';

// One compliance spec at a time (a select in the toolbar: the specs are few) and its controls in a full width table.
// The toolbar filters the controls here (the data is small): failed only, the severities, the search (id, name); the
// spec itself (description, platform, version, checks, cron...) is in the panel of the toolbar (the chevron).
// The spec, failed only and the severities are kept per page; the search is not.
@Component({
  selector: 'app-cluster-compliance-reports',
  standalone: true,
  imports: [
    SearchBoxComponent,
    FormsModule,
    SelectModule,
    FriendlyTimePipe,
    CronPipe,
    PageToolbarComponent,
    PageToolbarFilterDirective,
    PageToolbarSubjectDirective,
    PillButtonComponent,
    ToolbarDirective,
    ToolbarPanelDirective,
    TrivyTableComponent,
  ],
  templateUrl: './cluster-compliance-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './cluster-compliance-reports.component.scss',
})
export class ClusterComplianceReportsComponent extends DataPageBase<ClusterComplianceReportDto> implements OnInit {
  detailsTableColumns: TrivyTableColumn[] = [...clusterComplianceReportDetailColumns];

  private readonly dataDtoService = inject(ClusterComplianceReportService);
  private readonly persistence = inject(PersistenceService);

  protected readonly dataDtosLoader = () => this.dataDtoService.getClusterComplianceReportDtos();

  protected readonly specs = signal<ClusterComplianceReportDto[]>([]);
  protected readonly selectedSpecUid = signal<string | undefined>(
    this.persistence.getString(`${STATE_KEY_PREFIX}spec`) ?? undefined,
  );
  protected readonly failedOnly = signal<boolean>(
    this.persistence.getBoolean(`${STATE_KEY_PREFIX}failedOnly`) ?? false,
  );
  protected readonly severityIds = signal<number[]>(this.restoredSeverityIds());
  protected readonly search = signal<string>('');

  // the selected spec; the first one when the kept one is not there (anymore)
  protected readonly selectedSpec = computed<ClusterComplianceReportDto | undefined>(() => {
    const specs = this.specs();
    return specs.find((x) => x.uid === this.selectedSpecUid()) ?? specs[0];
  });

  protected readonly specOptions = computed<ComplianceSpecOption[]>(() =>
    this.specs().map((spec) => ({
      uid: spec.uid,
      title: spec.title || spec.name,
      name: spec.name,
      checks: `${spec.totalFailCount} failed · ${spec.totalPassCount} passed`,
      color: SeverityUtils.getCssColor(this.mostSevereId(spec)),
    })),
  );

  // the controls of the spec the toolbar keeps
  protected readonly visibleDetails = computed<ClusterComplianceReportDetailDto[]>(() => {
    const details = this.selectedSpec()?.details ?? [];
    const failedOnly = this.failedOnly();
    const severityIds = this.severityIds();
    const term = ReportSearchUtils.normalize(this.search());

    return details.filter(
      (detail) =>
        (!failedOnly || (detail.totalFail ?? 0) > 0) &&
        severityIds.includes(detail.severityId) &&
        (!term || ReportSearchUtils.textsMatch([detail.id, detail.name], term)),
    );
  });

  constructor() {
    super();

    effect(() => {
      const uid = this.selectedSpecUid();
      const failedOnly = this.failedOnly();
      const severityIds = this.severityIds();
      untracked(() => {
        if (uid) this.persistence.setString(`${STATE_KEY_PREFIX}spec`, uid);
        this.persistence.setBoolean(`${STATE_KEY_PREFIX}failedOnly`, failedOnly);
        this.persistence.setObject(`${STATE_KEY_PREFIX}severities`, severityIds);
      });
    });
  }

  ngOnInit() {
    this.initialize();
  }

  protected override onGetDataDtos(dtos: ClusterComplianceReportDto[]): void {
    super.onGetDataDtos(dtos);
    this.specs.set([...dtos].sort((a, b) => (a.title || a.name).localeCompare(b.title || b.name)));
  }

  protected toggleFailedOnly() {
    this.failedOnly.set(!this.failedOnly());
  }

  getHostname(urlString: string): string | undefined {
    try {
      return new URL(urlString).hostname;
    } catch (error) {
      this.log.warn('Invalid URL.', { data: urlString, error, toast: false });
      return undefined;
    }
  }

  // the color of a spec in the select: its most severe failed control (none: the color of "none")
  private mostSevereId(spec: ClusterComplianceReportDto): number {
    if (spec.criticalCount > 0) return 0;
    if (spec.highCount > 0) return 1;
    if (spec.mediumCount > 0) return 2;
    if (spec.lowCount > 0) return 3;
    return 5;
  }

  private restoredSeverityIds(): number[] {
    const all = [0, 1, 2, 3, 4];
    const saved = this.persistence.getObject<unknown>(`${STATE_KEY_PREFIX}severities`);
    const restored = Array.isArray(saved)
      ? saved.filter((x): x is number => typeof x === 'number' && all.includes(x))
      : [];
    return restored.length ? restored : [...pageToolbarDefaultSeverityIds];
  }
}
