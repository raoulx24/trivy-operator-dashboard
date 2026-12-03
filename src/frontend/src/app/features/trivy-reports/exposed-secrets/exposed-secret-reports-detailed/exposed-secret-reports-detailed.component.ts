import { Component, inject, OnInit } from '@angular/core';

import { ExposedSecretReportDenormalizedDto } from '@api/models/exposed-secret-report-denormalized-dto';
import { ExposedSecretReportsService } from '@api/services/exposed-secret-reports.service';

import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { DetailedPageToolbarComponent } from '@shared/ui/page-toolbar/detailed-page-toolbar.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { exposedSecretReportDenormalizedColumns } from '../exposed-secret-reports.constants';
import { namespacedColumns } from '@shared/constants/generic.constants';
import { NamespacedDataPageBase } from '@shared/abstracts/pages/namespaced-trivy-report-data-page-base';

@Component({
  selector: 'app-exposed-secret-reports-detailed',
  standalone: true,
  imports: [TrivyTableComponent, ToolbarDirective, DetailedPageToolbarComponent],
  templateUrl: './exposed-secret-reports-detailed.component.html',
  styleUrl: './exposed-secret-reports-detailed.component.scss',
})
export class ExposedSecretReportsDetailedComponent
  extends NamespacedDataPageBase<ExposedSecretReportDenormalizedDto>
  implements OnInit
{
  public csvFileName: string = 'Exposed.Secret.Reports';

  public trivyTableColumns: TrivyTableColumn[] = [...namespacedColumns, ...exposedSecretReportDenormalizedColumns];

  private readonly dataDtoService = inject(ExposedSecretReportsService);
  protected readonly dataDtosLoader = () => this.dataDtoService.getExposedSecretReportDenormalizedDtos();

  ngOnInit() {
    this.initialize();
  }
}
