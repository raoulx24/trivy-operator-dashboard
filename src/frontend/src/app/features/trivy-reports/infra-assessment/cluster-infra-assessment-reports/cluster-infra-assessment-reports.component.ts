import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';

import { ClusterInfraAssessmentReportDto } from '@api/models/cluster-infra-assessment-report-dto';
import { ClusterInfraAssessmentReportService } from '@api/services/cluster-infra-assessment-report.service';
import { GenericMasterDetailComponent } from '@shared/ui/generic-master-detail/generic-master-detail.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import {
  infraAssessmentReportColumns,
  infraAssessmentReportComparedTableColumns,
  infraAssessmentReportCompareSearchSpec,
  infraAssessmentReportDetailColumns,
} from '../infra-assessment-reports.constants';

import { SecurityAssessmentReportDetailDto } from '@api/models/security-assessment-report-detail-dto';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { ClusteredScopedTrivyReportDataPageBase } from '@shared/abstracts/pages/clustered-scoped-trivy-report-data-page-base';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { TrivyReportsCompareDialogComponent } from '@shared/ui/trivy-reports-compare-dialog/trivy-reports-compare-dialog.component';
import { ReportSearchSpec } from '@shared/utils/report-search.utils';

@Component({
  selector: 'app-cluster-infra-assessment-reports',
  standalone: true,
  imports: [
    SearchBoxComponent,
    PillButtonComponent,
    GenericMasterDetailComponent,
    PageToolbarComponent,
    ToolbarDirective,
    TrivyReportsCompareDialogComponent,
  ],
  templateUrl: './cluster-infra-assessment-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './cluster-infra-assessment-reports.component.scss',
})
export class ClusterInfraAssessmentReportsComponent
  extends ClusteredScopedTrivyReportDataPageBase<ClusterInfraAssessmentReportDto, SecurityAssessmentReportDetailDto>
  implements OnInit
{
  protected override detailedPageRoute: string = 'cluster-infra-assessment-reports-detailed';
  protected friendlyReportName: string = 'Cluster Infra Assessment Reports';

  mainTableColumns: TrivyTableColumn[] = [...infraAssessmentReportColumns];

  detailsTableColumns: TrivyTableColumn[] = [...infraAssessmentReportDetailColumns];

  comparedTableColumns: TrivyTableColumn[] = [...infraAssessmentReportComparedTableColumns];
  protected readonly compareSearchSpec = infraAssessmentReportCompareSearchSpec;

  private readonly dataDtoService = inject(ClusterInfraAssessmentReportService);

  protected override dataDtosLoader = () =>
    this.dataDtoService.getClusterInfraAssessmentReportDtos({
      excludedSeverities: this.toolbarQuery().excludedSeverities,
    });

  protected override readonly toolbarStateKey = 'Cluster Infra Assessment Reports';

  // the security assessments have no unknown counter
  protected override readonly toolbarSeverityIdsAvailable = [0, 1, 2, 3];

  // the search: the resource and its kind, the check ids and the check titles
  protected override readonly searchSpec: ReportSearchSpec<
    ClusterInfraAssessmentReportDto,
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
