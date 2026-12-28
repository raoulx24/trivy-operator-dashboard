import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  input,
  linkedSignal,
  output,
  signal,
  untracked,
  viewChild,
} from '@angular/core';

import {
  sbomNavigatorColumns,
  sbomNavigatorDiveField,
  sbomNavigatorSelectField,
} from '../generic-sbom/generic-sbom.constants';
import { sbomHiddenSeverityFields, sbomWorstSeverity } from '../generic-sbom/generic-sbom.severity';
import { GenericSbomReportDetailDto, SbomIndex } from '../generic-sbom/generic-sbom.types';
import { LayeredGraphComponent } from '../layered-graph/layered-graph.component';
import {
  LayeredGraphBadge,
  LayeredGraphColumn,
  LayeredGraphEdge,
  LayeredGraphNode,
} from '../layered-graph/layered-graph.types';
import { SbomQuickInfoComponent } from '../sbom-quick-info/sbom-quick-info.component';
import { TrivyTableComponent } from '../trivy-table/trivy-table.component';
import { SelectedDtosEvent, TrivyTableColumn, TrivyTableExpandRowData } from '../trivy-table/trivy-table.types';
import { SbomNeighbourLevel, SbomNeighbourRow } from './sbom-navigator.types';

import { SeverityUtils } from '@shared/utils/severity.utils';

// the nodes of a layer of the graph: up to this many are one row, up to twice as many two rows, ... (spread evenly)
const GRAPH_NODES_PER_ROW = 3;
// the text of the vulnerabilities badge of a node (its color says the worst severity)
const VULNERABILITIES_BADGE_TEXT = '!';

// the badge of a package with vulnerabilities: in the color of the worst severity (critical first), the one of the
// severity pills of the app (the same in both modes); none without any (no counts, or all of them 0)
function vulnerabilityBadge(
  dto: GenericSbomReportDetailDto,
  visibleSeverityIds: ReadonlySet<number> | null,
): LayeredGraphBadge | null {
  const worst = sbomWorstSeverity(dto, visibleSeverityIds);
  if (worst === null) {
    return null;
  }

  return {
    text: VULNERABILITIES_BADGE_TEXT,
    color: SeverityUtils.getCssColor(worst),
    textColor: 'var(--tod-severity-badge-text)',
  };
}

// the direct neighbours of one SBOM package (an SBOM is a graph, so a package can be used by several others): one
// table (used by, then depends on), the quick info of the node hovered in the graph, and a small layered graph
// the table's actions are the dive and the select buttons of each row; a click selects a package in the table and in
// the graph together (not in generic-sbom's list), and a double click in the graph selects the package in generic-sbom's list (as the Select button)
@Component({
  selector: 'app-sbom-navigator',
  standalone: true,
  imports: [LayeredGraphComponent, SbomQuickInfoComponent, TrivyTableComponent],
  templateUrl: './sbom-navigator.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // a flex column of the height of the host's cell: the table and the graph share what the quick info leaves
  host: { class: 'flex flex-col gap-1 min-h-0' },
})
export class SbomNavigatorComponent {
  index = input.required<SbomIndex>();
  // the package shown
  bomRef = input<string | undefined>();
  // the level of each package of the dive set; a neighbour that is not in it cannot be selected on the left
  levelByBomRef = input<Map<string, SbomNeighbourLevel>>(new Map());
  stateKey = input.required<string>();
  // the packages a search of the page matches (null: no search): the other neighbours are dimmed, in the table and in the
  // graph (dimmed, not hidden: the navigator shows where a package sits)
  matchedBomRefs = input<ReadonlySet<string> | null>(null);
  // the severities shown (the severities filter of the page; null: all): the others have no column, no badge, no count
  visibleSeverityIds = input<ReadonlySet<number> | null>(null);
  protected readonly hiddenColumnFields = computed(() => sbomHiddenSeverityFields(this.visibleSeverityIds()));
  protected readonly rowDimmer = computed(() => {
    const matched = this.matchedBomRefs();
    return matched ? (row: SbomNeighbourRow) => !matched.has(row.bomRef) : undefined;
  });
  protected readonly dimmedNodeIds = computed<ReadonlySet<string> | null>(() => {
    const matched = this.matchedBomRefs();
    if (!matched) return null;
    return new Set(
      this.graph()
        .nodes.map((x) => x.id)
        .filter((id) => !matched.has(id)),
    );
  });

  // the bomRef to refocus generic-sbom on
  diveRequested = output<string>();
  // the bomRef to select in generic-sbom's list (the Select button of a row; the navigator then shows that package)
  selectRequested = output<string>();

  readonly columns: TrivyTableColumn[] = [...sbomNavigatorColumns];

  private readonly neighboursTable = viewChild<TrivyTableComponent<SbomNeighbourRow>>('neighboursTable');

  constructor() {
    // the neighbours of another package (or of another SBOM) start from the top
    effect(() => {
      this.bomRef();
      this.index();
      untracked(this.neighboursTable)?.scrollToTop();
    });
  }

  readonly rows = computed<SbomNeighbourRow[]>(() => {
    const bomRef = this.bomRef();
    const index = this.index();
    if (!bomRef) {
      return [];
    }
    const levelByBomRef = this.levelByBomRef();
    const toRow = (dto: GenericSbomReportDetailDto, direction: SbomNeighbourRow['direction']): SbomNeighbourRow => ({
      ...dto,
      rowKey: `${direction}|${dto.bomRef}`,
      direction,
      directionIcon: direction === 'Used by' ? 'pi pi-arrow-up' : 'pi pi-arrow-down',
      isSelectDisabled: !levelByBomRef.has(dto.bomRef),
    });

    return [
      ...this.usedBy(bomRef, index).map((x) => toRow(x, 'Used by')),
      ...this.dependsOn(bomRef, index).map((x) => toRow(x, 'Depends on')),
    ];
  });

  // the small graph, in three layers (top to bottom): the parents (Used by), the shown package, its children (Depends on)
  readonly graphColumns: LayeredGraphColumn[] = [
    {
      label: 'Used by',
      color: 'var(--tod-layered-graph-sbom-parent)',
      textColor: 'var(--tod-layered-graph-sbom-parent-text)',
      maxPerRow: GRAPH_NODES_PER_ROW,
    },
    {
      label: 'Package',
      color: 'var(--tod-layered-graph-sbom-current)',
      textColor: 'var(--tod-layered-graph-sbom-current-text)',
      maxPerRow: GRAPH_NODES_PER_ROW,
    },
    {
      label: 'Depends on',
      color: 'var(--tod-layered-graph-sbom-child)',
      textColor: 'var(--tod-layered-graph-sbom-child-text)',
      maxPerRow: GRAPH_NODES_PER_ROW,
    },
  ];

  // each node: its name, a pill with how many parents and children it has in the whole report (not only the ones drawn),
  // and a badge in the color of its worst severity when it has vulnerabilities (the counts are in the quick info, on
  // hover)
  readonly graph = computed<{ nodes: LayeredGraphNode[]; edges: LayeredGraphEdge[] }>(() => {
    const visibleSeverityIds = this.visibleSeverityIds();
    const bomRef = this.bomRef();
    const index = this.index();
    const dto = bomRef ? index.byBomRef.get(bomRef) : undefined;
    if (!bomRef || !dto) {
      return { nodes: [], edges: [] };
    }
    const children = this.dependsOn(bomRef, index).filter((x) => x.bomRef !== bomRef);
    const childIds = new Set(children.map((x) => x.bomRef));
    // a parent that is also a child (a cycle) is drawn once, with the children
    const parents = this.usedBy(bomRef, index).filter((x) => !childIds.has(x.bomRef) && x.bomRef !== bomRef);
    const toNode = (x: GenericSbomReportDetailDto, column: number): LayeredGraphNode => ({
      id: x.bomRef,
      column,
      label: x.name,
      // filled triangles and a narrow no-break space (U+202F): a thin arrow next to a digit reads as a "1"
      tag: [
        `▲ ${index.parentsByBomRef.get(x.bomRef)?.length ?? 0}`,
        `▼ ${this.dependsOnCount(x, index)}`,
      ],
      badge: vulnerabilityBadge(x, visibleSeverityIds),
    });

    return {
      nodes: [...parents.map((x) => toNode(x, 0)), toNode(dto, 1), ...children.map((x) => toNode(x, 2))],
      edges: [
        ...parents.map((x) => ({ from: x.bomRef, to: bomRef })),
        ...children.map((x) => ({ from: bomRef, to: x.bomRef })),
      ],
    };
  });

  // the quick info: the node hovered in the graph only (the table does not feed it)
  readonly hoveredDto = signal<GenericSbomReportDetailDto | undefined>(undefined);

  // the package selected in the small graph and in the table, kept the same in both (a click in either one); back to
  // none for another shown package (the graph then starts with its main node selected, which has no row)
  readonly selectedNodeId = linkedSignal<string | undefined>(() => {
    this.bomRef();
    this.index();

    return undefined;
  });
  // the table's side: the row of the selected package (the first one, if it is both a parent and a child), from code,
  // so the table scrolls to it
  readonly tableSelection = computed<SelectedDtosEvent<SbomNeighbourRow>>(() => {
    const nodeId = this.selectedNodeId();
    const row = nodeId ? this.rows().find((x) => x.bomRef === nodeId) : undefined;

    return { source: 'programmatic', selectedDtos: row ? [row] : [] };
  });

  onTableSelectionChange(event: SelectedDtosEvent<SbomNeighbourRow>) {
    this.selectedNodeId.set(event.selectedDtos[0]?.bomRef ?? undefined);
  }

  // the graph's side: the selected package, or the shown one when none is (it starts with it, as there is no row for it)
  readonly graphSelection = computed<string>(() => this.selectedNodeId() ?? this.bomRef() ?? '');

  // a click on the selected node unselects it (null): the graph goes back to the shown package
  onGraphSelectedNodeIdChange(nodeId: string | null) {
    this.selectedNodeId.set(nodeId ?? undefined);
  }

  // the expanded row shows the package's properties, as in generic-sbom's package list
  readonly rowExpand = signal<TrivyTableExpandRowData<SbomNeighbourRow> | undefined>(undefined);

  onRowExpand(row: SbomNeighbourRow) {
    this.rowExpand.set({
      rowKey: row,
      colStyles: [
        { width: '70px', 'min-width': '70px', height: '50px' },
        { 'white-space': 'normal', display: 'flex', 'align-items': 'center', height: '50px' },
      ],
      details: (row.properties ?? []).map(({ name, value }) => [{ label: name }, { label: value }]),
    });
  }

  onRowAction(event: { row: SbomNeighbourRow; col: string }) {
    if (!event.row.bomRef) {
      return;
    }
    if (event.col === sbomNavigatorDiveField) {
      this.diveRequested.emit(event.row.bomRef);
    } else if (event.col === sbomNavigatorSelectField && !event.row.isSelectDisabled) {
      this.selectRequested.emit(event.row.bomRef);
    }
  }

  onHoveredNodeIdChange(nodeId: string | undefined) {
    this.hoveredDto.set(nodeId ? this.index().byBomRef.get(nodeId) : undefined);
  }

  // a double click on a node of the small graph: the same as the Select button of its row, it selects the package in
  // generic-sbom's list (the navigator then shows it); not for a package outside the dive set (its Select is disabled)
  onGraphNodeActivated(nodeId: string) {
    if (this.levelByBomRef().has(nodeId)) {
      this.selectRequested.emit(nodeId);
    }
  }

  // how many children a package has (the ones the table and the graph would show)
  private dependsOnCount(dto: GenericSbomReportDetailDto, index: SbomIndex): number {
    return new Set(dto.dependsOn?.filter((id) => index.byBomRef.has(id)) ?? []).size;
  }

  private usedBy(bomRef: string, index: SbomIndex): GenericSbomReportDetailDto[] {
    return [...(index.parentsByBomRef.get(bomRef) ?? [])];
  }

  // direct dependencies only, deduplicated, in report order
  private dependsOn(bomRef: string, index: SbomIndex): GenericSbomReportDetailDto[] {
    const dto = index.byBomRef.get(bomRef);

    return [...new Set(dto?.dependsOn ?? [])]
      .map((id) => index.byBomRef.get(id))
      .filter((x): x is GenericSbomReportDetailDto => !!x)
      .sort((a, b) => (index.order.get(a.bomRef) ?? 0) - (index.order.get(b.bomRef) ?? 0));
  }
}
