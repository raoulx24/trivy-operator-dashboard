import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';

import { RbacAssessmentReportDenormalizedDto } from '@api/models/rbac-assessment-report-denormalized-dto';
import { RbacAssessmentReportService } from '@api/services/rbac-assessment-report.service';
import { rbacAssessmentReportDenormalizedColumns } from '../rbac-assessment-reports.constants';

import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { NamespacedDataPageBase } from '@shared/abstracts/pages/namespaced-trivy-report-data-page-base';
import { namespacedColumns } from '@shared/constants/generic.constants';
import { DetailedPageToolbarComponent } from '@shared/ui/page-toolbar/detailed-page-toolbar.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';

@Component({
  selector: 'app-rbac-assessment-reports-detailed',
  standalone: true,
  imports: [TrivyTableComponent, ToolbarDirective, DetailedPageToolbarComponent],
  templateUrl: './rbac-assessment-reports-detailed.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './rbac-assessment-reports-detailed.component.scss',
})
export class RbacAssessmentReportsDetailedComponent
  extends NamespacedDataPageBase<RbacAssessmentReportDenormalizedDto>
  implements OnInit
{
  csvFileName: string = 'Rbac.Assessment.Reports';

  trivyTableColumns: TrivyTableColumn[] = [...namespacedColumns, ...rbacAssessmentReportDenormalizedColumns];

  private readonly dataDtoService = inject(RbacAssessmentReportService);

  protected readonly dataDtosLoader = () => this.dataDtoService.getRbacAssessmentReportDenormalizedDtos();

  ngOnInit() {
    this.initialize();
  }
}
