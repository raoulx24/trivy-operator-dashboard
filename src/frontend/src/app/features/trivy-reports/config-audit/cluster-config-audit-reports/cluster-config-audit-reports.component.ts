import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';

import { ClusterConfigAuditReportDto } from '@api/models/cluster-config-audit-report-dto';
import { ClusterConfigAuditReportService } from '@api/services/cluster-config-audit-report.service';
import { GenericMasterDetailComponent } from '@shared/ui/generic-master-detail/generic-master-detail.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import {
  configAuditReportColumns,
  configAuditReportComparedTableColumns,
  configAuditReportCompareSearchSpec,
  configAuditReportDetailColumns,
} from '../config-audit-reports.constants';

import { SecurityAssessmentReportDetailDto } from '@api/models/security-assessment-report-detail-dto';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { ClusteredScopedTrivyReportDataPageBase } from '@shared/abstracts/pages/clustered-scoped-trivy-report-data-page-base';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { TrivyReportsCompareDialogComponent } from '@shared/ui/trivy-reports-compare-dialog/trivy-reports-compare-dialog.component';
import { ReportSearchSpec } from '@shared/utils/report-search.utils';

@Component({
  selector: 'app-cluster-config-audit-reports',
  standalone: true,
  imports: [
    SearchBoxComponent,
    PillButtonComponent,
    GenericMasterDetailComponent,
    PageToolbarComponent,
    ToolbarDirective,
    TrivyReportsCompareDialogComponent,
  ],
  templateUrl: './cluster-config-audit-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './cluster-config-audit-reports.component.scss',
})
export class ClusterConfigAuditReportsComponent
  extends ClusteredScopedTrivyReportDataPageBase<ClusterConfigAuditReportDto, SecurityAssessmentReportDetailDto>
  implements OnInit
{
  protected override detailedPageRoute: string = 'cluster-config-audit-reports-detailed';
  protected friendlyReportName: string = 'Cluster Config Audit Reports';

  mainTableColumns: TrivyTableColumn[] = [...configAuditReportColumns];

  detailsTableColumns: TrivyTableColumn[] = [...configAuditReportDetailColumns];

  comparedTableColumns: TrivyTableColumn[] = [...configAuditReportComparedTableColumns];
  protected readonly compareSearchSpec = configAuditReportCompareSearchSpec;

  private readonly dataDtoService = inject(ClusterConfigAuditReportService);

  protected override dataDtosLoader = () =>
    this.dataDtoService.getClusterConfigAuditReportDtos({ excludedSeverities: this.toolbarQuery().excludedSeverities });

  protected override readonly toolbarStateKey = 'Cluster Config Audit Reports';

  // the security assessments have no unknown counter
  protected override readonly toolbarSeverityIdsAvailable = [0, 1, 2, 3];

  // the search: the resource and its kind, the check ids and the check titles
  protected override readonly searchSpec: ReportSearchSpec<
    ClusterConfigAuditReportDto,
    SecurityAssessmentReportDetailDto
  > = {
    reportTexts: (dto) => [dto.resourceName, dto.resourceKind],
    details: (dto) => dto.details,
    detailTexts: (detail) => [detail.checkId, detail.title],
  };

  ngOnInit() {
    this.initialize();
  }
}
