import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';

import { ConfigAuditReportDto } from '@api/models/config-audit-report-dto';
import { ConfigAuditReportService } from '@api/services/config-audit-report.service';
import { namespacedColumns } from '@shared/constants/generic.constants';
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
import { DialogModule } from '@openng/optimus-ui/dialog';
import { NamespacedResourceTrivyReportDataPageBase } from '@shared/abstracts/pages/namespaced-trivy-report-data-page-base';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { PairedOptionsDto } from '@shared/ui/paired-options-selector/paired-options-selector.types';
import { TrivyReportsCompareDialogComponent } from '@shared/ui/trivy-reports-compare-dialog/trivy-reports-compare-dialog.component';
import { ReportSearchSpec } from '@shared/utils/report-search.utils';

@Component({
  selector: 'app-config-audit-reports',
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
  templateUrl: './config-audit-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './config-audit-reports.component.scss',
})
export class ConfigAuditReportsComponent
  extends NamespacedResourceTrivyReportDataPageBase<ConfigAuditReportDto, SecurityAssessmentReportDetailDto>
  implements OnInit
{
  protected detailedPageRoute: string = 'config-audit-reports-detailed';
  protected friendlyReportName: string = 'Config Audit Reports';

  mainTableColumns: TrivyTableColumn[] = [...namespacedColumns, ...configAuditReportColumns];

  detailsTableColumns: TrivyTableColumn[] = [...configAuditReportDetailColumns];

  comparedTableColumns: TrivyTableColumn[] = [...configAuditReportComparedTableColumns];
  protected readonly compareSearchSpec = configAuditReportCompareSearchSpec;

  private readonly dataDtoService = inject(ConfigAuditReportService);

  protected override dataDtosLoader = () => this.dataDtoService.getConfigAuditReportDtos(this.toolbarQuery());

  protected override activeNamespacesLoader = () => this.dataDtoService.getConfigAuditReportActiveNamespaces();

  protected override readonly toolbarStateKey = 'Config Audit Reports';

  // the security assessments have no unknown counter
  protected override readonly toolbarSeverityIdsAvailable = [0, 1, 2, 3];

  // the search: the resource and its kind, the check ids and the check titles
  protected override readonly searchSpec: ReportSearchSpec<ConfigAuditReportDto, SecurityAssessmentReportDetailDto> = {
    reportTexts: (dto) => [dto.resourceName, dto.resourceKind],
    details: (dto) => dto.details,
    detailTexts: (detail) => [detail.checkId, detail.title],
  };

  ngOnInit() {
    this.initialize();
  }

  protected override prepareCompareDataDtos(): PairedOptionsDto[] {
    return this.dataDtos
      .filter((tr) => this.hasSeverities(tr))
      .map((tr) => ({
        uid: tr.uid ?? '',
        firstOption: tr.resourceNamespace ?? '',
        secondOption: tr.resourceName,
        group: tr.resourceKind,
      }));
  }
}
