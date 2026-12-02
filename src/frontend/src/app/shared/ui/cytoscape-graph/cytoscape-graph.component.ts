import { CommonModule } from '@angular/common';
import {
  AfterViewInit,
  Component,
  DestroyRef,
  ElementRef,
  OnInit,
  ViewChild,
  ViewContainerRef,
  effect,
  inject,
  untracked,
  input,
  output,
} from '@angular/core';

import cytoscape, { LayoutOptions, NodeSingular } from 'cytoscape';
import fcose from 'cytoscape-fcose';

import { MenuItem } from 'primeng/api';
import { BreadcrumbItemClickEvent, BreadcrumbModule } from 'primeng/breadcrumb';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { TagModule } from 'primeng/tag';

import { IconComponent } from '../icon/icon.component';
import { ScrollerComponent } from '../scroller/scroller.component';
import { SearchBoxComponent } from '../search-box/search-box.component';

import { GraphDeleteHistory } from './cytoscape-graph.delete-history';
import { buildElements } from './cytoscape-graph.elements';
import { GraphHighlighter } from './cytoscape-graph.highlighter';
import { buildLayoutOptions } from './cytoscape-graph.layout';
import { DEFAULT_ROOT_NODE_ID, GraphNavigation } from './cytoscape-graph.navigation';
import { buildStyles } from './cytoscape-graph.styles';
import { DarkLightMode, GRAPH_THEMES, readSeverityBadgeColors } from './cytoscape-graph.theme';
import { DeletedNodes, NodeDataDto } from './cytoscape-graph.types';
import { SEVERITY_BADGE_CLASS } from './cytoscape-graph.styles';

import { DarkModeService } from '@core/services/dark-mode.service';

cytoscape.use(fcose);

// a container resize settles (e.g. after an animated layout change) before the canvas follows
const RESIZE_DEBOUNCE_MS = 150;

const NO_NODES: NodeSingular[] = [];
const NO_DELETED_NODES: DeletedNodes[] = [];

@Component({
  selector: 'app-cytoscape-graph',
  standalone: true,
  imports: [
    BreadcrumbModule,
    ButtonModule,
    DialogModule,
    TagModule,
    IconComponent,
    ScrollerComponent,
    CommonModule,
    SearchBoxComponent,
  ],
  templateUrl: './cytoscape-graph.component.html',
  styleUrl: './cytoscape-graph.component.scss',
})
export class CytoscapeGraphComponent implements AfterViewInit, OnInit {
  @ViewChild('graphContainer', { static: true }) graphContainer!: ElementRef;
  @ViewChild('helpContainer', { read: ViewContainerRef }) helpContainer!: ViewContainerRef;

  activeNodeId?: string;
  activeNodeIdChange = output<string>();

  nodeDataDtos = input<NodeDataDto[]>([]);
  hoveredNodeIdChange = output<string | undefined>();

  // outside world communication for selected node (red)
  selectedNodeId = input<string | undefined>(undefined);
  selectedNodeIdChange = output<string | undefined>();

  deletedNodeIdsChange = output<string[]>();
  undeletedNodeIdsChange = output<string[]>();

  isStatic = input<boolean>(false);
  staticSelectedNodeId = input<string | undefined>(undefined);
  staticHighlightedNodeId = input<string | undefined>(undefined);
  staticInputFilterByNameValue = input<string>('');
  // a highlight driven by the host (e.g. the search of its page): these nodes highlighted, the others faded; null: the
  // graph's own search box drives it. isSearchVisible false hides that box (the host searches)
  highlightedNodeIds = input<ReadonlySet<string> | null>(null);
  isSearchVisible = input<boolean>(true);
  // the severity badge of each node by id, set by the host after the drawing (e.g. when its severities filter changes): the
  // nodes keep their places; null: the severities of nodeDataDtos
  nodeSeverities = input<ReadonlyMap<string, number | null> | null>(null);

  graphClasses = input<string>('graph graph-half');
  extraColorClasses = input<{ name: string; code: string }[]>([]);
  idealEdgeLength = input<number>(150);

  // false: the host shows its own breadcrumb (driven by its own GraphNavigation)
  isBreadcrumbVisible = input<boolean>(true);
  // true: after the container is resized, the graph is fitted again (zoom and pan change); false: only the canvas
  // follows the new size, the user's zoom and pan are kept
  isFitOnResize = input<boolean>(false);
  // false: no hiding of nodes (Hide Node / Hide Subtree / Undo / Redo / Show All are not shown)
  isDeleteEnabled = input<boolean>(true);
  // true: the graph takes the height of the host (which has to have one), not one of the graphClasses heights
  isFillHeight = input<boolean>(false);

  isHelpDialogVisible: boolean = false;

  private cy!: cytoscape.Core;
  private highlighter!: GraphHighlighter;
  private deleteHistory!: GraphDeleteHistory;
  private readonly navigation = new GraphNavigation({
    getNodeName: (nodeId) => this.getDataDetailDtoById(nodeId)?.name ?? undefined,
    onNavigate: (nodeId) => this.activeNodeIdChange.emit(nodeId),
  });

  private isLayoutRedraw: boolean = false;
  // the highlight by name (the search box); in static mode, the given one (applied by the redraw)
  protected inputFilterByNameValue: string = '';
  private darkLightMode: DarkLightMode = 'Dark';

  private darkModeService = inject(DarkModeService);
  private destroyRef = inject(DestroyRef);

  // #region template bindings
  get navItems(): MenuItem[] {
    return this.navigation.navItems;
  }

  get navHome(): MenuItem | undefined {
    return this.navigation.navHome;
  }

  get graphSelectedNodes(): NodeSingular[] {
    return this.highlighter?.selectedNodes ?? NO_NODES;
  }

  get deletedNodes(): DeletedNodes[] {
    return this.deleteHistory?.entries ?? NO_DELETED_NODES;
  }

  get currentDeletedNodesIndex(): number {
    return this.deleteHistory?.currentIndex ?? -1;
  }
  // #endregion

  constructor() {
    // the severity badges of the host, applied as they change (and by the redraw, see below)
    effect(() => {
      const severities = this.nodeSeverities();
      untracked(() => this.applyNodeSeverities(severities));
    });
    // the highlight of the host, applied as it changes (and by the redraw, see below)
    effect(() => {
      const ids = this.highlightedNodeIds();
      untracked(() => this.applyHostHighlight(ids));
    });
    effect(() => {
      this.darkLightMode = this.darkModeService.isDarkMode() ? 'Dark' : 'Light';
      this.applyStyles();
    });
    effect(() => {
      const nodeDataDtos = this.nodeDataDtos();
      this.isLayoutRedraw = true;
      if (nodeDataDtos.length == 0) {
        this.navigation.clear();
        this.activeNodeId = undefined;
        this.resetGraphState();
        this.cy?.elements()?.remove();
        this.isLayoutRedraw = false;
      } else {
        if (!this.activeNodeId) {
          this.navigation.init(nodeDataDtos.find((x) => x.isMain)?.id ?? DEFAULT_ROOT_NODE_ID);
        }
        this.activeNodeId = nodeDataDtos.find((x) => x.isMain)?.id;
        this.resetGraphState();
        if (this.cy) {
          this.redrawGraph();
        }
      }
    });
    effect(() => {
      // only for the graph, to select the "master" mode
      const nodeId = this.selectedNodeId();
      if (this.isLayoutRedraw) {
        return;
      }

      const selectedNodes = this.graphSelectedNodes;
      if (selectedNodes.length > 1) {
        return;
      }
      if (nodeId) {
        const node = this.findNode(nodeId);
        if (node && selectedNodes.length == 1 && selectedNodes[0] == node) {
          return;
        }
        if (node) {
          selectedNodes[0]?.unselect();
          node.select();
        }
      } else if (selectedNodes.length == 1) {
        selectedNodes[0].unselect();
      }
    });
  }

  ngOnInit() {
    if (this.isStatic()) {
      this.inputFilterByNameValue = this.staticInputFilterByNameValue();
    }
    this.navigation.init();
  }

  ngAfterViewInit() {
    this.setupCy();
    this.setupCyEvents();
    this.setupThemeClassObserver();
    this.setupResizeObserver();
    this.redrawGraph();
  }

  // cytoscape follows window resizes only; a container resize (splitter, animated layout) leaves a stale canvas
  // fcose is never re-run here, only the canvas size (and the fit, when asked for)
  private setupResizeObserver() {
    let timer: ReturnType<typeof setTimeout> | undefined;

    const observer = new ResizeObserver(() => {
      clearTimeout(timer);
      timer = setTimeout(() => {
        this.cy?.resize();
        if (this.isLayoutRedraw) {
          return;
        }
        if (this.isFitOnResize()) {
          this.onZoomFit();
        }
      }, RESIZE_DEBOUNCE_MS);
    });

    observer.observe(this.graphContainer.nativeElement);
    this.destroyRef.onDestroy(() => {
      clearTimeout(timer);
      observer.disconnect();
    });
  }

  // #region Cy setup
  private setupCy() {
    this.cy = cytoscape({
      container: this.graphContainer.nativeElement,
      elements: [],
      layout: this.getLayoutOptions(),
      style: this.getStyles(),
    });

    this.highlighter = new GraphHighlighter(this.cy, {
      isRedrawing: () => this.isLayoutRedraw,
      onHoveredNodeIdChange: (nodeId) => this.hoveredNodeIdChange.emit(nodeId),
      onSelectedNodeIdChange: (nodeId) => this.selectedNodeIdChange.emit(nodeId),
    });
    this.deleteHistory = new GraphDeleteHistory(this.cy, {
      getSelectedNodes: () => this.highlighter.selectedNodes,
      getNodeDataDtos: () => this.nodeDataDtos(),
      onDeleted: (nodeIds) => this.deletedNodeIdsChange.emit(nodeIds),
      onUndeleted: (nodeIds) => this.undeletedNodeIdsChange.emit(nodeIds),
    });
  }

  /** Re-applies the stylesheet for the current theme (dark/light mode switch). */
  private applyStyles() {
    const styles = this.getStyles();
    this.cy?.style().fromJson(styles).update();
  }

  private getStyles() {
    return buildStyles(this.extraColorClasses(), GRAPH_THEMES[this.darkLightMode], readSeverityBadgeColors());
  }

  /**
   * The severity badges read their colors from the theme variables of the document, which change when the dark mode
   * class of the document does; that can be later than isDarkMode (the theme switch can be animated), so the styles are
   * applied again when the class changes.
   */
  private setupThemeClassObserver() {
    const root = document.documentElement;
    let isDark = root.classList.contains(DarkModeService.DARK_MODE_SELECTOR);
    const observer = new MutationObserver(() => {
      const nowDark = root.classList.contains(DarkModeService.DARK_MODE_SELECTOR);
      if (nowDark !== isDark) {
        isDark = nowDark;
        this.applyStyles();
      }
    });
    observer.observe(root, { attributes: true, attributeFilter: ['class'] });
    this.destroyRef.onDestroy(() => observer.disconnect());
  }

  private getLayoutOptions(): LayoutOptions {
    return buildLayoutOptions(() => this.idealEdgeLength());
  }

  private setupCyEvents() {
    if (this.isStatic()) {
      return;
    }
    this.cy.on('mouseover', 'node', (event) => this.highlighter.onMouseOver(event.target as NodeSingular));
    this.cy.on('mouseout', 'node', (event) => this.highlighter.onMouseOut(event.target as NodeSingular));
    this.cy.on('dbltap', 'node', (event) => this.diveInNode(event.target as NodeSingular));
    this.cy.on('select', 'node', (event) => this.highlighter.highlightSelectedNode(event.target as NodeSingular));
    this.cy.on('unselect', 'node', (event) => this.highlighter.unhighlightSelectedNode(event.target as NodeSingular));
  }
  // #endregion

  private resetGraphState() {
    this.highlighter?.reset();
    this.deleteHistory?.reset();
  }

  private diveInNode(node: NodeSingular) {
    if (node.isParent() || node.hasClass('nodeLeaf')) {
      return;
    }
    if (this.activeNodeId !== node.id()) {
      this.activeNodeIdChange.emit(node.id());
    }
  }

  // #region Menu bar events
  onZoomIn() {
    this.cy.animate({
      zoom: this.cy.zoom() + 0.1,
      duration: 300,
    });
  }

  onZoomOut() {
    this.cy.animate({
      zoom: this.cy.zoom() - 0.1,
      duration: 300,
    });
  }

  onZoomFit() {
    const visibleElements = this.cy.elements().filter((ele) => !ele.hasClass('deleted'));
    this.cy.animate({
      fit: {
        eles: visibleElements,
        padding: 10,
      },
      duration: 300,
    });
  }

  /** Zooms to the nodes highlighted by name; if there are none, to the selected node(s) + neighbours. Hover is ignored. */
  onZoomHighlighted() {
    this.highlighter?.clearHover();
    let eles = this.cy.nodes('.filtered-highlighted');
    if (eles.empty()) {
      eles = this.cy.nodes('.selectedCommon, .selected');
    }
    if (eles.empty()) {
      return;
    }
    this.cy.animate({
      fit: {
        eles: eles.union(eles.connectedEdges()),
        padding: 40,
      },
      duration: 300,
    });
  }

  onDeleteNode() {
    this.deleteHistory.deleteNodes(false);
  }

  onDeleteNodeAndChildren() {
    this.deleteHistory.deleteNodes(true);
  }

  onUndo() {
    this.deleteHistory.undo();
  }

  onRedo() {
    this.deleteHistory.redo();
  }

  onShowAll() {
    this.deleteHistory.showAll();
  }

  async onHelp() {
    const { CytoscapeGraphHelpComponent } = await import('../cytoscape-graph-help/cytoscape-graph-help.component'); // Lazy load the component
    this.helpContainer.clear();
    this.helpContainer.createComponent(CytoscapeGraphHelpComponent);
    this.isHelpDialogVisible = true;
  }
  // #endregion

  private redrawGraph() {
    this.cy.elements().addClass('hidden');

    setTimeout(() => {
      this.cy.elements().remove();

      this.cy.add(buildElements(this.nodeDataDtos()));

      this.cy.elements().addClass('hidden');

      this.cy.layout(this.getLayoutOptions()).run();
      this.onZoomFit();

      this.updateActiveNode(this.activeNodeId ?? '');
      setTimeout(() => {
        this.cy.elements().removeClass('hidden');

        this.findNode(this.selectedNodeId())?.select();
        if (this.inputFilterByNameValue) {
          this.highlighter.filterByName(this.inputFilterByNameValue);
        }
        this.applyNodeSeverities(this.nodeSeverities());
        if (this.highlightedNodeIds()) {
          this.highlighter.filterByIds(this.highlightedNodeIds()!);
        }
        if (this.isStatic()) {
          const selectedNode = this.findNode(this.staticSelectedNodeId());
          if (selectedNode) {
            this.highlighter.highlightSelectedNode(selectedNode);
          }
          const highlightedNode = this.findNode(this.staticHighlightedNodeId());
          if (highlightedNode) {
            this.highlighter.highlightHoveredNode(highlightedNode);
          }
        }
        this.isLayoutRedraw = false;
      }, 500);
    }, 350);
  }

  /**
   * The node with that id, if there is one. Not cy.$('#' + id): the ids are e.g. purls (pkg:nuget/x@1.0), which are not
   * valid selectors; such a selector matches nothing, and the empty collection it returns is still truthy.
   */
  private findNode(nodeId: string | undefined): NodeSingular | undefined {
    const node = nodeId ? this.cy?.getElementById(nodeId) : undefined;

    return node?.nonempty() ? (node as NodeSingular) : undefined;
  }

  // #region Navigation
  onNavItemClick(event: BreadcrumbItemClickEvent) {
    this.navigation.onItemClick(event);
  }

  private updateActiveNode(nodeId: string) {
    this.navigation.update(nodeId);
    this.activeNodeId = nodeId;
  }
  // #endregion

  getDataDetailDtoById(id: string | undefined | null): NodeDataDto | undefined {
    return this.nodeDataDtos().find((x) => x.id == id);
  }

  // the severity badge classes of the nodes (one severityBadge<id> class, or none)
  private applyNodeSeverities(severities: ReadonlyMap<string, number | null> | null) {
    if (!this.cy || !severities) return;
    const badgeClasses = [0, 1, 2, 3, 4].map((id) => `${SEVERITY_BADGE_CLASS}${id}`).join(' ');
    this.cy.batch(() => {
      this.cy.nodes().forEach((node) => {
        if (!severities.has(node.id())) return;
        node.removeClass(badgeClasses);
        const severity = severities.get(node.id());
        if (severity !== null && severity !== undefined) node.addClass(`${SEVERITY_BADGE_CLASS}${severity}`);
      });
    });
  }

  // a highlight of the host: the ids highlighted, the others faded; none (null) clears it unless the own box has a text
  private applyHostHighlight(ids: ReadonlySet<string> | null) {
    if (!this.highlighter) return;
    if (ids) {
      this.highlighter.filterByIds(ids);
    } else {
      this.highlighter.filterByName(this.inputFilterByNameValue);
    }
  }

  onInputChange(value: string) {
    this.inputFilterByNameValue = value;
    this.highlighter.filterByName(value);
  }
}
