import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { Subscription } from 'rxjs';

import { ClusterSbomReportDto } from '@api/models/cluster-sbom-report-dto';
import { SbomReportImageMinimalDto } from '@api/models/sbom-report-image-minimal-dto';
import { ClusterSbomReportService } from '@api/services/cluster-sbom-report.service';

import { NewTabNavigationService } from '@core/services/new-tab-navigation.service';
import { TreeNode } from '@openng/optimus-ui/api';
import { GenericSbomComponent } from '@shared/ui/generic-sbom/generic-sbom.component';

import { SeverityCssStyleByIdPipe } from '@shared/pipes/severity-css-style-by-id.pipe';
import { SeverityNameByIdPipe } from '@shared/pipes/severity-name-by-id.pipe';
import { VulnerabilityCountPipe } from '@shared/pipes/vulnerability-count.pipe';

import { CardModule } from '@openng/optimus-ui/card';
import { DialogModule } from '@openng/optimus-ui/dialog';
import { TableModule } from '@openng/optimus-ui/table';
import { TagModule } from '@openng/optimus-ui/tag';
import { TreeTableModule } from '@openng/optimus-ui/treetable';
import { DataPageBase } from '@shared/abstracts/pages/data-page-base';

@Component({
  selector: 'app-cluster-sbom-reports',
  imports: [
    GenericSbomComponent,
    SeverityCssStyleByIdPipe,
    SeverityNameByIdPipe,
    VulnerabilityCountPipe,
    CardModule,
    DialogModule,
    TagModule,
    TreeTableModule,
    TableModule,
  ],
  templateUrl: './cluster-sbom-reports.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './cluster-sbom-reports.component.scss',
})
export class ClusterSbomReportsComponent extends DataPageBase<SbomReportImageMinimalDto> implements OnInit {
  dataDtos: SbomReportImageMinimalDto[] = [];
  fullClusterSboms: ClusterSbomReportDto[] = [];
  selectedImageId?: string;
  selectedClusterSbomReportDto?: ClusterSbomReportDto;

  // region dialog related vars
  isSbomReportOverviewDialogVisible = signal<boolean>(false);
  sbomReportDetailStatistics: Array<number | undefined> = [];
  sbomReportDetailPropertiesTreeNodes: TreeNode[] = [];

  compareFirstSelectedDto?: ClusterSbomReportDto;
  compareSecondSelectedDto?: ClusterSbomReportDto;

  // endregion

  private fullClusterSbomsSubscription?: Subscription;

  private readonly service = inject(ClusterSbomReportService);
  private readonly newTab = inject(NewTabNavigationService);

  protected override dataDtosLoader = () => this.service.getClusterSbomReportMinimalDtos();

  ngOnInit() {
    this.initialize();
  }

  protected override getTableDataDtos() {
    super.getTableDataDtos();
    this.fullClusterSbomsSubscription?.unsubscribe();
    this.fullClusterSbomsSubscription = this.service.getClusterSbomReportDtos().subscribe({
      next: (res) => (this.fullClusterSboms = res),
      error: (err) => this.onError(err),
    });
  }

  onSelectedImageIdChange(imageId: string | undefined) {
    setTimeout(() => {
      this.selectedClusterSbomReportDto = this.fullClusterSboms?.find((x) => x.uid === imageId);
    }, 0);
    this.sbomReportDetailPropertiesTreeNodes = [];
    this.sbomReportDetailStatistics = [];
  }

  onCompareFirstDtoRequested(id: string) {
    this.compareFirstSelectedDto = this.fullClusterSboms?.find((x) => x.uid === id);
  }

  onCompareSecondDtoRequested(id: string) {
    this.compareSecondSelectedDto = this.fullClusterSboms?.find((x) => x.uid === id);
  }

  onRefreshRequestedChange() {
    this.getTableDataDtos();
  }

  onMultiActionEventChange(value: string) {
    switch (value) {
      case 'goToDetailedPage':
        this.goToDetailedPage();
        break;
      case 'Info':
        this.onSbomReportOverviewDialogOpen();
        break;
      default:
        this.log.warn('Unknown multi action callback.', { data: value, toast: false });
    }
  }

  onSbomReportOverviewDialogOpen() {
    if (this.sbomReportDetailPropertiesTreeNodes.length == 0) {
      this.sbomReportDetailPropertiesTreeNodes = this.getSbomReportPropertyTreeNodes();
    }
    if (this.sbomReportDetailStatistics.length == 0) {
      this.sbomReportDetailStatistics.push(this.selectedClusterSbomReportDto?.criticalCount ?? -1);
      this.sbomReportDetailStatistics.push(this.selectedClusterSbomReportDto?.highCount ?? -1);
      this.sbomReportDetailStatistics.push(this.selectedClusterSbomReportDto?.mediumCount ?? -1);
      this.sbomReportDetailStatistics.push(this.selectedClusterSbomReportDto?.lowCount ?? -1);
      this.sbomReportDetailStatistics.push(this.selectedClusterSbomReportDto?.unknownCount ?? -1);

      this.sbomReportDetailStatistics.push(this.selectedClusterSbomReportDto?.details?.length ?? 0);
      this.sbomReportDetailStatistics.push(
        this.selectedClusterSbomReportDto?.details
          ?.map((item) => item.dependsOn)
          .filter((deps): deps is Array<string> => Array.isArray(deps))
          .reduce((sum, deps) => sum + deps.length, 0) ?? 0,
      );
    }

    this.isSbomReportOverviewDialogVisible.set(true);
  }

  private goToDetailedPage() {
    this.newTab.open(['cluster-sbom-reports-detailed']);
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

    this.selectedClusterSbomReportDto?.details?.forEach((item) => {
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
}
