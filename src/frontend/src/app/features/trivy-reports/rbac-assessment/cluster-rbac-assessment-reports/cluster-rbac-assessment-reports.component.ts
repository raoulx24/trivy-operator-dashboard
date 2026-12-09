import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';

import { ClusterRbacAssessmentReportDto } from '@api/models/cluster-rbac-assessment-report-dto';
import { SecurityAssessmentReportDetailDto } from '@api/models/security-assessment-report-detail-dto';
import { ClusterRbacAssessmentReportService } from '@api/services/cluster-rbac-assessment-report.service';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { ClusteredScopedTrivyReportDataPageBase } from '@shared/abstracts/pages/clustered-scoped-trivy-report-data-page-base';
import { GenericMasterDetailComponent } from '@shared/ui/generic-master-detail/generic-master-detail.component';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { TrivyReportsCompareDialogComponent } from '@shared/ui/trivy-reports-compare-dialog/trivy-reports-compare-dialog.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { ReportSearchSpec } from '@shared/utils/report-search.utils';
import {
  rbacAssessmentReportColumns,
  rbacAssessmentReportComparedTableColumns,
  rbacAssessmentReportCompareSearchSpec,
  rbacAssessmentReportDetailColumns,
} from '../rbac-assessment-reports.constants';

@Component({
  selector: 'app-cluster-rbac-assessment-reports',
  standalone: true,
  imports: [
    SearchBoxComponent,
    PillButtonComponent,
    GenericMasterDetailComponent,
    PageToolbarComponent,
    ToolbarDirective,
    TrivyReportsCompareDialogComponent,
  ],
  templateUrl: './cluster-rbac-assessment-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './cluster-rbac-assessment-reports.component.scss',
})
export class ClusterRbacAssessmentReportsComponent
  extends ClusteredScopedTrivyReportDataPageBase<ClusterRbacAssessmentReportDto, SecurityAssessmentReportDetailDto>
  implements OnInit
{
  protected detailedPageRoute: string = 'cluster-rbac-assessment-reports-detailed';
  protected friendlyReportName: string = 'Cluster RBAC Assessment Reports';

  mainTableColumns: TrivyTableColumn[] = [...rbacAssessmentReportColumns];

  detailsTableColumns: TrivyTableColumn[] = [...rbacAssessmentReportDetailColumns];

  comparedTableColumns: TrivyTableColumn[] = [...rbacAssessmentReportComparedTableColumns];
  protected readonly compareSearchSpec = rbacAssessmentReportCompareSearchSpec;

  private readonly dataDtoService = inject(ClusterRbacAssessmentReportService);

  protected override dataDtosLoader = () =>
    this.dataDtoService.getClusterRbacAssessmentReportDtos({
      excludedSeverities: this.toolbarQuery().excludedSeverities,
    });

  protected override readonly toolbarStateKey = 'Cluster RBAC Assessment Reports';

  // the security assessments have no unknown counter
  protected override readonly toolbarSeverityIdsAvailable = [0, 1, 2, 3];

  // the search: the resource, the check ids and the check titles (the RBAC reports have no resource kind)
  protected override readonly searchSpec: ReportSearchSpec<
    ClusterRbacAssessmentReportDto,
    SecurityAssessmentReportDetailDto
  > = {
    reportTexts: (dto) => [dto.resourceName],
    details: (dto) => dto.details,
    detailTexts: (detail) => [detail.checkId, detail.title],
  };

  ngOnInit() {
    this.initialize();
  }
}
