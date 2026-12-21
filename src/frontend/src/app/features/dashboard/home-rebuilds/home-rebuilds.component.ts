import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { HomeTagDriftDto } from '@api/models/home-tag-drift-dto';
import { HomeTagDriftLaneDto } from '@api/models/home-tag-drift-lane-dto';
import { HomeService } from '@api/services/home.service';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { ButtonModule } from '@openng/optimus-ui/button';
import { WeekdayNamePipe } from '@shared/pipes/weekday-name.pipe';
import { ActivityHeatmapComponent } from '@shared/ui/activity-heatmap/activity-heatmap.component';
import { ActivityHeatmapDayDto } from '@shared/ui/activity-heatmap/activity-heatmap.types';
import { IconComponent } from '@shared/ui/icon/icon.component';
import { NetworkFillComponent } from '@shared/ui/network-fill/network-fill.component';
import { ChartTipDirective } from '@shared/ui/popover/chart-tip.directive';
import { PopoverDirective } from '@shared/ui/popover/popover.directive';
import { RowScrollerComponent } from '@shared/ui/row-scroller/row-scroller.component';
import { SpanTimelineComponent } from '@shared/ui/span-timeline/span-timeline.component';
import { SpanTimelineHighlight, SpanTimelineRow, SpanTimelineTick } from '@shared/ui/span-timeline/span-timeline.types';
import { TagBuildsTableComponent } from '@shared/ui/tag-builds-table/tag-builds-table.component';
import { TrivyBoxComponent } from '@shared/ui/trivy-box/trivy-box.component';
import {
  ageInDays,
  DAY_MS,
  shortDigest,
  TAG_BUILDS_LEGEND,
  tagBuildAgeText,
  tagBuildMarkers,
  tagBuildSegments,
  tagBuildTipLines,
} from '@shared/utils/tag-builds.utils';
import { HomeImageHistoryService } from '../home-pivot/home-image-history.service';
import { HomeWidgetBase } from '../home-widget-base/home-widget.base';
import { HomeWidgetFrameComponent, HomeWidgetHelp } from '../home-widget-frame/home-widget-frame.component';
import { HomeDaysResult, HomeWidgetState } from '../home-widget-placeholder/home-widget-placeholder.types';
import { RebuildLaneView } from './home-rebuilds.types';

// the lanes seen in the collapsed list (the others are scrolled to)
const COLLAPSED_VISIBLE_LANES = 2;
// the room of a character of a runway label (px, a rough size), to cut a label that does not fit
const LABEL_CHAR_WIDTH = 7;
const LABEL_PADDING = 16;

// Rebuilds: the tags of the running images that got a new digest (a rebuild: same tag, another image), over the whole kept
// range (see HomeTagDriftDto.from), from the digest lifetimes; who saw each build first (the registry, i.e. check A of the
// image updates, or the cluster, i.e. a vulnerability report), and the tags whose upstream build does not run here (ahead)
// or that run two builds at once (mixed). The namespaces filter changes which images count as running; the severities do
// not apply. A change of a filter, or of refresh, reloads it
// - one request: the days and every lane (one per tag, not limited); the day filter is computed here
// - collapsed: the heatmap of the rebuilds per day and the first lanes; a click on a day expands the widget on that day
// - expanded: on the left the heatmap and the runway under it (as wide as the heatmap), a network fill below; on the right
//   the selected lane (its builds). The runway: one row per lane (filtered by the selected day, which is a band across the
//   rows; the selected day fades the tags not rebuilt that day), what the tag pointed to: a segment per build up to the
//   next rebuild, light and dark blue in turn (stripes where an older build still ran), a tick at each rebuild the
//   registry found first
// - the answer is handed to "On a glance" (answered), which draws the rebuilds per day as one of its lanes
@Component({
  selector: 'app-home-rebuilds',
  standalone: true,
  imports: [
    PopoverDirective,
    ActivityHeatmapComponent,
    ButtonModule,
    ChartTipDirective,
    HomeWidgetFrameComponent,
    IconComponent,
    NetworkFillComponent,
    NgTemplateOutlet,
    RowScrollerComponent,
    SpanTimelineComponent,
    TagBuildsTableComponent,
    TrivyBoxComponent,
    WeekdayNamePipe,
  ],
  templateUrl: './home-rebuilds.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  // a grid cell: wide content must wrap, not widen the cell
  host: { class: 'block min-w-0' },
})
export class HomeRebuildsComponent extends HomeWidgetBase {
  protected readonly help: HomeWidgetHelp = {
    question: `Which <strong>running tags got another image</strong> under the same name? A rebuild upstream, or a new pull, changes what runs (and what the reports scan) without a new tag.`,
    goodToKnow: [
      `A <strong>rebuild</strong> is a tag seen under a new digest. The digest is the image; the tag is only a name on it.`,
      `<strong>Found by</strong>: the registry (the image updates check of the tag) or the cluster (a vulnerability report), whichever saw the new build first. The registry checks a version tag every 6 hours and a floating tag (latest, main...) every hour.`,
      `<strong>Ahead</strong>: the registry points the tag to a build that does not run here (e.g. a pull through cache still serving the old one). <strong>Mixed</strong>: two builds of the tag run now.`,
      `The range starts at the later of the start of the recording and the retention of the digest lifetimes (60 days by default): before it, the builds that stopped running are removed.`,
      `The namespaces filter changes which images count as running; the severities do not apply.`,
    ],
    trickyBits: [
      `A tag that is not pinned by digest (tag@sha256:...) is pulled again by every Trivy scan: the report can show a new build while the pod still runs the old one. A rebuild means the report may not match what runs.`,
      `The registry moment is a detection moment: the push happened between that check and the one before.`,
      `An image used under two tags is a lane per tag. A tag that moves back to an older build is not a new rebuild.`,
      `A floating tag (latest, main...) rebuilt often has a rebuild on many days: the violet corner (top left) marks them.`,
    ],
    expanded: [
      `The runway: one row per tag, what the tag pointed to: each build from when it was first found to the next rebuild (the newest to today), light and dark blue in turn (orange: a build that never ran here), so a change of color is a rebuild; a line marks the rebuilds the registry found first. Where an older build still ran after a rebuild (a later report showed it: Mixed while it runs), the bar is split in stripes, one per build, the oldest on top.`,
      `Rescan pending: a workload's last report, from before the rebuild, still shows an older build; whether it still runs it is known at its next scan (until then it is not counted as Mixed).`,
      `On the right the selected tag and its builds.`,
    ],
    tips: [
      `Click a day to fade the tags not rebuilt that day (collapsed, it expands the widget); click it again to clear.`,
    ],
  };

  private readonly homeService = inject(HomeService);
  protected readonly imageHistory = inject(HomeImageHistoryService);
  private readonly settings = inject(MainAppInitService).backendSettingsDto;
  protected readonly isImageUpdatesEnabled = computed(() => this.settings().isImageUpdatesEnabled);

  hint = input<string>('');
  namespaces = input.required<string[]>();
  // "yyyy-MM-dd"
  today = input.required<string>();
  // the days the home page was opened (the teal corner of the heatmap)
  visitDays = input<string[]>([]);
  // changes (e.g. a counter) to reload with unchanged filters
  refresh = input<number>(0);

  // the answer (or its error), for "On a glance"
  readonly answered = output<HomeDaysResult<HomeTagDriftDto>>();

  private readonly scope = computed(() => ({
    namespaces: this.namespaces().length > 0 ? this.namespaces() : undefined,
    refresh: this.refresh(),
    localRefresh: this.localRefresh(),
  }));

  private readonly data = rxResource({
    params: this.scope,
    stream: ({ params }) => this.homeService.getHomeTagDrift({ namespaces: params.namespaces }),
  });

  protected readonly dto = computed(() => this.data.value());

  private readonly errorText = computed(() => {
    const error = this.data.error();
    return error ? ((error as Error)?.message ?? 'request failed') : undefined;
  });

  constructor() {
    super();
    effect(() => this.answered.emit({ dto: this.data.value(), error: this.errorText() }));
    this.publishGlanceDay(() => this.selectedDay());
    // the day filter does not outlive the expanded widget
    effect(() => {
      if (!this.isExpanded()) {
        this.selectedDay.set(null);
      }
    });
  }

  // ---- the day filter
  protected readonly selectedDay = signal<string | null>(null);

  // collapsed: the widget expands on the day; expanded: the same day again clears it
  protected onHeatmapDay(day: string): void {
    if (!this.isExpanded()) {
      this.openDay(day);
      return;
    }
    this.animateItems(() => this.selectedDay.set(this.selectedDay() === day ? null : day));
  }

  // from "On a glance": its selected square was clicked again, the day filter goes (the widget stays expanded)
  clearDay(): void {
    this.selectedDay.set(null);
  }

  // from "On a glance": the widget opens on that day
  openDay(day: string): void {
    this.selectedDay.set(day);
    this.expand();
  }

  protected readonly heatmapData = computed<ActivityHeatmapDayDto[]>(() => {
    const visits = new Set(this.visitDays());
    const byDay = new Map((this.dto()?.days ?? []).map((d) => [d.day, d]));
    const days = new Set([...byDay.keys(), ...visits]);
    return [...days].map((day) => {
      const d = byDay.get(day);
      return {
        day,
        value: d?.drifts ?? 0,
        emphasis1: visits.has(day),
        emphasis3: (d?.floatingDrifts ?? 0) > 0,
        // the days with a rebuild can be clicked (without it the heatmap only shows)
        selectable: (d?.drifts ?? 0) > 0,
      };
    });
  });

  protected readonly valueHint = computed(() => {
    const d = this.dto();
    return d ? `Rebuilds per day: ${d.drifts} in all, ${d.foundByRegistry} found by the registry first.` : '';
  });

  // ---- the lanes
  private readonly allLanes = computed<RebuildLaneView[]>(() => {
    const from = this.dto()?.from ?? '';
    return (this.dto()?.items ?? []).map((x) => this.toLane(x, from));
  });

  protected readonly lanes = computed(() => this.allLanes());

  // a lane without a rebuild on the selected day (dimmed)
  protected isDimmed(lane: RebuildLaneView): boolean {
    const day = this.selectedDay();
    return !!day && !lane.days.includes(day);
  }

  // the collapsed list: the lanes of the selected day first (the others dimmed after them)
  private readonly dayFirstLanes = computed(() => {
    const lanes = this.allLanes();
    return this.selectedDay()
      ? [...lanes.filter((x) => !this.isDimmed(x)), ...lanes.filter((x) => this.isDimmed(x))]
      : lanes;
  });

  // the collapsed list: every lane, COLLAPSED_VISIBLE_LANES seen, the others scrolled to
  protected readonly collapsedLanes = this.dayFirstLanes;
  protected readonly collapsedVisibleRows = COLLAPSED_VISIBLE_LANES;

  protected readonly selectedKey = signal<string | null>(null);
  protected readonly selected = computed(() => this.allLanes().find((x) => x.key === this.selectedKey()) ?? null);

  // a lane of the collapsed list: the widget expands on it
  protected openLane(lane: RebuildLaneView): void {
    this.selectedKey.set(lane.key);
    this.expand();
  }

  // ---- the runway (expanded): ages in days, from the start of the range to today
  private readonly nowMs = Date.now();

  protected readonly runwayMax = computed(() => {
    const from = this.dto()?.from;
    return from ? Math.max(1, Math.ceil((this.nowMs - Date.parse(from)) / DAY_MS)) : 1;
  });

  protected readonly runwayTicks = computed<SpanTimelineTick[]>(() => [
    { value: 7 },
    { value: 30 },
    { value: this.runwayMax(), label: 'range start' },
  ]);

  // the selected day as a band across the rows (its whole UTC day, cut at now for today)
  protected readonly dayBand = computed<SpanTimelineHighlight | null>(() => {
    const day = this.selectedDay();
    if (!day) {
      return null;
    }
    const start = Date.parse(day);
    return {
      start: Math.max(0, (this.nowMs - start) / DAY_MS),
      end: Math.max(0, (this.nowMs - start - DAY_MS) / DAY_MS),
    };
  });

  // the expanded widget body is at least this tall, and grows with its row of the page
  protected readonly expandedMinHeight = 'min(32rem, 75vh)';

  protected readonly labelWidth = 220;

  protected readonly runwayRows = computed<SpanTimelineRow[]>(() =>
    this.lanes().map((lane) => {
      const segments = tagBuildSegments(lane.builds, this.nowMs);
      const markers = tagBuildMarkers(lane.builds, this.nowMs);
      return {
        id: lane.key,
        label: this.fitLabel(lane.label),
        start: Math.max(0, ...lane.builds.map((b) => ageInDays(b.firstSeenAt, this.nowMs))),
        end: 0,
        valueLabel: `${lane.rebuilds}`,
        details: [
          `${lane.registry}/${lane.label}`,
          `${lane.rebuilds} ${lane.rebuilds === 1 ? 'rebuild' : 'rebuilds'}, ${lane.foundByRegistry} found by the registry first`,
          ...(lane.upstreamAhead ? ['Ahead: the upstream build does not run here'] : []),
          ...(lane.mixedRunning ? ['Mixed: two builds run now'] : []),
          ...(lane.awaitingRescan
            ? ['Rescan pending: a report from before the rebuild still shows an older build']
            : []),
          ...tagBuildTipLines(lane.builds),
        ],
        dimmed: this.isDimmed(lane),
        segments,
        markers,
      };
    }),
  );

  protected readonly legend = TAG_BUILDS_LEGEND;
  protected readonly runwayAgeText = tagBuildAgeText;

  // ---- the state of the frame
  protected readonly state = computed<HomeWidgetState>(() => {
    const error = this.errorText();
    if (error) {
      return { error };
    }

    const d = this.dto();
    if (!d) {
      return {};
    }

    if (!d.isAvailable) {
      return { isAvailable: false, unavailableReason: d.unavailableReason };
    }

    return {
      isAvailable: true,
      summary:
        `${d.drifts} ${d.drifts === 1 ? 'rebuild' : 'rebuilds'} on ${d.lanes} ${d.lanes === 1 ? 'tag' : 'tags'} since ${d.from}` +
        ` · ${d.upstreamAhead} ahead · ${d.mixedRunning} mixed` +
        (d.awaitingRescan > 0 ? ` · ${d.awaitingRescan} rescan pending` : ''),
    };
  });

  // ---- helpers
  private toLane(x: HomeTagDriftLaneDto, from: string): RebuildLaneView {
    const builds = x.builds;
    return {
      key: `${x.registry}/${x.repository}:${x.tag}`,
      label: `${x.repository}:${x.tag}`,
      registry: x.registry,
      isFloating: x.isFloating,
      upstreamAhead: x.upstreamAhead,
      upstreamDigest: x.upstreamDigest ?? null,
      mixedRunning: x.mixedRunning,
      awaitingRescan: x.awaitingRescan,
      rebuilds: x.driftsInRange,
      foundByRegistry: builds.filter(
        (b) => b.isDrift && b.foundBy === 'Registry' && b.firstSeenAt.substring(0, 10) >= from,
      ).length,
      lastRebuildAt: x.lastDriftAt ?? null,
      days: [
        ...new Set(
          builds
            .filter((b) => b.isDrift)
            .map((b) => b.firstSeenAt.substring(0, 10))
            .filter((d) => d >= from),
        ),
      ],
      builds,
      runningDigest: builds.find((b) => b.isRunning)?.clusterDigests[0] ?? null,
      workloads: x.workloads,
      namespaces: x.namespaces,
      namespaceNames: x.namespaceNames,
    };
  }

  private fitLabel(label: string): string {
    const max = Math.floor((this.labelWidth - LABEL_PADDING) / LABEL_CHAR_WIDTH);
    return label.length > max ? label.substring(0, max - 1) + '…' : label;
  }

  protected readonly shortDigest = shortDigest;

  protected ageText(iso: string | null): string {
    if (!iso) {
      return '';
    }
    const days = Math.floor((this.nowMs - Date.parse(iso)) / DAY_MS);
    return days <= 0 ? 'today' : `${days}d ago`;
  }

  protected namespacesText(lane: RebuildLaneView): string {
    return lane.namespaces === 1 ? (lane.namespaceNames[0] ?? '1 namespace') : `${lane.namespaces} namespaces`;
  }
}
