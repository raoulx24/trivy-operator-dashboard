import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { SelectModule } from '@openng/optimus-ui/select';
import { SkeletonModule } from '@openng/optimus-ui/skeleton';
import { TagModule } from '@openng/optimus-ui/tag';
import { ToggleSwitchModule } from '@openng/optimus-ui/toggleswitch';

import { HomeHistoryDriftDto } from '@api/models/home-history-drift-dto';
import { HomeService } from '@api/services/home.service';
import { DarkModeService } from '@core/services/dark-mode.service';
import { CveEnrichmentStateService } from '@core/state/cve-enrichment-state.service';
import { ImageUpdatesStateService } from '@core/state/image-updates-state.service';
import { ActivityHeatmapComponent } from '@shared/ui/activity-heatmap/activity-heatmap.component';
import { LayeredGraphComponent } from '@shared/ui/layered-graph/layered-graph.component';
import { PillButtonComponent } from '@shared/ui/pill-button/pill-button.component';
import { TrivyBoxComponent } from '@shared/ui/trivy-box/trivy-box.component';
import { TrivyTableDialogComponent } from '@shared/ui/trivy-table-dialog/trivy-table-dialog.component';
import { TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';

import { WeekdayNamePipe } from '@shared/pipes/weekday-name.pipe';
import { ChartTipDirective } from '@shared/ui/popover/chart-tip.directive';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { HomeDaySelectComponent } from '../home-pivot/home-day-select.component';
import { HomeImageHistoryService } from '../home-pivot/home-image-history.service';
import { buildPivotGraph, pivotGraphColumns, pivotGraphNodeHeight } from '../home-pivot/home-pivot-graph';
import { HomePivotImageFieldsComponent } from '../home-pivot/home-pivot-image-fields.component';
import { HomePivotOptionComponent } from '../home-pivot/home-pivot-option.component';
import { HomePivotSelectedSkeletonComponent } from '../home-pivot/home-pivot-selected-skeleton.component';
import { HomePivotSkeletonComponent } from '../home-pivot/home-pivot-skeleton.component';
import { HomePivotState } from '../home-pivot/home-pivot-state';
import { HomePivotVulnerabilityFieldComponent } from '../home-pivot/home-pivot-vulnerability-field.component';
import { HomePivotWidgetBase } from '../home-pivot/home-pivot-widget.base';
import { PivotEntry } from '../home-pivot/home-pivot.types';
import { HomeWidgetFrameComponent, HomeWidgetHelp } from '../home-widget-frame/home-widget-frame.component';
import { HomeDaysResult, HomeWidgetState } from '../home-widget-placeholder/home-widget-placeholder.types';
import { DriftItem, ImageBox, PairBox, toDriftBoxes, toDriftItems, toPairStats } from './home-history-drift.boxes';

// a row of "Show all": an item of the server (a history entry and a pair), with what the table shows of its pair
interface DriftTableRow {
  addedAt: string;
  vulnerabilityId: string;
  severityId: number;
  title: string | null | undefined;
  isKnownExploited: boolean;
  count: number;
  registry: string;
  // repository:tag
  imageName: string;
  imageDigest: string;
  // comma separated, as the 'array' column (the count pill and its popover) and its filter split them
  namespaceNames: string;
}

// History drift: the heatmap of the pairs added per UTC day; while expanded, two rows of boxes that pivot the same
// data (api/home/history-drift/normalized: the namespaces, the pairs and the images once, and the history entries
// (digest + cves hash) pointing into them; "Show all" flattens the same rows into a table, only while it is open):
// - images: a box per image (digest) with a table of its pairs: day, vulnerability id, severity, and the count (the
//   occurrences of the pair in the digest that day, as the history counts them: one per package, version and target)
// - pairs: a box per (vulnerability id, severity) with a table of its rows: day, image, and the button of its report
// it loads by itself (a change of a filter, or of refresh, reloads it); the rows are asked only while expanded
// the selection, the selects and the boxes' behavior are the ones of HomePivotWidgetBase
@Component({
  selector: 'app-home-history-drift',
  standalone: true,
  imports: [
    PillButtonComponent,
    WeekdayNamePipe,
    ChartTipDirective,
    HomeWidgetFrameComponent,
    ActivityHeatmapComponent,
    TrivyBoxComponent,
    LayeredGraphComponent,
    FormsModule,
    SelectModule,
    SkeletonModule,
    TagModule,
    ToggleSwitchModule,
    PopoverDirective,
    TrivyTableDialogComponent,
    HomePivotImageFieldsComponent,
    HomePivotOptionComponent,
    HomeDaySelectComponent,
    HomePivotSelectedSkeletonComponent,
    HomePivotSkeletonComponent,
    HomePivotVulnerabilityFieldComponent,
  ],
  templateUrl: './home-history-drift.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // a grid cell: wide content must scroll inside, not widen the cell
  host: { class: 'block min-w-0' },
})
export class HomeHistoryDriftComponent extends HomePivotWidgetBase<ImageBox, PairBox> {
  // the help dialog of the frame (html, short: what is easy to get wrong is in bold)
  protected readonly help: HomeWidgetHelp = {
    question: `Did <strong>images that were already running</strong> get new vulnerabilities, without anyone deploying anything? These are the ones that appear while you sleep.`,
    goodToKnow: [
      `A pair is (vulnerability id, severity), counted per UTC day, and only while still active.`,
      `A pair counts on <strong>every day</strong> it is added to some image, so the days do not sum to the distinct pairs.`,
      `Not here: what a new image brings with its first scan (see <em>New images</em>).`,
      `Only the history retention is complete.`,
    ],
    expanded: [
      `A graph: the vulnerabilities above (colored by severity), then the images, then the namespaces they run in; a line for each pair added to an image. The number on a node is its lines.`,
      `The filters (date, image, vulnerability) depend on each other: each offers only what fits the other two.`,
      `<strong>Show all</strong> opens every row in a table.`,
    ],
    tips: [
      `<strong>Click a node</strong> to light only what is connected to it; then click a node on the other side to pick an image and a pair together.`,
      `<strong>Click a day</strong> of the heatmap to filter by it.`,
    ],
  };

  private readonly homeService = inject(HomeService);
  private readonly imageHistory = inject(HomeImageHistoryService);
  private readonly darkModeService = inject(DarkModeService);
  private readonly imageUpdates = inject(ImageUpdatesStateService);

  // the popover of the heatmap legend: more is darker in light mode and lighter in dark mode, so it says which
  protected readonly valueHint = computed(
    () =>
      `Distinct (vulnerability id, severity) pairs added that day to images that were already running (also to the stale ones, with "Active images only" off), at the selected severities. A new image's first snapshot is not here (see New images). A pair added on several days counts on each. ${this.darkModeService.isDarkMode() ? 'Lighter' : 'Darker'} = more.`,
  );

  // only the images running now (default), or the stale ones too; not saved: every visit starts with it on
  protected readonly activeImagesOnly = signal(true);
  // the hint of the page, plus what this widget's own switch adds to the scope
  protected readonly scopeHint = computed(() =>
    this.activeImagesOnly() ? this.hint() : `${this.hint()} · with stale images`,
  );
  private readonly driftScope = computed(() => ({ ...this.scope(), activeImagesOnly: this.activeImagesOnly() }));

  private readonly daysData = rxResource({
    params: this.driftScope,
    stream: ({ params }) =>
      this.homeService.getHomeHistoryDrift({
        severities: params.severities,
        namespaces: params.namespaces,
        activeImagesOnly: params.activeImagesOnly,
      }),
  });

  // the days, for the widget "Since your last visit" (one call of this endpoint per page): emitted from an effect, as
  // the inputs are not set yet when a parent could read them
  readonly daysChanged = output<HomeDaysResult<HomeHistoryDriftDto>>();
  private readonly daysResult = computed<HomeDaysResult<HomeHistoryDriftDto>>(() => ({
    dto: this.daysData.value(),
    error: this.daysData.error() ? ((this.daysData.error() as Error)?.message ?? 'request failed') : undefined,
  }));

  // idle (and empty) while collapsed: the normalized rows (the names once, the rest points into the lists)
  private readonly rowsData = rxResource({
    params: () => (this.isExpanded() ? this.driftScope() : undefined),
    stream: ({ params }) =>
      this.homeService.getHomeHistoryDriftNormalized({
        severities: params.severities,
        namespaces: params.namespaces,
        activeImagesOnly: params.activeImagesOnly,
      }),
  });

  // the days of the last answer, kept while the next one is asked (the heatmap does not go blank on a reload)
  private readonly days = linkedSignal<ReturnType<typeof this.daysData.value>, ReturnType<typeof this.daysData.value>>({
    source: this.daysData.value,
    computation: (value, previous) => value ?? previous?.value,
  });

  // counts the answers received: the heatmap plays its animation again for each one, also for the same days (a refresh)
  protected readonly answers = linkedSignal<ReturnType<typeof this.daysData.value>, number>({
    source: this.daysData.value,
    computation: (value, previous) => (previous?.value ?? 0) + (value ? 1 : 0),
  });

  // no days yet: an empty chart (zeros), so the heatmap has its size from the start
  protected override readonly chart = computed(() => {
    const dto = this.days();
    if (!dto) return this.emptyChart();

    return {
      from: dto.from,
      data: (dto?.days ?? []).map((d) => ({ day: d.day, value: d.added, emphasis2: d.addedKnownExploited > 0 })),
    };
  });

  protected readonly state = computed<HomeWidgetState>(() => {
    if (this.daysData.error()) {
      return { error: (this.daysData.error() as Error)?.message ?? 'request failed' };
    }

    const dto = this.daysData.value();
    if (!dto) {
      return {};
    }

    const added = dto.days.reduce((sum, d) => sum + d.added, 0);
    const exploited = dto.days.reduce((sum, d) => sum + d.addedKnownExploited, 0);

    return {
      isAvailable: dto.isAvailable,
      unavailableReason: dto.unavailableReason,
      summary:
        `${dto.days.length} days from ${dto.from}; added ${added} (${exploited} known exploited), ` +
        `on ${dto.days.filter((d) => d.added > 0).length} days` +
        (this.isExpanded() && this.rowsData.isLoading() ? ' (loading more...)' : ''),
    };
  });

  protected override readonly valueDays = computed(() =>
    (this.days()?.days ?? []).filter((d) => d.added > 0).map((d) => d.day),
  );

  protected override readonly showBoxes = computed(
    () => this.isExpanded() && this.daysData.value()?.isAvailable === true && this.rowsData.hasValue(),
  );

  // a refresh (or a change of a filter) clears the days as well as the rows: the skeleton shows from the first moment
  // of the wait, not only once the days are back; it does not for a widget that is known to be unavailable
  protected readonly isLoadingBoxes = computed(
    () =>
      this.isExpanded() &&
      this.daysData.value()?.isAvailable !== false &&
      !this.rowsData.error() &&
      !this.rowsData.hasValue(),
  );

  // the rows of the normalized response, as one row per history entry and pair (they share the image and pair objects:
  // the names are not copied)
  private readonly items = computed<DriftItem[]>(() => {
    const dto = this.rowsData.value();
    return dto ? toDriftItems(dto) : [];
  });

  private readonly pairStats = computed(() => toPairStats(this.items()));

  // the rows of the selects: one per history entry and pair
  private readonly entries = computed<PivotEntry[]>(() =>
    this.items().map(({ image, pair, day }) => ({
      day,
      digest: image.dto.digest,
      name: image.name,
      pairKey: pair.key,
      vulnerabilityId: pair.dto.vulnerabilityId,
      severityId: pair.dto.severityId,
      isKnownExploited: pair.dto.isKnownExploited,
    })),
  );

  protected override readonly pivot = new HomePivotState(this.entries, this.isExpanded, this.today);

  // the boxes are made of the rows of the selected UTC day only (none selected: all of them)
  private readonly dayItems = computed(() => {
    const items = this.items();
    const day = this.pivot.selectedDay();

    return day ? items.filter((x) => x.day === day) : items;
  });

  // the pivot: the same rows, once per image and once per pair
  private readonly boxes = computed(() => toDriftBoxes(this.dayItems(), this.pairStats()));

  protected override readonly imageBoxes = computed(() => this.boxes().imageBoxes);
  protected override readonly pairBoxes = computed(() => this.boxes().pairBoxes);

  // ---- the graph: vulnerabilities (id, severity) -> images -> namespaces, top to bottom, of the same rows as the boxes (so
  // of the selected day); see home-pivot-graph.ts
  // an image with a newer version available gets the tag "update" (recomputed when the image updates arrive)
  private readonly graph = computed(() =>
    buildPivotGraph(this.imageBoxes(), this.pairBoxes(), (digest) => !!this.imageUpdates.updateOf(digest)),
  );
  protected readonly graphColumns = computed(() => pivotGraphColumns(this.graph().hasNamespaces));
  protected readonly graphNodeHeight = computed(() => pivotGraphNodeHeight(this.graph().hasNamespaces));
  protected readonly graphData = this.graph;

  // a namespace is not part of the selection of the boxes (they have no select for it): the graph keeps it
  private readonly selectedNamespace = signal<string | null>(null);

  // multi select of the graph: at most one node per column, a peer of the other: the pair, the image and the namespace
  protected readonly selectedNodes = computed<string[]>(() => {
    const selection = this.pivot.selection();
    const namespace = this.selectedNamespace();

    return [
      selection?.pairKey ? `p:${selection.pairKey}` : null,
      selection?.digest ? `i:${selection.digest}` : null,
      namespace ? `n:${namespace}` : null,
    ].filter((id): id is string => id !== null);
  });

  // the graph says the selected nodes: each side of the selection is set from its own (none: cleared, the day stays)
  protected onGraphSelect(ids: string[]): void {
    const side = (prefix: string): string | null =>
      ids.find((id) => id.startsWith(prefix))?.substring(prefix.length) ?? null;

    this.selectedNamespace.set(side('n:'));
    this.pivot.pickImage(side('i:'));
    this.pivot.pickPair(side('p:'));
  }

  // "Show all": the rows flattened from the normalized ones (one per history entry and pair, the namespaces in one array
  // column); made only while the dialog is open, as the template reads it inside its @if
  protected readonly tableRows = computed<DriftTableRow[]>(() =>
    this.items().map(({ image, pair, addedAt, count, namespaceNames }) => ({
      addedAt,
      vulnerabilityId: pair.dto.vulnerabilityId,
      severityId: pair.dto.severityId,
      title: pair.dto.title,
      isKnownExploited: pair.dto.isKnownExploited,
      count,
      registry: image.dto.registry,
      imageName: image.name,
      imageDigest: image.dto.digest,
      namespaceNames: namespaceNames.join(', '),
    })),
  );

  protected readonly tableColumns: TrivyTableColumn[] = [
    {
      field: 'addedAt',
      header: 'Added',
      isFilterable: false,
      isSortable: true,
      style: 'width: 9rem',
      renderType: 'dateTime',
    },
    {
      field: 'vulnerabilityId',
      header: 'Vulnerability',
      isFilterable: true,
      isSortable: true,
      style: 'width: 13rem',
      renderType: 'vulnerabilityId',
    },
    {
      field: 'severityId',
      header: 'Sev',
      isFilterable: true,
      isSortable: true,
      multiSelectType: 'severities',
      style: 'width: 7rem',
      renderType: 'severityBadge',
    },
    {
      field: 'isKnownExploited',
      header: 'Exploit',
      isFilterable: true,
      isSortable: true,
      tagSet: 'boolean',
      style: 'width: 7rem',
      renderType: 'tag',
    },
    {
      field: 'count',
      header: 'Count',
      isFilterable: false,
      isSortable: true,
      style: 'width: 5rem',
      renderType: 'standard',
    },
    {
      field: 'title',
      header: 'Title',
      isFilterable: true,
      isSortable: true,
      style: 'width: 20%',
      renderType: 'standard',
    },
    {
      field: 'imageName',
      header: 'Image',
      isFilterable: true,
      isSortable: true,
      style: 'width: 18%',
      renderType: 'standard',
    },
    {
      field: 'registry',
      header: 'Registry',
      isFilterable: true,
      autoFilter: true,
      isSortable: true,
      style: 'width: 10%',
      renderType: 'standard',
    },
    {
      field: 'namespaceNames',
      header: 'Namespaces',
      isFilterable: true,
      isSortable: true,
      multiSelectType: 'namespacesArrays',
      style: 'width: 12%',
      renderType: 'array',
    },
    {
      field: 'openHistory',
      header: 'History',
      isFilterable: false,
      isSortable: false,
      actionSvgIcon: 'safety_check',
      actionTitle: 'Open the vulnerability reports history',
      style: 'width: 5rem; text-align: center;',
      renderType: 'action',
    },
  ];

  constructor() {
    super();

    this.publishGlanceDay(() => this.pivot.selectedDay());

    effect(() => this.daysChanged.emit(this.daysResult()));

    // the base reveals the widget once its two rows of boxes have a height; there are none here, the graph takes their place
    effect(() => {
      const height = this.showBoxes() ? 1 : 0;
      this.imagesRowHeight.set(height);
      this.pairsRowHeight.set(height);
    });

    // the CVE dialogs (KEV/EUVD tag, details) read the enrichment of the app state, as the vulnerability id cell does
    inject(CveEnrichmentStateService).ensureLoaded();
    this.imageUpdates.ensureLoaded();
  }

  // the button of the history column: the history of the image, as the one of the Selected box
  protected onTableRowAction(event: { row: DriftTableRow; col: string }): void {
    if (event.col === 'openHistory') {
      this.imageHistory.open(event.row.imageDigest);
    }
  }
}
