import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';

import { ClusterComplianceReportDenormalizedDto } from '@api/models';
import { ClusterComplianceReportService } from '@api/services/cluster-compliance-report.service';

import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { DetailedPageToolbarComponent } from '@shared/ui/page-toolbar/detailed-page-toolbar.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';

import { clusterComplianceReportDenormalizedColumns } from '../cluster-compliance-reports.constants';

import { DataPageBase } from '@shared/abstracts/pages/data-page-base';

@Component({
  selector: 'app-cluster-compliance-reports-detailed',
  standalone: true,
  imports: [TrivyTableComponent, ToolbarDirective, DetailedPageToolbarComponent],
  templateUrl: './cluster-compliance-reports-detailed.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './cluster-compliance-reports-detailed.component.scss',
})
export class ClusterComplianceReportsDetailedComponent
  extends DataPageBase<ClusterComplianceReportDenormalizedDto>
  implements OnInit
{
  readonly csvFileName: string = 'Cluster.Compliance.Reports';

  readonly trivyTableColumns: TrivyTableColumn[] = [...clusterComplianceReportDenormalizedColumns];

  private readonly dataDtoService = inject(ClusterComplianceReportService);

  protected readonly dataDtosLoader = () => this.dataDtoService.getClusterComplianceReportDenormalizedDtos();

  ngOnInit() {
    this.initialize();
  }
}
