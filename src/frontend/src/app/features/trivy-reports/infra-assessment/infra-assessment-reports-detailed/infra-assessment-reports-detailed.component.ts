import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';

import { InfraAssessmentReportDenormalizedDto } from '@api/models/infra-assessment-report-denormalized-dto';
import { InfraAssessmentReportService } from '@api/services/infra-assessment-report.service';

import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { NamespacedDataPageBase } from '@shared/abstracts/pages/namespaced-trivy-report-data-page-base';
import { namespacedColumns } from '@shared/constants/generic.constants';
import { DetailedPageToolbarComponent } from '@shared/ui/page-toolbar/detailed-page-toolbar.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { infraAssessmentReportDenormalizedColumns } from '../infra-assessment-reports.constants';

@Component({
  selector: 'app-infra-assessment-reports-detailed',
  standalone: true,
  imports: [TrivyTableComponent, ToolbarDirective, DetailedPageToolbarComponent],
  templateUrl: './infra-assessment-reports-detailed.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './infra-assessment-reports-detailed.component.scss',
})
export class InfraAssessmentReportsDetailedComponent
  extends NamespacedDataPageBase<InfraAssessmentReportDenormalizedDto>
  implements OnInit
{
  csvFileName: string = 'Infra.Assessment.Reports';

  trivyTableColumns: TrivyTableColumn[] = [...namespacedColumns, ...infraAssessmentReportDenormalizedColumns];

  private readonly dataDtoService = inject(InfraAssessmentReportService);

  protected readonly dataDtosLoader = () => this.dataDtoService.getInfraAssessmentReportDenormalizedDtos();

  ngOnInit() {
    this.initialize();
  }
}
