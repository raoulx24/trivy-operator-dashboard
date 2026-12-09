import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';

import { InfraAssessmentReportDto } from '@api/models/infra-assessment-report-dto';
import { InfraAssessmentReportService } from '@api/services/infra-assessment-report.service';
import { namespacedColumns } from '@shared/constants/generic.constants';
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
import { DialogModule } from '@openng/optimus-ui/dialog';
import { NamespacedResourceTrivyReportDataPageBase } from '@shared/abstracts/pages/namespaced-trivy-report-data-page-base';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { TrivyReportsCompareDialogComponent } from '@shared/ui/trivy-reports-compare-dialog/trivy-reports-compare-dialog.component';
import { ReportSearchSpec } from '@shared/utils/report-search.utils';

@Component({
  selector: 'app-infra-assessment-reports',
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
  templateUrl: './infra-assessment-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './infra-assessment-reports.component.scss',
})
export class InfraAssessmentReportsComponent
  extends NamespacedResourceTrivyReportDataPageBase<InfraAssessmentReportDto, SecurityAssessmentReportDetailDto>
  implements OnInit
{
  protected override detailedPageRoute: string = 'infra-assessment-reports-detailed';
  protected override friendlyReportName: string = 'Infra Assessment Reports';
  mainTableColumns: TrivyTableColumn[] = [...namespacedColumns, ...infraAssessmentReportColumns];

  detailsTableColumns: TrivyTableColumn[] = [...infraAssessmentReportDetailColumns];

  comparedTableColumns: TrivyTableColumn[] = [...infraAssessmentReportComparedTableColumns];
  protected readonly compareSearchSpec = infraAssessmentReportCompareSearchSpec;

  private readonly dataDtoService = inject(InfraAssessmentReportService);

  protected override dataDtosLoader = () => this.dataDtoService.getInfraAssessmentReportDtos(this.toolbarQuery());

  protected override activeNamespacesLoader = () => this.dataDtoService.getInfraAssessmentReportActiveNamespaces();

  protected override readonly toolbarStateKey = 'Infra Assessment Reports';

  // the security assessments have no unknown counter
  protected override readonly toolbarSeverityIdsAvailable = [0, 1, 2, 3];

  // the search: the resource and its kind, the check ids and the check titles
  protected override readonly searchSpec: ReportSearchSpec<
    InfraAssessmentReportDto,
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
