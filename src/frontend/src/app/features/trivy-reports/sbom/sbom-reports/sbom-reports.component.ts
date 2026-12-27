import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { Subscription } from 'rxjs';

import { HttpClient, HttpHeaders } from '@angular/common/http';

import { SbomReportImageDto } from '@api/models/sbom-report-image-dto';
import { SbomReportImageMinimalDto } from '@api/models/sbom-report-image-minimal-dto';
import { TrivyReportResourceInfoDto } from '@api/models/trivy-report-resource-info-dto';
import { SbomReportService } from '@api/services/sbom-report.service';

import { NewTabNavigationService } from '@core/services/new-tab-navigation.service';
import { TreeNode } from '@openng/optimus-ui/api';
import { GenericSbomComponent } from '@shared/ui/generic-sbom/generic-sbom.component';

import { SeverityCssStyleByIdPipe } from '@shared/pipes/severity-css-style-by-id.pipe';
import { SeverityNameByIdPipe } from '@shared/pipes/severity-name-by-id.pipe';
import { VulnerabilityCountPipe } from '@shared/pipes/vulnerability-count.pipe';

import { DialogModule } from '@openng/optimus-ui/dialog';
import { TableModule } from '@openng/optimus-ui/table';
import { TagModule } from '@openng/optimus-ui/tag';
import { TreeTableModule } from '@openng/optimus-ui/treetable';

import { DataPageBase } from '@shared/abstracts/pages/data-page-base';
import { ImageOverviewDialogComponent } from '@shared/ui/image-overview-dialog/image-overview-dialog.component';

@Component({
  selector: 'app-sbom-reports',
  standalone: true,
  imports: [
    GenericSbomComponent,
    SeverityCssStyleByIdPipe,
    SeverityNameByIdPipe,
    VulnerabilityCountPipe,
    DialogModule,
    TableModule,
    TagModule,
    TreeTableModule,
    ImageOverviewDialogComponent,
  ],
  templateUrl: './sbom-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './sbom-reports.component.scss',
})
export class SbomReportsComponent extends DataPageBase<SbomReportImageMinimalDto> implements OnInit {
  fullSbomDataDto?: SbomReportImageDto;
  imageResourceDtos?: TrivyReportResourceInfoDto[];
  selectedImageId?: string;
  selectedSbomReportImageMinimalDto?: SbomReportImageMinimalDto;

  queryDigest?: string;
  isPreselected: boolean = false;

  compareFirstSelectedDto?: SbomReportImageDto;
  compareSecondSelectedDto?: SbomReportImageDto;

  // region dialog related vars
  isSbomReportOverviewDialogVisible = signal<boolean>(false);
  sbomReportDetailStatistics: Array<number | undefined> = [];
  sbomReportDetailPropertiesTreeNodes: TreeNode[] = [];
  sbomReportDetailLicensesTreeNodes: TreeNode[] = [];

  isDependencyTreeViewVisible = signal<boolean>(false);
  // endregion

  private fullSbomSubscription?: Subscription;

  private readonly service = inject(SbomReportService);
  private readonly http = inject(HttpClient);
  private readonly newTab = inject(NewTabNavigationService);

  protected readonly dataDtosLoader = () => this.service.getSbomReportImageMinimalDtos();

  ngOnInit() {
    const state = history.state;

    this.queryDigest = state.digest;

    this.isPreselected = !!this.queryDigest;

    super.initialize();
  }

  onGetDataDtos(dtos: SbomReportImageMinimalDto[]) {
    this.dataDtos = dtos;
    if (this.isPreselected) {
      const queryDto = dtos.find((x) => x.digest == this.queryDigest);
      if (queryDto) {
        this.selectedImageId = queryDto.uid;
      }
      this.onSelectedImageIdChange(this.selectedImageId);

      this.isPreselected = false;
    }
  }

  onSelectedImageIdChange(imageId: string | undefined) {
    // only the last chosen image counts: an older answer must not replace a newer one
    this.fullSbomSubscription?.unsubscribe();
    this.selectedSbomReportImageMinimalDto = this.dataDtos?.find((x) => x.uid === imageId);
    if (this.selectedSbomReportImageMinimalDto) {
      this.fullSbomSubscription = this.service
        .getSbomReportImageDtoByDigest({
          digest: this.selectedSbomReportImageMinimalDto.digest,
        })
        .subscribe({
          next: (res) => this.onGetSbomReportDtoByDigest(res),
          error: (err) => this.onError(err),
        });
    }
  }

  onGetSbomReportDtoByDigest(fullSbomDataDto: SbomReportImageDto) {
    this.fullSbomDataDto = fullSbomDataDto;
    this.imageResourceDtos = fullSbomDataDto.resources;
    this.sbomReportDetailPropertiesTreeNodes = [];
    this.sbomReportDetailLicensesTreeNodes = [];
    this.sbomReportDetailStatistics = [];
  }

  onRefreshRequestedChange() {
    this.getTableDataDtos();
  }

  onCompareFirstDtoRequested(id: string) {
    const dto = this.dataDtos.find((dto) => dto.uid === id);
    if (dto) {
      this.service
        .getSbomReportImageDtoByDigest({
          digest: dto.digest,
        })
        .subscribe({
          next: (res) => {
            this.compareFirstSelectedDto = res;
          },
          error: (err) => this.onError(err),
        });
    }
  }

  onCompareSecondDtoRequested(id: string) {
    const dto = this.dataDtos.find((dto) => dto.uid === id);
    if (dto) {
      this.service
        .getSbomReportImageDtoByDigest({
          digest: dto.digest,
        })
        .subscribe({
          next: (res) => {
            this.compareSecondSelectedDto = res;
          },
          error: (err) => this.onError(err),
        });
    }
  }

  onMultiActionEventChange(value: string) {
    switch (value) {
      case 'goToDetailedPage':
        this.goToDetailedPage();
        break;
      case 'Info':
        this.onSbomReportOverviewDialogOpen();
        break;
      case 'Export CycloneDX JSON':
        this.exportSbom('cyclonedx', 'json');
        break;
      case 'Export CycloneDX XML':
        this.exportSbom('cyclonedx', 'xml');
        break;
      case 'Export SPDX':
        this.exportSbom('spdx', 'json');
        break;
      case 'Image overview':
        this.goToDependencyTree();
        break;
      default:
        this.log.warn('Unknown multi action callback.', { data: value, toast: false });
    }
  }

  onSbomReportOverviewDialogOpen() {
    if (this.sbomReportDetailPropertiesTreeNodes.length == 0) {
      this.sbomReportDetailPropertiesTreeNodes = this.getSbomReportPropertyTreeNodes();
    }
    if (this.sbomReportDetailLicensesTreeNodes.length == 0) {
      this.sbomReportDetailLicensesTreeNodes = this.getSbomReportLicenseTreeNodes();
    }
    if (this.sbomReportDetailStatistics.length == 0) {
      this.sbomReportDetailStatistics.push(this.fullSbomDataDto?.criticalCount ?? -1);
      this.sbomReportDetailStatistics.push(this.fullSbomDataDto?.highCount ?? -1);
      this.sbomReportDetailStatistics.push(this.fullSbomDataDto?.mediumCount ?? -1);
      this.sbomReportDetailStatistics.push(this.fullSbomDataDto?.lowCount ?? -1);
      this.sbomReportDetailStatistics.push(this.fullSbomDataDto?.unknownCount ?? -1);
      this.sbomReportDetailStatistics.push(this.fullSbomDataDto?.details?.length ?? 0);
      this.sbomReportDetailStatistics.push(
        this.fullSbomDataDto?.details
          ?.map((item) => item.dependsOn)
          .filter((deps): deps is Array<string> => Array.isArray(deps))
          .reduce((sum, deps) => sum + deps.length, 0) ?? 0,
      );
    }

    this.isSbomReportOverviewDialogVisible.set(true);
  }

  exportSbom(fileFormat: 'cyclonedx' | 'spdx', contentType: 'json' | 'xml') {
    const apiRoot = this.service.rootUrl;
    const digest = encodeURIComponent(this.selectedSbomReportImageMinimalDto?.digest ?? '');
    const fileUrl = `${apiRoot}api/sbom-reports/grouped-by-image/${digest}/${fileFormat}`;

    const headers = new HttpHeaders({
      Accept: contentType === 'json' || fileFormat === 'spdx' ? 'application/json' : 'application/xml',
    });

    this.http.get(fileUrl, { headers, responseType: 'text' }).subscribe({
      next: (response: string) => {
        const imageNameTag = `${this.selectedSbomReportImageMinimalDto?.imageName}:${this.selectedSbomReportImageMinimalDto?.imageTag}`;
        const blob = new Blob([response], {
          type: contentType === 'json' || fileFormat === 'spdx' ? 'application/json' : 'application/xml',
        });

        const url = window.URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;

        link.download = `sbom_${fileFormat}_${imageNameTag}.${contentType}`;
        link.click();

        window.URL.revokeObjectURL(url);
      },
      error: (err) => {
        this.onError(err);
      },
    });
  }

  private goToDependencyTree() {
    if (this.fullSbomDataDto?.digest) {
      this.isDependencyTreeViewVisible.set(true);
    }
  }

  private goToDetailedPage() {
    this.newTab.open(['sbom-reports-detailed']);
  }

  /**
   * Get Properties TreeNodes
   * First, it creates a Map<> with all PropertyName and {propertyValue, usedBy} - usedBy is the SbomDetail Name
   * Then, for each one, it creates a Set<> with propertyValue and then counts children
   * the final usedByCount for each propertyName is a unique sum of all usedBy children
   */
  private getSbomReportPropertyTreeNodes(): TreeNode[] {
    const tree: TreeNode[] = [];

    const dataMap = new Map<string, { propValue: string; usedBy: string }[]>();

    this.fullSbomDataDto?.details?.forEach((item) => {
      const usedBy = item.name ?? 'unknown';

      (item.properties ?? []).forEach(({ name: propName, value: propValue }) => {
        if (!dataMap.has(propName)) {
          dataMap.set(propName, []);
        }

        dataMap.get(propName)!.push({ propValue, usedBy });
      });
    });

    dataMap.forEach((entries, propName) => {
      const uniqueUsedBySet = new Set<string>();

      const propNameNode: TreeNode = {
        data: { name: propName, usedByCount: 0 },
        children: [],
      };

      const propValueUsedByMap = new Map<string, Set<string>>();
      entries.forEach((entry) => {
        uniqueUsedBySet.add(entry.usedBy);

        if (!propValueUsedByMap.has(entry.propValue)) {
          propValueUsedByMap.set(entry.propValue, new Set<string>());
        }
        propValueUsedByMap.get(entry.propValue)!.add(entry.usedBy);
      });

      propValueUsedByMap.forEach((usedBySet, propValue) => {
        const propValueNode: TreeNode = {
          data: { name: propValue, usedByCount: usedBySet.size },
          children: [],
        };

        usedBySet.forEach((usedBy) => {
          propValueNode.children!.push({
            data: { name: usedBy, usedByCount: undefined },
            children: [],
          });
        });

        propNameNode.children!.push(propValueNode);
      });

      propNameNode.data.usedByCount = uniqueUsedBySet.size;

      tree.push(propNameNode);
    });

    return tree;
  }

  private getSbomReportLicenseTreeNodes(): TreeNode[] {
    const licenseMap = new Map<string, Set<string>>();

    this.fullSbomDataDto?.details?.forEach((item) => {
      (item.licenses || []).forEach((license) => {
        if (!licenseMap.has(license)) {
          licenseMap.set(license, new Set<string>());
        }
        licenseMap.get(license)!.add(item.name ?? 'unknown');
      });
    });

    const tree: TreeNode[] = [];
    licenseMap.forEach((names, license) => {
      const licenseNode: TreeNode = {
        data: { name: license, count: names.size },
        children: Array.from(names).map((name) => ({
          data: { name: name, count: undefined },
          children: [],
        })),
      };
      tree.push(licenseNode);
    });

    return tree;
  }
}
