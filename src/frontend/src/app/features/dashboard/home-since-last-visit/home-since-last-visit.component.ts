import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, output } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';

import { HomeHistoryDriftDto } from '@api/models/home-history-drift-dto';
import { HomeNewImagesDto } from '@api/models/home-new-images-dto';
import { HomeTagDriftDto } from '@api/models/home-tag-drift-dto';
import { HomeService } from '@api/services/home.service';
import { LaneStripComponent } from '@shared/ui/lane-strip/lane-strip.component';
import { LaneStripCellClick, LaneStripLane, LaneStripSelection } from '@shared/ui/lane-strip/lane-strip.types';
import { TrivyBoxComponent } from '@shared/ui/trivy-box/trivy-box.component';

import { ChartTipDirective } from '@shared/ui/popover/chart-tip.directive';
import { HomeWidgetBase } from '../home-widget-base/home-widget.base';
import { HomeWidgetFrameComponent, HomeWidgetHelp } from '../home-widget-frame/home-widget-frame.component';
import { HomeDaysResult, HomeWidgetState } from '../home-widget-placeholder/home-widget-placeholder.types';

// the lanes, in order; the widget the lane opens on its day is the one of the same key
export type SinceLastVisitLane = 'vulnerabilities' | 'fixes' | 'exploited' | 'drift' | 'images' | 'rebuilds';

export interface SinceLastVisitClick {
  lane: SinceLastVisitLane;
  // "yyyy-MM-dd" (UTC)
  day: string;
}

const LANES: { key: SinceLastVisitLane; caption: string }[] = [
  { key: 'vulnerabilities', caption: 'New vulns' },
  { key: 'fixes', caption: 'New fixes' },
  { key: 'exploited', caption: 'Newly exploited' },
  { key: 'drift', caption: 'Drift' },
  { key: 'images', caption: 'New images' },
  { key: 'rebuilds', caption: 'Rebuilds' },
];

// Since your last visit: one strip for the "new" kinds of the home page (always collapsed): a lane per kind, a square
// per UTC day, the whole history range (as the days endpoints give it, the retention), not a window
// - the days of History drift, New images and Rebuilds are not asked again: the dashboard hands over the answers of the
//   widgets (one call of each endpoint per page); newly exploited is made of them, see the help
// - new vulns / new fixes / newly exploited: the summary endpoints (all per day, not limited)
// - the teal bars under the lanes are the days the home page was opened (once per day, not per lane; a bar per run of
//   days in a row), the orange corner a day
//   with known exploited
// a click on a square opens the widget of its lane on that day (the dashboard does it, see laneClicked) and the square stays
// selected as long as the widget is expanded on that day: a day (un)selected in the widget (un)selects the square, a collapse
// unselects it, and a click on the selected square drops the day filter of the widget
@Component({
  selector: 'app-home-since-last-visit',
  standalone: true,
  imports: [HomeWidgetFrameComponent, LaneStripComponent, TrivyBoxComponent, ChartTipDirective],
  templateUrl: './home-since-last-visit.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block min-w-0' },
})
export class HomeSinceLastVisitComponent extends HomeWidgetBase {
  protected readonly help: HomeWidgetHelp = {
    question: `What <strong>changed in my cluster</strong>, day by day? Spot the busy days and what came with them.`,
    goodToKnow: [
      `One lane per kind, one square per <strong>UTC day</strong>: new vulnerabilities (by first seen), new fixes (by the day the fix appeared), drift, new images, newly exploited, rebuilds (a running tag seen under a new digest, floating tags included).`,
      `The <strong>bars</strong> on the dashed line under the lanes are the days you opened the home page (one bar per run of days in a row), the <strong>orange corner</strong> a day with a known exploited (KEV / EUVD) vulnerability.`,
    ],
    trickyBits: [
      `The lanes <strong>do not add up</strong>. A new image that brings vulnerabilities other images already have is in <strong>new images</strong>, not in new vulnerabilities.`,
      `A vulnerability added to a running image is in <strong>drift</strong>, even when another image already had it; it is not in new vulnerabilities.`,
      `One new vulnerability on three images is three images in drift or new images, but <strong>one</strong> in new vulnerabilities.`,
      `Cluster reports have no image digest: never in drift or new images, but they can be in <strong>new vulnerabilities</strong>.`,
    ],
    tips: [
      `<strong>Click a square</strong> to open the widget of that lane on that day.`,
    ],
  };

  private readonly homeService = inject(HomeService);

  hint = input<string>('');
  namespaces = input.required<string[]>();
  severities = input.required<number[]>();
  // "yyyy-MM-dd"
  today = input.required<string>();
  // the days the home page was opened
  visitDays = input<string[]>([]);
  // the "(last x + today)" of the track: the earlier visits drawn (the kept ones in the history range), and today (opening
  // the home page records today, so it is always one of them)
  protected readonly visitsNote = computed(() => {
    const today = this.today();
    const earlier = this.visitColumns().filter((i) => this.columns()[i] !== today).length;
    return earlier > 0 ? `(last ${earlier} + today)` : '(today)';
  });
  // the previous visit day ("yyyy-MM-dd"); none = no earlier visit
  lastVisitDay = input<string | undefined>(undefined);
  // the answers of the History drift and the New images widgets (undefined: the widget is not there yet)
  drift = input<HomeDaysResult<HomeHistoryDriftDto> | undefined>(undefined);
  images = input<HomeDaysResult<HomeNewImagesDto> | undefined>(undefined);
  rebuilds = input<HomeDaysResult<HomeTagDriftDto> | undefined>(undefined);
  // changes (e.g. a counter) to reload with unchanged filters
  refresh = input<number>(0);

  // the selected square, from the dashboard: it follows the widgets (a day selected in the widget of a lane selects it here,
  // a collapse unselects it); null = none
  selection = input<SinceLastVisitClick | null>(null);

  laneClicked = output<SinceLastVisitClick>();
  // the selected square was clicked again: the widget of the lane drops its day filter
  laneCleared = output<SinceLastVisitLane>();
  // the refresh button: the strip reloads its own data, and asks for the widgets whose days it shows to reload theirs
  sourcesRefreshRequested = output<void>();

  // the strip selects and unselects by itself on a click; it follows the selection input when that changes
  protected readonly selected = linkedSignal<LaneStripSelection | null>(() => {
    const selection = this.selection();
    const laneIndex = LANES.findIndex((x) => x.key === selection?.lane);
    const columnIndex = this.columns().indexOf(selection?.day ?? '');

    return laneIndex >= 0 && columnIndex >= 0 ? { laneIndex, columnIndex } : null;
  });

  // every day of the history range: from the first day any of the endpoints starts at, to today
  protected readonly columns = computed(() => {
    const first = [
      this.drift()?.dto?.from,
      this.images()?.dto?.from,
      this.rebuilds()?.dto?.from,
      this.newVulnerabilities.value()?.from,
      this.newFixes.value()?.from,
      this.knownExploited.value()?.from,
    ]
      .filter((x): x is string => !!x)
      .sort()[0];
    if (!first) {
      return [];
    }

    const [year, month, day] = first.split('-').map(Number);
    const start = Date.UTC(year, month - 1, day);
    const count = Math.round((Date.parse(this.today()) - start) / 86_400_000) + 1;

    return Array.from({ length: Math.max(0, count) }, (_, i) =>
      new Date(start + i * 86_400_000).toISOString().substring(0, 10),
    );
  });

  private readonly scope = computed(() => ({
    severities: this.severities(),
    namespaces: this.namespaces().length > 0 ? this.namespaces() : undefined,
    refresh: this.refresh(),
    localRefresh: this.localRefresh(),
  }));

  private readonly newVulnerabilities = rxResource({
    params: this.scope,
    stream: ({ params }) =>
      this.homeService.getHomeNewVulnerabilitiesSummary({
        severities: params.severities,
        namespaces: params.namespaces,
      }),
  });

  // the known exploited ids by the day they became known exploited (the moment of the "new" of the known exploited widget)
  private readonly knownExploited = rxResource({
    params: this.scope,
    stream: ({ params }) => this.homeService.getHomeKnownExploitedSummary({ namespaces: params.namespaces }),
  });

  private readonly newFixes = rxResource({
    params: this.scope,
    stream: ({ params }) =>
      this.homeService.getHomeNewFixesSummary({
        severities: params.severities,
        namespaces: params.namespaces,
      }),
  });

  // the days the home page was opened (column indexes): a fact of the day, not of a lane, so one dot per day in the track
  // under the lanes (a corner on each lane made a full column of corners on every visit day)
  protected readonly visitColumns = computed(() => {
    const visits = new Set(this.visitDays());
    return this.columns().flatMap((day, i) => (visits.has(day) ? [i] : []));
  });

  protected readonly lanes = computed<LaneStripLane[]>(() => {
    const columns = this.columns();
    const perDay = (source: { day: string; value: number }[]): number[] => {
      const byDay = new Map<string, number>();
      source.forEach((x) => byDay.set(x.day, (byDay.get(x.day) ?? 0) + x.value));

      return columns.map((day) => byDay.get(day) ?? 0);
    };
    // the indexes of the columns that are one of the days
    const indexesOf = (days: string[]) => columns.flatMap((day, i) => (days.includes(day) ? [i] : []));

    const driftDays = this.drift()?.dto?.days ?? [];
    const imageDays = this.images()?.dto?.days ?? [];

    const values: Record<SinceLastVisitLane, number[]> = {
      vulnerabilities: perDay(
        (this.newVulnerabilities.value()?.days ?? []).map((d) => ({ day: d.day, value: d.activeVulnerabilities })),
      ),
      fixes: perDay((this.newFixes.value()?.days ?? []).map((d) => ({ day: d.day, value: d.activeVulnerabilities }))),
      exploited: perDay(
        (this.knownExploited.value()?.days ?? []).map((d) => ({ day: d.day, value: d.vulnerabilityIds })),
      ),
      drift: perDay(driftDays.map((d) => ({ day: d.day, value: d.added }))),
      images: perDay(imageDays.map((d) => ({ day: d.day, value: d.images }))),
      rebuilds: perDay((this.rebuilds()?.dto?.days ?? []).map((d) => ({ day: d.day, value: d.drifts }))),
    };

    const flagged: Partial<Record<SinceLastVisitLane, number[]>> = {
      drift: indexesOf(driftDays.filter((d) => d.addedKnownExploited > 0).map((d) => d.day)),
      images: indexesOf(imageDays.filter((d) => d.knownExploited > 0).map((d) => d.day)),
    };

    return LANES.map((lane) => ({
      caption: lane.caption,
      values: values[lane.key],
      emphasis2: flagged[lane.key] ?? [],
    }));
  });

  protected readonly state = computed<HomeWidgetState>(() => {
    const ownError = this.newVulnerabilities.error() ?? this.newFixes.error() ?? this.knownExploited.error();
    const error =
      this.drift()?.error ??
      this.images()?.error ??
      this.rebuilds()?.error ??
      (ownError ? ((ownError as Error)?.message ?? 'request failed') : undefined);
    if (error) {
      return { error };
    }

    const drift = this.drift()?.dto;
    const images = this.images()?.dto;
    const rebuilds = this.rebuilds()?.dto;
    const vulnerabilities = this.newVulnerabilities.value();
    const fixes = this.newFixes.value();
    const exploited = this.knownExploited.value();
    if (!drift || !images || !rebuilds || !vulnerabilities || !fixes || !exploited) {
      return {};
    }

    // each lane is as available as its endpoint: an unavailable one shows no squares
    const unavailable = [drift, images, rebuilds, vulnerabilities, fixes, exploited]
      .map((x) => x.unavailableReason)
      .filter((x): x is string => !!x);

    return {
      isAvailable: true,
      summary:
        this.lanes()
          .map((lane) => `${lane.caption}: ${lane.values.reduce((sum, v) => sum + v, 0)}`)
          .join(', ') + (unavailable.length > 0 ? ` (unavailable: ${[...new Set(unavailable)].join('; ')})` : ''),
    };
  });

  protected readonly lastVisitLabel = computed(() => {
    const lastVisit = this.lastVisitDay();
    if (!lastVisit) {
      return 'no earlier visit';
    }
    const days = Math.round((Date.parse(this.today()) - Date.parse(lastVisit)) / 86_400_000);

    return `previous visit ${days === 1 ? 'yesterday' : `${days} days ago`}`;
  });

  protected onRefresh(): void {
    this.refreshWidget();
    this.sourcesRefreshRequested.emit();
  }

  protected onCell(event: LaneStripCellClick): void {
    const lane = LANES[event.laneIndex].key;
    // the strip has already (un)selected the square
    if (this.selected() === null) {
      this.laneCleared.emit(lane);
    } else {
      this.laneClicked.emit({ lane, day: event.column });
    }
  }
}
