import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { map } from 'rxjs';

import { SbomReportImageMinimalDto } from '@api/models/sbom-report-image-minimal-dto';
import { SbomReportService } from '@api/services/sbom-report.service';
import { sbomReportDenormalizedColumns } from '../sbom-reports.constants';

import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { DetailedPageToolbarComponent } from '@shared/ui/page-toolbar/detailed-page-toolbar.component';
import { TrivyTableComponent } from '@shared/ui/trivy-table/trivy-table.component';
import { SelectedDtosEvent, TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';

import { DataPageBase } from '@shared/abstracts/pages/data-page-base';
import { namespacedArrayColumns } from '@shared/constants/generic.constants';
import { PageToolbarAction } from '@shared/ui/page-toolbar/page-toolbar.types';

// one row per image, in all its namespaces: the namespaces joined, for sorting and filtering in trivy table
type SbomReportImageMinimalTableDto = SbomReportImageMinimalDto & {
  __namespaceNamesSort: string;
};

@Component({
  selector: 'app-sbom-reports-detailed',
  standalone: true,
  imports: [TrivyTableComponent, ToolbarDirective, DetailedPageToolbarComponent],
  templateUrl: './sbom-reports-detailed.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './sbom-reports-detailed.component.scss',
})
export class SbomReportsDetailedComponent extends DataPageBase<SbomReportImageMinimalTableDto> implements OnInit {
  // a signal: the Export of the selected SBOMs in the toolbar is enabled by it
  protected readonly selectedDataDtos = signal<SbomReportImageMinimalTableDto[]>([]);

  // the SBOM exports, one menu in the toolbar
  protected readonly sbomActions = computed<PageToolbarAction[]>(() => [
    {
      id: 'exportSboms',
      label: 'Export SBOMs',
      icon: 'pi pi-download',
      title: 'Download the SBOMs of the images',
      items: [
        { id: 'all', label: 'All', icon: 'pi pi-download' },
        { id: 'selected', label: 'Selected', icon: 'pi pi-check-square', disabled: !this.selectedDataDtos().length },
      ],
    },
  ]);

  trivyTableColumns: TrivyTableColumn[] = [...namespacedArrayColumns, ...sbomReportDenormalizedColumns];

  protected activeNamespaces: string[] = [];

  private readonly service = inject(SbomReportService);
  protected override dataDtosLoader = () =>
    this.service.getSbomReportImageMinimalDtos().pipe(
      map((dtos) =>
        dtos.map((dto) => ({
          ...dto,
          __namespaceNamesSort: [...dto.namespaceNames].sort().join(', '),
        })),
      ),
    );

  ngOnInit() {
    this.initialize();
  }

  protected override onGetDataDtos(dtos: SbomReportImageMinimalTableDto[]): void {
    this.activeNamespaces = Array.from(new Set(dtos.flatMap((dto) => dto.namespaceNames))).sort();

    super.onGetDataDtos(dtos);
  }

  onTableSelectedRowChange(event: SelectedDtosEvent<SbomReportImageMinimalTableDto>) {
    this.selectedDataDtos.set(event.selectedDtos);
  }

  // event: an item of the Export SBOMs menu of the toolbar
  protected onSbomActionRequested(id: string) {
    switch (id) {
      case 'all':
      case 'selected':
        this.exportSboms(id);
        break;
      default:
        this.log.warn('Unknown toolbar action.', { data: id, toast: false });
    }
  }

  exportSboms(exportType: 'all' | 'selected') {
    this.log.info('Download request sent. Please wait...', { toast: true });

    const sbomsExport: { digest: string }[] =
      exportType === 'all'
        ? (this.dataDtos?.map((x) => ({ digest: x.digest ?? '' })) ?? [])
        : this.selectedDataDtos().map((x) => ({ digest: x.digest ?? '' }));

    this.service.exportSbomReport({ body: sbomsExport, fileType: 'json' }).subscribe({
      next: (blob: Blob) => {
        const url = window.URL.createObjectURL(blob);
        const link = document.createElement('a');
        const datetimeUtc = new Date().toISOString().replace(/:/g, '.').replace('T', '-').slice(0, 19);

        link.href = url;
        link.download = `sboms.exports.${datetimeUtc}.zip`;

        link.click();
        link.remove();

        setTimeout(() => window.URL.revokeObjectURL(url), 1000);
      },
      error: (err) => {
        this.onError(err);
      },
    });
  }
}
