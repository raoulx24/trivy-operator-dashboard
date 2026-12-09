import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';

import { ClusterInfraAssessmentReportDenormalizedDto } from '@api/models/cluster-infra-assessment-report-denormalized-dto';
import { ClusterInfraAssessmentReportService } from '@api/services/cluster-infra-assessment-report.service';

import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { DetailedPageToolbarComponent } from '@shared/ui/page-toolbar/detailed-page-toolbar.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';

import { infraAssessmentReportDenormalizedColumns } from '../infra-assessment-reports.constants';

import { DataPageBase } from '@shared/abstracts/pages/data-page-base';

@Component({
  selector: 'app-cluster-infra-assessment-reports-detailed',
  standalone: true,
  imports: [TrivyTableComponent, ToolbarDirective, DetailedPageToolbarComponent],
  templateUrl: './cluster-infra-assessment-reports-detailed.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './cluster-infra-assessment-reports-detailed.component.scss',
})
export class ClusterInfraAssessmentReportsDetailedComponent
  extends DataPageBase<ClusterInfraAssessmentReportDenormalizedDto>
  implements OnInit
{
  readonly csvFileName: string = 'Cluster.Infra.Assessment.Reports';

  readonly trivyTableColumns: TrivyTableColumn[] = [...infraAssessmentReportDenormalizedColumns];

  private readonly dataDtoService = inject(ClusterInfraAssessmentReportService);

  protected readonly dataDtosLoader = () => this.dataDtoService.getClusterInfraAssessmentReportDenormalizedDtos();

  ngOnInit() {
    this.initialize();
  }
}
