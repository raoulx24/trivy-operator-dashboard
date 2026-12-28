import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  HostListener,
  inject,
  input,
  model,
  OnInit,
  output,
  signal,
  untracked,
  viewChild,
} from '@angular/core';

import { ToolbarDirective } from '@core/layout/toolbar/toolbar.directive';
import { ViewportService } from '@core/layout/viewport.service';
import { ReportSearchUtils } from '@shared/utils/report-search.utils';
import { PageToolbarSubjectDirective } from '../page-toolbar/page-toolbar-slots.directive';
import { PageToolbarComponent } from '../page-toolbar/page-toolbar.component';
import { PageToolbarAction } from '../page-toolbar/page-toolbar.types';
import { SearchBoxComponent } from '../search-box/search-box.component';

import { GraphNavigation } from '../cytoscape-graph/cytoscape-graph.navigation';
import { NodeDataDto } from '../cytoscape-graph/cytoscape-graph.types';
import {
  genericSbomReportComparedColumns,
  genericSbomReportCompareSearchSpec,
  genericSbomReportSlimDetailColumns,
} from './generic-sbom.constants';
import { getSbomGroupName, getSbomLayerGroupName, sbomLayerTexts } from './generic-sbom.grouping';
import {
  GenericSbomGraphGroupBy,
  GenericSbomReportDetailDto,
  GenericSbomReportDto,
  GenericSbomReportMinimalDto,
  GenericSbomViewMode,
  SbomIndex,
} from './generic-sbom.types';

import { CytoscapeGraphComponent } from '../cytoscape-graph/cytoscape-graph.component';
import {
  nonExistingNamespace,
  PairedOptionsSelectorComponent,
} from '../paired-options-selector/paired-options-selector.component';
import { PairedOptionsDto } from '../paired-options-selector/paired-options-selector.types';
import { SbomNavigatorComponent } from '../sbom-navigator/sbom-navigator.component';
import { SbomNeighbourLevel } from '../sbom-navigator/sbom-navigator.types';
import { SbomQuickInfoComponent } from '../sbom-quick-info/sbom-quick-info.component';
import { TrivyTableComponent } from '../trivy-table/trivy-table.component';
import {
  MultiHeaderAction,
  SelectedDtosEvent,
  TrivyTableColumn,
  TrivyTableExpandRowData,
} from '../trivy-table/trivy-table.types';

import { FormsModule } from '@angular/forms';
import { BreadcrumbItemClickEvent, BreadcrumbModule } from '@openng/optimus-ui/breadcrumb';
import { ButtonModule } from '@openng/optimus-ui/button';
import { DialogModule } from '@openng/optimus-ui/dialog';
import { Popover, PopoverModule } from '@openng/optimus-ui/popover';
import { SelectButtonModule } from '@openng/optimus-ui/selectbutton';
import { Splitter, SplitterModule } from '@openng/optimus-ui/splitter';
import { pageToolbarDefaultSeverityIds } from '../page-toolbar/page-toolbar.types';
import { resetSplitterSizes } from '../splitter/splitter.utils';
import { sbomHiddenSeverityFields, sbomWorstSeverity } from './generic-sbom.severity';

import { PersistenceService } from '@core/persistence/persistence.service';
import { KubernetesContextStateService } from '@core/state/kubernetes-context-state.service';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { GenericReportsCompareComponent } from '../generic-reports-compare/generic-reports-compare.component';

const DEFAULT_VIEW_MODE: GenericSbomViewMode = 'graph';

// the namespaces of an image (a cluster sbom has "N/A" from the backend; an empty list is a guard only)
function namespacesOf(dto: GenericSbomReportMinimalDto): string[] {
  return dto.namespaceNames?.length ? dto.namespaceNames : [nonExistingNamespace];
}

@Component({
  selector: 'app-generic-sbom',
  imports: [
    PopoverDirective,
    NgTemplateOutlet,
    PageToolbarComponent,
    PageToolbarSubjectDirective,
    SearchBoxComponent,
    ToolbarDirective,
    BreadcrumbModule,
    ButtonModule,
    DialogModule,
    PopoverModule,
    CytoscapeGraphComponent,
    GenericReportsCompareComponent,
    SbomNavigatorComponent,
    SbomQuickInfoComponent,
    SelectButtonModule,
    FormsModule,
    SplitterModule,
    TrivyTableComponent,
    PairedOptionsSelectorComponent,
  ],
  templateUrl: './generic-sbom.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './generic-sbom.component.scss',
})
export class GenericSbomComponent implements OnInit {
  private readonly kubernetesContextService = inject(KubernetesContextStateService);
  private readonly persistence = inject(PersistenceService);

  // false where the report is not one of many (e.g. a scan on demand result)
  isImageSelectorVisible = input<boolean>(true);
  // the chosen view (navigator / graph) is remembered per stateKey; a host that does not want that turns it off
  isViewModePersisted = input<boolean>(true);

  dataDtos = input<GenericSbomReportMinimalDto[]>([]);
  fullSbomDataDto = input<GenericSbomReportDto | undefined>();
  isStatic = input<boolean>(false);
  multiHeaderActions = input<MultiHeaderAction[]>([]);
  // a page with a toolbar (the SBOM pages): the image selector and these actions go to the toolbar in the nav bar (the
  // ids are sent by multiActionEventChange, as the header actions were); null (e.g. a scan on demand result): no toolbar
  toolbarActions = input<PageToolbarAction[] | null>(null);
  stateKey = input.required<string>();
  isCompareDependantOnExternalData = input<boolean>(false);
  compareFirstSelectedDto = input<GenericSbomReportDto | undefined>();
  compareSecondSelectedDto = input<GenericSbomReportDto | undefined>();

  isTableLoading = model<boolean>(false);
  selectedImageId = model<string | undefined>();

  multiActionEventChange = output<string>();
  refreshRequestedChange = output<void>();
  fullSbomDataDtoRequestedChange = output<void>();

  compareFirstDtoRequested = output<string>();
  compareSecondDtoRequested = output<string>();

  // the selector above the package list (not when it is in the toolbar)
  // the image pill of the toolbar: name:tag of the selected image, the full reference in its tooltip
  protected readonly isImagePickerOpen = signal<boolean>(false);
  private readonly imagePickerPopover = viewChild<Popover>('imagePickerPopover');
  private readonly packagesTable = viewChild<TrivyTableComponent<GenericSbomReportDetailDto>>('packagesTable');
  private readonly selectedImageDto = computed(() => {
    const uid = this.selectedImageId();
    return uid ? this.dataDtos().find((x) => x.uid === uid) : undefined;
  });
  protected readonly selectedImageLabel = computed(() => {
    const dto = this.selectedImageDto();
    return dto ? `${dto.imageName}:${dto.imageTag}` : undefined;
  });
  protected readonly selectedImageTitle = computed(() => {
    const dto = this.selectedImageDto();
    return dto ? `${dto.imageRegistry}/${dto.imageName}:${dto.imageTag}\n${dto.digest}` : 'Select an image';
  });

  // the popover is not dismissed by Optimus: the menus of its selects live in the body and a click there would count as
  // outside. A click closes it unless it is in it, on the pill or in such a menu
  @HostListener('document:click', ['$event'])
  protected closeImagePickerOnOutsideClick(event: Event) {
    const popover = this.imagePickerPopover();
    const target = event.target as Node | null;
    if (!popover?.overlayVisible || !target) return;
    const inside =
      popover.container?.contains(target) ||
      popover.target?.contains?.(target) ||
      (target instanceof Element && !!target.closest('.tod-home-filter-panel'));
    if (!inside) popover.hide();
  }

  protected readonly isSelectorInPanel = computed(() => this.isImageSelectorVisible() && !this.toolbarActions());

  // the actions of the toolbar work on the loaded SBOM of the selected image: disabled until there is one
  protected readonly resolvedToolbarActions = computed<PageToolbarAction[]>(() => {
    const hasData = !!this.fullSbomDataDto();
    return (this.toolbarActions() ?? []).map((action) =>
      action.id === 'goToDetailedPage' ? action : { ...action, disabled: !hasData },
    );
  });

  // all the images (the compare dialog gets them all)
  namespacedImageDtos?: PairedOptionsDto[];
  // the images of the selector: all, or only the active ones (with a vulnerability report); the selected image is always
  // kept, as the selector drops a selection that is not in its list
  selectorImageDtos?: PairedOptionsDto[];
  // true: only the active images in the selector; saved per page
  readonly isActiveOnly = signal<boolean>(true);
  // the namespace picked in the selector (its own model, bound both ways); the counts are for it when there is one
  readonly selectedNamespace = signal<string | undefined>(undefined);
  private readonly countedImages = computed(() => {
    const namespace = this.selectedNamespace();
    const images = this.dataDtos();

    return namespace ? images.filter((x) => namespacesOf(x).includes(namespace)) : images;
  });
  readonly imagesFilterOptions = computed(() => {
    const images = this.countedImages();

    return [
      { value: true, label: `Active (${images.filter((x) => x.hasVulnerabilityReport).length})` },
      { value: false, label: `All (${images.length})` },
    ];
  });

  protected readonly sbomIndex = computed<SbomIndex>(() => {
    const details = this.fullSbomDataDto()?.details ?? [];
    const byBomRef = new Map<string, GenericSbomReportDetailDto>();
    const order = new Map<string, number>();
    const parentsByBomRef = new Map<string, GenericSbomReportDetailDto[]>();

    details.forEach((detail, position) => {
      if (!byBomRef.has(detail.bomRef)) {
        byBomRef.set(detail.bomRef, detail);
        order.set(detail.bomRef, position);
      }
      for (const dependencyId of detail.dependsOn ?? []) {
        const parents = parentsByBomRef.get(dependencyId);
        if (!parents) {
          parentsByBomRef.set(dependencyId, [detail]);
        } else if (parents[parents.length - 1] !== detail) {
          parents.push(detail);
        }
      }
    });

    return { byBomRef, order, parentsByBomRef };
  });

  // #region dependsOnTable data
  selectedSbomDetail: SelectedDtosEvent<GenericSbomReportDetailDto> = { source: 'programmatic', selectedDtos: [] };
  selectedSbomDetailDto?: GenericSbomReportDetailDto;
  dependsOnBoms: GenericSbomReportDetailDto[] = [];
  // the packages of the list the search keeps (all of them without a search)
  protected visibleDependsOnBoms: GenericSbomReportDetailDto[] = [];

  // --- the severities filter of the toolbar (kept per page): here it hides, it does not filter the packages: the counter
  // columns, the badges of the graphs and the counts of the quick info of the other severities are not shown ---
  readonly severityIds = signal<number[]>([...pageToolbarDefaultSeverityIds]);
  // only with the toolbar (it holds the filter); without (e.g. a scan on demand result) all the severities are shown
  protected readonly visibleSeverityIds = computed<ReadonlySet<number> | null>(() =>
    this.toolbarActions() ? new Set(this.severityIds()) : null,
  );
  protected readonly hiddenSeverityFields = computed(() => sbomHiddenSeverityFields(this.visibleSeverityIds()));
  // the badges of the full graph, set on its nodes as the filter changes (no new layout)
  protected readonly graphNodeSeverities = signal<ReadonlyMap<string, number | null> | null>(null);
  // the kept severities are read in ngOnInit: until then nothing is written over them
  private isSeveritiesRestored = false;

  // --- the search of the SBOM (the box in the header of the package list): the name, a license or the layer of a package ---
  readonly search = signal<string>('');
  // the packages of the whole SBOM it matches (null: no search): the list keeps them, the graph highlights them, the
  // navigator dims the others
  protected readonly matchedBomRefs = computed<ReadonlySet<string> | null>(() => {
    const term = ReportSearchUtils.normalize(this.search());
    if (!term) return null;
    const details = this.fullSbomDataDto()?.details ?? [];
    return new Set(
      details
        .filter((detail) =>
          ReportSearchUtils.textsMatch([detail.name, ...(detail.licenses ?? []), ...sbomLayerTexts(detail)], term),
        )
        .map((detail) => detail.bomRef),
    );
  });
  deletedDependsOnBom: GenericSbomReportDetailDto[] = [];

  dependsOnTableColumns: TrivyTableColumn[] = [...genericSbomReportSlimDetailColumns];
  // #endregion

  // #region right side: navigator (neighbours table, quick info, small graph) or the full graph, and the dive breadcrumb
  readonly viewMode = signal<GenericSbomViewMode>(DEFAULT_VIEW_MODE);
  // the view switch: icons only, the label is the tooltip and the aria label
  readonly viewModeOptions: { value: GenericSbomViewMode; icon: string; label: string }[] = [
    { value: 'graph', icon: 'pi pi-share-alt', label: 'Full graph view' },
    { value: 'navigator', icon: 'pi pi-list', label: 'Neighbours view' },
  ];

  // the breadcrumb of the dives, shared by both views (the graph's own is hidden); every dive goes through showNode
  readonly navigation = new GraphNavigation({
    getNodeName: (nodeId) => this.sbomIndex().byBomRef.get(nodeId)?.name ?? undefined,
    onNavigate: (nodeId) => this.onActiveNodeIdChange(nodeId),
  });

  // the level of each package of the dive set (the package list), for the navigator's table; set per dive,
  // so hiding nodes in the full graph does not change it
  levelByBomRef = new Map<string, SbomNeighbourLevel>();
  // #endregion

  // the full graph view's quick info: the hovered node only
  hoveredSbomDetailDto?: GenericSbomReportDetailDto;
  nodeDataDtos: NodeDataDto[] = [];
  // the packages and the main one of the full graph as last built (a new grouping builds its nodes again from them)
  private graphRows: GenericSbomReportDetailDto[] = [];
  private graphMainBomRef?: string;

  // --- the grouping of the full graph (a select button over it, while it is shown; kept per page) ---
  readonly graphGroupBy = signal<GenericSbomGraphGroupBy>('type');
  readonly graphGroupByOptions: { value: GenericSbomGraphGroupBy; label: string }[] = [
    { value: 'type', label: 'Package type' },
    { value: 'layer', label: 'Layer' },
  ];
  selectedSbomDetailBomRef?: string;

  isTrivyReportsCompareVisible = signal<boolean>(false);
  comparedTableColumns: TrivyTableColumn[] = [...genericSbomReportComparedColumns];
  protected readonly compareSearchSpec = genericSbomReportCompareSearchSpec;

  // stacked (below md or in portrait): the package list on top, the navigator / graph under it, each the full width
  protected readonly isStacked = inject(ViewportService).isStacked;
  protected readonly sidePanelSizes: [number, number] = [35, 65];
  protected readonly stackedPanelSizes: [number, number] = [50, 50];

  constructor() {
    // the severities filter: kept, and the badges of the graph follow it
    effect(() => {
      const severityIds = this.severityIds();
      untracked(() => {
        if (this.isSeveritiesRestored) this.persistence.setObject(this.severitiesStorageKey(), severityIds);
        this.refreshGraphNodeSeverities();
      });
    });
    // a new search: the list keeps its packages
    effect(() => {
      this.matchedBomRefs();
      untracked(() => this.refreshVisibleDependsOnBoms());
    });
    // an image picked in the popover closes it
    effect(() => {
      const uid = this.selectedImageId();
      if (uid) untracked(() => this.imagePickerPopover()?.hide());
    });

    let initialized = false;

    effect(() => {
      // also runs for an empty list, so the selector is cleared when there is nothing to show
      this.getNamespacedImageDtos();
    });

    effect(() => {
      // the filter and the selection decide what the selector lists (the selected image always stays in)
      this.isActiveOnly();
      this.selectedImageId();
      untracked(() => this.updateSelectorImageDtos());
    });

    effect(() => {
      const fullSbomDataDto = this.fullSbomDataDto();
      if (fullSbomDataDto) {
        untracked(() => {
          this.navigation.init(fullSbomDataDto.rootNodeBomRef ?? undefined);
          this.showNode(fullSbomDataDto.rootNodeBomRef ?? '');
        });
      }
    });

    effect(() => {
      const selectedImageId = this.selectedImageId();
      // without the image selector there is no selection: the report is given as is (e.g. a scan on demand result),
      // and an undefined selectedImageId must not reset it
      if (!this.isImageSelectorVisible()) return;
      // only a change of the selected image triggers this, not the arrival of the report
      const currentDto = untracked(() => this.fullSbomDataDto());
      // avoid re-selecting the same image
      if (selectedImageId === currentDto?.uid) return;

      if (currentDto) {
        this.fullSbomDataDtoRequestedChange.emit();
        this.resetAllRelatedData();
      }
    });

    effect(() => {
      const ctx = this.kubernetesContextService.selectedContext();
      if (!ctx) return;

      if (!initialized) {
        initialized = true;
        return; // skip initial run
      }

      // the page asks for the images of the new context (DataPageBase); without the image selector the report is given as
      // is (e.g. a scan on demand result): it is not of a context, and nobody would load it again
      untracked(() => {
        if (this.isImageSelectorVisible()) this.resetImages();
      });
    });
  }

  ngOnInit() {
    const saved = this.isViewModePersisted() ? this.persistence.getString(this.viewModeStorageKey()) : null;
    if (saved === 'navigator' || saved === 'graph') {
      this.viewMode.set(saved);
    }
    this.isActiveOnly.set(this.persistence.getString(this.activeOnlyStorageKey()) !== 'false');
    if (this.persistence.getString(this.graphGroupByStorageKey()) === 'layer') this.graphGroupBy.set('layer');
    const severities = this.persistence.getObject<unknown>(this.severitiesStorageKey());
    const restored = Array.isArray(severities)
      ? severities.filter((x): x is number => typeof x === 'number' && x >= 0 && x <= 4)
      : [];
    if (restored.length) this.severityIds.set([...restored].sort((a, b) => a - b));
    this.isSeveritiesRestored = true;
  }

  setActiveOnly(isActiveOnly: boolean | null) {
    // a select button can be unselected by a click on the selected option: the filter stays
    if (isActiveOnly === null) {
      return;
    }
    this.isActiveOnly.set(isActiveOnly);
    this.persistence.setBoolean(this.activeOnlyStorageKey(), isActiveOnly);
  }

  private severitiesStorageKey(): string {
    return `genericSbom.severities.${this.stateKey()}`;
  }

  private activeOnlyStorageKey(): string {
    return `genericSbom.activeOnly.${this.stateKey()}`;
  }

  setViewMode(viewMode: GenericSbomViewMode | null) {
    // a select button can be unselected by a click on the selected option: the view stays
    if (!viewMode) {
      return;
    }
    this.viewMode.set(viewMode);
    if (this.isViewModePersisted()) {
      this.persistence.setString(this.viewModeStorageKey(), viewMode);
    }
  }

  private viewModeStorageKey(): string {
    return `genericSbom.viewMode.${this.stateKey()}`;
  }

  onBreadcrumbItemClick(event: BreadcrumbItemClickEvent) {
    this.navigation.onItemClick(event);
  }

  onDiveRequested(bomRef: string) {
    // already the dive root: a dive would only reset the selection
    if (this.levelByBomRef.get(bomRef) === 'Base') {
      return;
    }
    this.onActiveNodeIdChange(bomRef);
  }

  // the Select button of a navigator row: that package becomes the selected row of the list (the navigator then shows
  // it); a package not in the list (outside the dive, or hidden in the full graph) is not selectable
  onSelectRequested(bomRef: string) {
    const dto = this.dependsOnBoms.find((x) => x.bomRef === bomRef);
    if (!dto) {
      return;
    }
    this.selectedSbomDetailDto = dto;
    this.selectedSbomDetailBomRef = dto.bomRef;
    // chosen by the user: the list does not scroll to it
    this.selectedSbomDetail = { source: 'user', selectedDtos: [dto] };
  }

  onRefreshRequested() {
    this.resetImages();

    this.refreshRequestedChange.emit();
  }

  private resetImages() {
    this.namespacedImageDtos = undefined;
    this.selectorImageDtos = undefined;
    this.resetAllRelatedData();
  }

  private resetAllRelatedData() {
    this.setDependsOnBoms([]);
    this.deletedDependsOnBom = [];
    this.nodeDataDtos = [];
    this.levelByBomRef = new Map();
    this.selectedSbomDetailDto = undefined;
    this.selectedSbomDetailBomRef = undefined;
    this.selectedSbomDetail = { source: 'programmatic', selectedDtos: [] };
    this.hoveredSbomDetailDto = undefined;
    this.rowExpandResponse = undefined;
    this.navigation.clear();
  }

  // #region Image selector data
  // one row per namespace of an image (the same uid in each), as in the compare of the vulnerability reports
  getNamespacedImageDtos() {
    this.namespacedImageDtos =
      this.dataDtos()?.flatMap((x) =>
        namespacesOf(x).map(
          (namespaceName) =>
            ({
              uid: x.uid ?? '',
              firstOption: namespaceName,
              secondOption: `${x.imageName ?? ''}:${x.imageTag ?? ''}`,
              icon: x.hasVulnerabilityReport ? 'security' : undefined,
            }) as PairedOptionsDto,
        ),
      ) ?? [];
    this.updateSelectorImageDtos();
  }

  private updateSelectorImageDtos() {
    const all = this.namespacedImageDtos;
    if (!all || !this.isActiveOnly()) {
      this.selectorImageDtos = all;
      return;
    }
    const activeUids = new Set(
      this.dataDtos()
        .filter((x) => x.hasVulnerabilityReport)
        .map((x) => x.uid),
    );
    const selectedImageId = this.selectedImageId();
    this.selectorImageDtos = all.filter((x) => activeUids.has(x.uid) || x.uid === selectedImageId);
  }
  // #endregion

  // #region Get Parent and Children Nodes
  /** Builds the table and graph data around a node and selects that node. */
  private showNode(nodeId: string) {
    this.getDataDtosByNodeId(nodeId);
    this.navigation.update(nodeId);
    // the other packages start from the top; the list then scrolls to the base one, unless a search or a filter hides it
    untracked(this.packagesTable)?.scrollToTop();
    const baseSbomDetailDto = this.dependsOnBoms.find((x) => x.level == 'Base');
    if (!baseSbomDetailDto) {
      return;
    }
    this.selectedSbomDetailDto = baseSbomDetailDto;
    this.selectedSbomDetailBomRef = baseSbomDetailDto.bomRef ?? undefined;
    this.selectedSbomDetail = { source: 'programmatic', selectedDtos: [baseSbomDetailDto] };
  }

  private setDependsOnBoms(rows: GenericSbomReportDetailDto[]) {
    this.dependsOnBoms = rows;
    this.refreshVisibleDependsOnBoms();
  }

  private refreshGraphNodeSeverities() {
    const visible = this.visibleSeverityIds();
    // all the packages of the graph, also the ones hidden in it (they can be shown again)
    this.graphNodeSeverities.set(new Map(this.graphRows.map((x) => [x.bomRef, sbomWorstSeverity(x, visible)])));
  }

  private refreshVisibleDependsOnBoms() {
    const matched = this.matchedBomRefs();
    this.visibleDependsOnBoms = matched ? this.dependsOnBoms.filter((x) => matched.has(x.bomRef)) : this.dependsOnBoms;
  }

  private getDataDtosByNodeId(nodeId: string) {
    this.setDependsOnBoms([]);
    this.deletedDependsOnBom = [];
    const index = this.sbomIndex();
    const sbomDetailDtos: GenericSbomReportDetailDto[] = [];
    const rootSbomDetailDto = index.byBomRef.get(nodeId);
    if (rootSbomDetailDto) {
      const rootSbomExtended: GenericSbomReportDetailDto = {
        ...rootSbomDetailDto,
        level: 'Base',
        group: getSbomGroupName(rootSbomDetailDto),
      };
      sbomDetailDtos.push(rootSbomExtended);
      this.getDirectParentsSbomDtos(rootSbomExtended, sbomDetailDtos, index);
      const seenBomRefs = new Set(sbomDetailDtos.map((x) => x.bomRef));
      this.getChildrenSbomDtos(rootSbomExtended, nodeId, sbomDetailDtos, seenBomRefs, index);
    }

    this.setDependsOnBoms(sbomDetailDtos);
    this.levelByBomRef = new Map(sbomDetailDtos.filter((x) => x.level).map((x) => [x.bomRef, x.level!]));
    this.graphRows = sbomDetailDtos;
    this.graphMainBomRef = nodeId;
    this.buildGraphNodes();
  }

  // the nodes of the full graph, grouped as chosen (a new array: the graph draws them again)
  private buildGraphNodes() {
    const groupBy = this.graphGroupBy();
    const visibleSeverityIds = this.visibleSeverityIds();
    this.nodeDataDtos = this.graphRows.map((x) => ({
      id: x.bomRef ?? undefined,
      dependsOn: x.dependsOn,
      name: x.name,
      groupName: groupBy === 'layer' ? getSbomLayerGroupName(x) : x.group,
      isMain: x.bomRef == this.graphMainBomRef,
      severity: sbomWorstSeverity(x, visibleSeverityIds),
    }));
    // the new nodes have their severities: the ones set over the nodes before do not apply to them
    this.graphNodeSeverities.set(null);
  }

  setGraphGroupBy(groupBy: GenericSbomGraphGroupBy | null) {
    // a select button can be unselected by a click on the selected option: the grouping stays
    if (!groupBy || groupBy === this.graphGroupBy()) {
      return;
    }
    this.graphGroupBy.set(groupBy);
    this.persistence.setString(this.graphGroupByStorageKey(), groupBy);
    this.buildGraphNodes();
  }

  private graphGroupByStorageKey(): string {
    return `genericSbom.graphGroupBy.${this.stateKey()}`;
  }

  private getDirectParentsSbomDtos(
    sded: GenericSbomReportDetailDto,
    sdeds: GenericSbomReportDetailDto[],
    index: SbomIndex,
  ) {
    const parents = (index.parentsByBomRef.get(sded.bomRef ?? '') ?? []).map((y) => {
      const parentSbom: GenericSbomReportDetailDto = {
        ...y,
        level: 'Ancestor',
        group: getSbomGroupName(y),
        dependsOn: [sded.bomRef ?? ''],
      };
      return parentSbom;
    });

    sdeds.push(...parents);
  }

  private getChildrenSbomDtos(
    sded: GenericSbomReportDetailDto,
    baseBomRef: string,
    sdeds: GenericSbomReportDetailDto[],
    seenBomRefs: Set<string>,
    index: SbomIndex,
  ) {
    if (!sded?.dependsOn) {
      return;
    }
    const newSbomDetailDtos = [...new Set(sded.dependsOn)]
      .filter((id) => !seenBomRefs.has(id))
      .map((id) => index.byBomRef.get(id))
      .filter((x): x is GenericSbomReportDetailDto => !!x)
      .sort((a, b) => (index.order.get(a.bomRef) ?? 0) - (index.order.get(b.bomRef) ?? 0))
      .map((y) => {
        const childSbom: GenericSbomReportDetailDto = {
          ...y,
          level: sded.bomRef == baseBomRef ? 'Child' : 'Descendant',
          group: getSbomGroupName(y),
        };
        return childSbom;
      });
    sdeds.push(...newSbomDetailDtos);
    newSbomDetailDtos.forEach((x) => seenBomRefs.add(x.bomRef));
    newSbomDetailDtos.forEach((sbomDetailDto) =>
      this.getChildrenSbomDtos(sbomDetailDto, baseBomRef, sdeds, seenBomRefs, index),
    );
  }
  // #endregion

  onHoveredNodeDtoChange(nodeId: string | undefined) {
    this.hoveredSbomDetailDto = nodeId ? this.sbomIndex().byBomRef.get(nodeId) : undefined;
  }

  onActiveNodeIdChange(event: string) {
    if (this.sbomIndex().byBomRef.has(event)) {
      this.showNode(event);
    }
  }

  onTableSelectedRowChange(event: SelectedDtosEvent<GenericSbomReportDetailDto>) {
    if (event.selectedDtos.length == 0) {
      this.selectedSbomDetailDto = undefined;
      this.selectedSbomDetailBomRef = undefined;
    } else {
      const dataDto = event.selectedDtos[0];
      this.selectedSbomDetailDto = dataDto;
      this.selectedSbomDetailBomRef = dataDto.bomRef ?? undefined;
    }
  }

  // the graph also reports the selections it was given: one already selected here changes nothing (and must not cancel the
  // scroll of the list to it); any other was made by the user, so the list does not scroll to it
  onNodeIdChange(nodeId: string | undefined) {
    if (nodeId && nodeId === this.selectedSbomDetailBomRef) {
      return;
    }
    if (nodeId) {
      const sbomReportDetailDto = this.dependsOnBoms?.find((x) => x.bomRef == nodeId);
      if (sbomReportDetailDto) {
        this.selectedSbomDetailDto = sbomReportDetailDto;
        this.selectedSbomDetail = { source: 'user', selectedDtos: [sbomReportDetailDto] };
      }
    } else {
      this.selectedSbomDetailDto = undefined;
      this.selectedSbomDetail = { source: 'user', selectedDtos: [] };
    }
    this.selectedSbomDetailBomRef = nodeId;
  }

  onDeletedNodeIds(nodeIds: string[] | undefined) {
    this.deletedDependsOnBom.push(...(this.dependsOnBoms?.filter((x) => nodeIds?.includes(x.bomRef ?? '')) ?? []));
    this.setDependsOnBoms(this.dependsOnBoms?.filter((x) => !nodeIds?.includes(x.bomRef ?? '')));
  }

  onUndeletedNodeIds(nodeIds: string[] | undefined) {
    const undeletedSboms = this.deletedDependsOnBom.filter((x) => nodeIds?.includes(x.bomRef ?? ''));
    this.deletedDependsOnBom = this.deletedDependsOnBom.filter((x) => !nodeIds?.includes(x.bomRef ?? ''));
    this.setDependsOnBoms([...(this.dependsOnBoms || []), ...undeletedSboms]);
  }

  onCompareFirstDtoRequested(uid: string) {
    this.compareFirstDtoRequested.emit(uid);
  }

  onCompareSecondDtoRequested(uid: string) {
    this.compareSecondDtoRequested.emit(uid);
  }

  onMultiHeaderActionRequested(event: string) {
    switch (event) {
      case 'Dive In': {
        const bomRefId = this.selectedSbomDetailDto?.bomRef ?? undefined;
        if (bomRefId) {
          this.onActiveNodeIdChange(bomRefId);
        }
        break;
      }
      case 'Compare with...':
        this.goToComparePage();
        break;
      default:
        // let the parent handle it
        this.multiActionEventChange.emit(event);
    }
  }

  private goToComparePage() {
    if (!this.fullSbomDataDto() || !this.namespacedImageDtos) return;

    this.isTrivyReportsCompareVisible.set(true);
  }

  rowExpandResponse?: TrivyTableExpandRowData<GenericSbomReportDetailDto>;
  onRowExpandChange(dto: GenericSbomReportDetailDto) {
    this.rowExpandResponse = {
      rowKey: dto,
      colStyles: [
        { width: '70px', 'min-width': '70px', height: '50px' },
        {
          'white-space': 'normal',
          display: 'flex',
          'align-items': 'center',
          height: '50px',
        },
      ],
      // the licenses first (one line, joined), then the properties of the package
      details: [
        [{ label: 'Licenses' }, { label: (dto.licenses ?? []).join(', ') || 'N/A' }],
        ...(dto.properties ?? []).map(({ name, value }) => [{ label: name }, { label: value }]),
      ],
    };
  }

  /** Double click on the gutter restores the default panel sizes (and the saved ones). */
  onSplitterDoubleClick(event: MouseEvent, splitter: Splitter, defaultSizes: number[]) {
    resetSplitterSizes(event, splitter, defaultSizes);
  }
}
