import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';

import { RbacAssessmentReportDto } from '@api/models/rbac-assessment-report-dto';
import { RbacAssessmentReportService } from '@api/services/rbac-assessment-report.service';
import { namespacedColumns } from '@shared/constants/generic.constants';
import {
  rbacAssessmentReportColumns,
  rbacAssessmentReportComparedTableColumns,
  rbacAssessmentReportCompareSearchSpec,
  rbacAssessmentReportDetailColumns,
} from '../rbac-assessment-reports.constants';

import { GenericMasterDetailComponent } from '@shared/ui/generic-master-detail/generic-master-detail.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';

import { SecurityAssessmentReportDetailDto } from '@api/models/security-assessment-report-detail-dto';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { DialogModule } from '@openng/optimus-ui/dialog';
import { NamespacedResourceTrivyReportDataPageBase } from '@shared/abstracts/pages/namespaced-trivy-report-data-page-base';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { TrivyReportsCompareDialogComponent } from '@shared/ui/trivy-reports-compare-dialog/trivy-reports-compare-dialog.component';
import { ReportSearchSpec } from '@shared/utils/report-search.utils';

@Component({
  selector: 'app-rbac-assessment-reports',
  standalone: true,
  imports: [
    SearchBoxComponent,
    PillButtonComponent,
    GenericMasterDetailComponent,
    DialogModule,
    PageToolbarComponent,
    ToolbarDirective,
    TrivyReportsCompareDialogComponent,
  ],
  templateUrl: './rbac-assessment-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './rbac-assessment-reports.component.scss',
})
export class RbacAssessmentReportsComponent
  extends NamespacedResourceTrivyReportDataPageBase<RbacAssessmentReportDto, SecurityAssessmentReportDetailDto>
  implements OnInit
{
  protected override detailedPageRoute: string = 'rbac-assessment-reports-detailed';
  protected override friendlyReportName: string = 'RBAC Assessment Reports';
  mainTableColumns: TrivyTableColumn[] = [...namespacedColumns, ...rbacAssessmentReportColumns];

  detailsTableColumns: TrivyTableColumn[] = [...rbacAssessmentReportDetailColumns];

  comparedTableColumns: TrivyTableColumn[] = [...rbacAssessmentReportComparedTableColumns];
  protected readonly compareSearchSpec = rbacAssessmentReportCompareSearchSpec;

  private readonly dataDtoService = inject(RbacAssessmentReportService);

  protected override dataDtosLoader = () => this.dataDtoService.getRbacAssessmentReportDtos(this.toolbarQuery());

  protected override activeNamespacesLoader = () => this.dataDtoService.getRbacAssessmentReportActiveNamespaces();

  protected override readonly toolbarStateKey = 'RBAC Assessment Reports';

  // the security assessments have no unknown counter
  protected override readonly toolbarSeverityIdsAvailable = [0, 1, 2, 3];

  // the search: the resource, the check ids and the check titles (the RBAC reports have no resource kind)
  protected override readonly searchSpec: ReportSearchSpec<RbacAssessmentReportDto, SecurityAssessmentReportDetailDto> =
    {
      reportTexts: (dto) => [dto.resourceName],
      details: (dto) => dto.details,
      detailTexts: (detail) => [detail.checkId, detail.title],
    };

  ngOnInit() {
    this.initialize();
  }
}
