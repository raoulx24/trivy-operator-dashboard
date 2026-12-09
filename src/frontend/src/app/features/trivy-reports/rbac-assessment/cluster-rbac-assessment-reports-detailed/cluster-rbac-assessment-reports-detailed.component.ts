import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';

import { ClusterRbacAssessmentReportDenormalizedDto } from '@api/models/cluster-rbac-assessment-report-denormalized-dto';
import { ClusterRbacAssessmentReportService } from '@api/services/cluster-rbac-assessment-report.service';

import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { DetailedPageToolbarComponent } from '@shared/ui/page-toolbar/detailed-page-toolbar.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';

import { rbacAssessmentReportDenormalizedColumns } from '../rbac-assessment-reports.constants';

import { DataPageBase } from '@shared/abstracts/pages/data-page-base';

@Component({
  selector: 'app-cluster-rbac-assessment-reports-detailed',
  standalone: true,
  imports: [TrivyTableComponent, ToolbarDirective, DetailedPageToolbarComponent],
  templateUrl: './cluster-rbac-assessment-reports-detailed.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './cluster-rbac-assessment-reports-detailed.component.scss',
})
export class ClusterRbacAssessmentReportsDetailedComponent
  extends DataPageBase<ClusterRbacAssessmentReportDenormalizedDto>
  implements OnInit
{
  readonly csvFileName: string = 'Cluster.Rbac.Assessment.Reports';

  readonly trivyTableColumns: TrivyTableColumn[] = [...rbacAssessmentReportDenormalizedColumns];

  private readonly dataDtoService = inject(ClusterRbacAssessmentReportService);

  protected readonly dataDtosLoader = () => this.dataDtoService.getClusterRbacAssessmentReportDenormalizedDtos();

  ngOnInit() {
    this.initialize();
  }
}
