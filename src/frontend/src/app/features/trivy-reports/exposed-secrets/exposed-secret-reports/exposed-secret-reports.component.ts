import { ChangeDetectionStrategy, Component, inject, OnInit } from '@angular/core';

import { ExposedSecretReportImageDto } from '@api/models/exposed-secret-report-image-dto';
import { ExposedSecretReportsService } from '@api/services/exposed-secret-reports.service';
import { GenericMasterDetailComponent } from '@shared/ui/generic-master-detail/generic-master-detail.component';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { SearchBoxComponent } from '@shared/ui/search-box/search-box.component';
import { TrivyTableColumn, TrivyTableExpandRowData } from '@shared/ui/trivy-table/trivy-table.types';

import { ReportHelper } from '@shared/abstracts/report-helper';
import { namespacedArrayColumns } from '@shared/constants/generic.constants';
import {
  exposedSecretReportColumns,
  exposedSecretReportComparedTableColumns,
  exposedSecretReportCompareSearchSpec,
  exposedSecretReportDetailColumns,
} from '../exposed-secret-reports.constants';

import { TrivyImageUsageDialogComponent } from '@shared/ui/trivy-image-usage-dialog/trivy-image-usage-dialog.component';

import { ExposedSecretReportDetailDto } from '@api/models/exposed-secret-report-detail-dto';
import { TrivyReportResourceInfoDto } from '@api/models/trivy-report-resource-info-dto';
import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { NamespacedAggregateTrivyReportDataPageBase } from '@shared/abstracts/pages/namespaced-trivy-report-data-page-base';
import { ImageOverviewDialogComponent } from '@shared/ui/image-overview-dialog/image-overview-dialog.component';
import { PageToolbarComponent } from '@shared/ui/page-toolbar/page-toolbar.component';
import { TrivyReportsCompareDialogComponent } from '@shared/ui/trivy-reports-compare-dialog/trivy-reports-compare-dialog.component';
import { ReportSearchSpec } from '@shared/utils/report-search.utils';

// for sorting in trivy table
type ExposedSecretReportImageTableDto = ExposedSecretReportImageDto & {
  __namespaceNamesSort: string;
};

@Component({
  selector: 'app-exposed-secret-reports',
  standalone: true,
  imports: [
    SearchBoxComponent,
    PillButtonComponent,
    GenericMasterDetailComponent,
    PageToolbarComponent,
    ToolbarDirective,
    TrivyImageUsageDialogComponent,
    ImageOverviewDialogComponent,
    TrivyReportsCompareDialogComponent,
  ],
  templateUrl: './exposed-secret-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './exposed-secret-reports.component.scss',
})
export class ExposedSecretReportsComponent
  extends NamespacedAggregateTrivyReportDataPageBase<
    ExposedSecretReportImageDto,
    ExposedSecretReportDetailDto,
    ExposedSecretReportImageTableDto
  >
  implements OnInit
{
  protected override detailedPageRoute: string = 'exposed-secret-reports-detailed';
  protected override friendlyReportName: string = 'Exposed Secret Reports';

  mainTableColumns: TrivyTableColumn[] = [...namespacedArrayColumns, ...exposedSecretReportColumns];

  detailsTableColumns: TrivyTableColumn[] = [...exposedSecretReportDetailColumns];

  imageUsageResources: TrivyReportResourceInfoDto[] = [];
  imageUsageImageNameAndTag = '';
  isImageUsageDialogVisible = false;

  comparedTableColumns: TrivyTableColumn[] = [...exposedSecretReportComparedTableColumns];
  protected readonly compareSearchSpec = exposedSecretReportCompareSearchSpec;

  private readonly dataDtoService = inject(ExposedSecretReportsService);

  protected override dataDtosLoader = () => this.dataDtoService.getExposedSecretReportImageDtos(this.toolbarQuery());

  protected override activeNamespacesLoader = () => this.dataDtoService.getExposedSecretReportActiveNamespaces();

  protected override readonly toolbarStateKey = 'Exposed Secret Reports';

  // the search: the image and its workloads, the rules, the categories, the titles and the files (never the match: it is the secret)
  protected override readonly searchSpec: ReportSearchSpec<ExposedSecretReportImageDto, ExposedSecretReportDetailDto> =
    {
      reportTexts: (dto) => [dto.lastImageNameAndTag, ...(dto.resources ?? []).map((r) => r.name)],
      details: (dto) => dto.details,
      detailTexts: (detail) => [detail.ruleId, detail.category, detail.title, detail.target],
    };

  ngOnInit() {
    this.initialize();
  }

  protected override prepareViewDataDtos(dto: ExposedSecretReportImageDto): ExposedSecretReportImageTableDto {
    return {
      ...dto,
      __namespaceNamesSort: [...dto.namespaceNames].sort().join(', '),
    };
  }

  onMainTableExpandCallback(dto: ExposedSecretReportImageDto) {
    this.imageUsageResources = dto.resources ?? [];
    this.imageUsageImageNameAndTag = dto.lastImageNameAndTag ?? 'N/A';
    this.isImageUsageDialogVisible = true;
  }

  rowExpandResponse?: TrivyTableExpandRowData<ExposedSecretReportImageDto>;
  onRowExpandChange(dto: ExposedSecretReportImageDto) {
    this.rowExpandResponse = {
      rowKey: dto,
      colStyles: [
        { width: '100px', 'min-width': '100px', height: '50px' },
        { 'white-space': 'normal', display: 'flex', 'align-items': 'center', height: '50px' },
      ],
      details: [
        // [
        //   { label: 'Image Digest' },
        //   { label: dto.imageDigest ?? '' },
        // ],
        [
          { label: 'Registry' },
          { label: dto.lastImageRegistry ?? '' },
        ],
        // [
        //   { label: 'Update Moment' },
        //   { label: '', localTime: dto.updateTimestamp },
        // ],
        [
          { label: 'Used By' },
          ReportHelper.getNarrowedResourceNames(dto),
        ],
        [
          { label: 'Namespace(s)' },
          { label: [...dto.namespaceNames].sort().join(', ') },
        ],
      ],
    };
  }
}
