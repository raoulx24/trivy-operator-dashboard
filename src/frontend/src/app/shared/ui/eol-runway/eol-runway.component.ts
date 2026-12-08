import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';

import { CHART_TIP_SOURCE, ChartTip } from '../popover/chart-tip';
import { PopoverService } from '../popover/popover.service';
import { ScrollerComponent } from '../scroller/scroller.component';

import {
  EOL_RISK_DAYS,
  EOL_STATE_LABELS,
  EOL_STATE_ORDER,
  eolRelative,
  eolStateDescription,
  eolStateOf,
  parseEolDay,
} from './eol-runway.state';
import { EolRunwayBar, EolRunwayItem, EolRunwayState, EolRunwayTick, EolRunwayTip } from './eol-runway.types';

// all sizes are in px: the drawing is as wide as the host, so the text keeps its size (text-sm)
const DEFAULT_WIDTH = 480;
// the label (130) and, at its right end, the room for the state icon (EOL, risky)
const LABEL_WIDTH = 144;
const ICON_SIZE = 10;
const ICON_GUTTER = 14;
// one pattern id per runway (the ids of a page are shared)
let nextHatchId = 0;
const COUNT_WIDTH = 64;
// the room after the axis end for the "goes on" arrow
const ARROW_WIDTH = 18;
const MIN_AXIS_WIDTH = 60;
const TOP_HEIGHT = 18;
const ROW_HEIGHT = 24;
const BAR_HEIGHT = 10;
const AXIS_HEIGHT = 22;
const MIN_BAR_WIDTH = 6;
// the longest a bar takes to grow (ms)
const MAX_GROW = 600;
// the padding of the box of the rows (the one of app-scroller, kept on the top and the axis drawings too), left and right
const SIDE_PADDING = 8;

// the height (px) of a runway with this many rows, the top and the axis included: the maxHeight that shows them all
export function eolRunwayHeight(rows: number): number {
  return TOP_HEIGHT + rows * ROW_HEIGHT + AXIS_HEIGHT;
}

// the runway of OS cycles: one bar per cycle, from the left edge of the axis to its end of life, with today marked
// - the axis shows monthsBefore months before today and yearsAfter years after; a later end is a bar to the axis end, then a dashed line and an arrow
// - an end older than the axis start is a short stub at the left; the stub tells it is over, not when
// - colors: supported, only security fixes (end of active support passed), risky (end of life in less than riskDays
//   days, whatever the support phase), end of life passed
// - "today" is above the chart, the years below it, so they never overlap
// - animate: the runway starts clear and when the data arrives the bars grow from the left, one after the other in a random
//   order of rows, all within animationDuration (ms) in total; the same data does not play again (a resize does not)
// - the top ("today") and the axis (the years) are drawn apart, the rows are in a vertical app-scroller, as tall as they are up to
//   maxHeight (px, the top and the axis included): more rows scroll; null = all the rows are shown
// - dates are "yyyy-MM-dd" (UTC); items are drawn sorted by end of life
@Component({
  selector: 'app-eol-runway',
  standalone: true,
  imports: [ScrollerComponent],
  templateUrl: './eol-runway.component.html',
  styleUrl: './eol-runway.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [{ provide: CHART_TIP_SOURCE, useExisting: EolRunwayComponent }],
})
export class EolRunwayComponent {
  items = input<EolRunwayItem[]>([]);
  // "yyyy-MM-dd"
  today = input.required<string>();
  monthsBefore = input<number>(6);
  yearsAfter = input<number>(3);
  // an end of life in less than this many days is risky: it has its own color, whatever the support phase
  riskDays = input<number>(EOL_RISK_DAYS);
  animate = input<boolean>(false);
  maxHeight = input<number | null>(null);
  animationDuration = input<number>(1000);
  protected readonly barHeight = BAR_HEIGHT;
  protected readonly rowHeight = ROW_HEIGHT;
  protected readonly top = TOP_HEIGHT;
  protected readonly axisHeight = AXIS_HEIGHT;
  protected readonly barsLeft = LABEL_WIDTH;
  protected readonly iconSize = ICON_SIZE;
  protected readonly iconX = LABEL_WIDTH - ICON_GUTTER;
  protected readonly hatchId = `eol-runway-hatch-${nextHatchId++}`;

  private readonly hostWidth = signal(DEFAULT_WIDTH);
  // the width of the drawings: the host without the padding at its sides
  protected readonly viewWidth = computed(() => Math.max(0, this.hostWidth() - 2 * SIDE_PADDING));
  // how long one bar takes to grow (the last one starts at animationDuration minus this, so everything is done within
  // animationDuration)
  protected readonly grow = computed(() => Math.min(MAX_GROW, Math.max(0, this.animationDuration())));

  // what the growth depends on: the cycles (not the width); the delays are kept while it is unchanged, as a changed delay
  // would restart the growth of a bar that has already grown
  private delayCache?: { key: string; id: number; delays: Map<string, number> };
  private delayCacheId = 0;

  // per label, in ms: a random order of the rows, evenly spread over the time left after the growth of the last one
  private delaysOf(labels: string[], key: string) {
    if (this.delayCache?.key === key) return this.delayCache;

    const order = [...labels];
    // Fisher-Yates
    for (let i = order.length - 1; i > 0; i--) {
      const j = Math.floor(Math.random() * (i + 1));
      [order[i], order[j]] = [order[j], order[i]];
    }

    const spread = Math.max(0, this.animationDuration() - this.grow());
    const delays = new Map(order.map((label, i) => [label, order.length > 1 ? (i / (order.length - 1)) * spread : 0]));
    this.delayCache = { key, id: ++this.delayCacheId, delays };
    return this.delayCache;
  }

  private readonly barsWidth = computed(() =>
    Math.max(MIN_AXIS_WIDTH, this.viewWidth() - LABEL_WIDTH - COUNT_WIDTH - ARROW_WIDTH),
  );

  protected readonly countX = computed(() => this.barsLeft + this.barsWidth() + ARROW_WIDTH + COUNT_WIDTH);
  protected readonly arrowX = computed(() => this.barsLeft + this.barsWidth());

  // the popover of an item is up to the owner (see ChartTipDirective)
  readonly tipShow = output<ChartTip<EolRunwayTip>>();
  readonly tipMove = output<MouseEvent>();
  readonly tipHide = output<void>();
  // a click on a bar (the owner decides, e.g. to expand its widget)
  readonly barClick = output<void>();
  // the bars show the pointer cursor
  clickable = input<boolean>(false);

  protected readonly popover = inject(PopoverService);

  constructor() {
    const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    const destroyRef = inject(DestroyRef);
    // never leave the popover behind when the runway goes away while hovered
    destroyRef.onDestroy(() => this.popover.hide());

    afterNextRender(() => {
      const observer = new ResizeObserver(() => {
        const width = Math.floor(host.clientWidth);
        if (width > 0) this.hostWidth.set(width);
      });
      observer.observe(host);
      destroyRef.onDestroy(() => observer.disconnect());
    });
  }

  // [axis start, axis end, today], in ms
  private readonly domain = computed<[number, number, number] | undefined>(() => {
    const today = this.parse(this.today());
    if (today === undefined) return undefined;

    const start = new Date(today);
    start.setUTCMonth(start.getUTCMonth() - this.monthsBefore());
    const end = new Date(today);
    end.setUTCFullYear(end.getUTCFullYear() + this.yearsAfter());
    return [start.getTime(), end.getTime(), today];
  });

  protected readonly bars = computed<EolRunwayBar[]>(() => {
    const domain = this.domain();
    if (!domain) return [];
    const [start, end, today] = domain;
    const items = this.items();
    const dataKey = JSON.stringify([
      this.animationDuration(),
      this.riskDays(),
      this.today(),
      items.map((x) => [x.label, x.eolFrom, x.eoasFrom ?? null, x.images]),
    ]);
    const lit = this.animate()
      ? this.delaysOf(
          items.map((x) => x.label),
          dataKey,
        )
      : undefined;

    return items
      .map((item) => ({ item, eol: this.parse(item.eolFrom), eoas: this.parse(item.eoasFrom ?? undefined) }))
      .filter((x): x is { item: EolRunwayItem; eol: number; eoas: number | undefined } => x.eol !== undefined)
      .sort((a, b) => a.eol - b.eol)
      .map(({ item, eol, eoas }, i) => {
        const state = eolStateOf(eol, eoas, today, this.riskDays());
        const width = Math.max(MIN_BAR_WIDTH, this.scale(Math.min(eol, end), start, end));

        return {
          label: item.label,
          state,
          y: i * ROW_HEIGHT,
          width,
          clipped: eol > end,
          overdueWidth: state === 'eol' ? Math.max(0, this.scale(today, start, end) - width) : 0,
          imagesLabel: `${item.images} img`,
          tip: this.tipOf(item, state, eol, eoas, today),
          key: `${lit?.id ?? 0}|${item.label}`,
          growDelay: lit?.delays.get(item.label) ?? null,
        };
      });
  });

  protected readonly legend = computed(() =>
    EOL_STATE_ORDER.map((state) => ({
      state,
      label: EOL_STATE_LABELS[state],
      description: eolStateDescription(state, this.riskDays()),
    })),
  );

  protected readonly todayX = computed(() => {
    const domain = this.domain();
    return domain ? LABEL_WIDTH + this.scale(domain[2], domain[0], domain[1]) : 0;
  });

  protected readonly ticks = computed<EolRunwayTick[]>(() => {
    const domain = this.domain();
    if (!domain) return [];
    const [start, end] = domain;

    const ticks: EolRunwayTick[] = [];
    for (let year = new Date(start).getUTCFullYear() + 1; Date.UTC(year, 0, 1) < end; year++) {
      ticks.push({ label: String(year), x: LABEL_WIDTH + this.scale(Date.UTC(year, 0, 1), start, end) });
    }
    return ticks;
  });

  protected readonly rowsHeight = computed(() => this.bars().length * ROW_HEIGHT);
  // the height of the scroller of the rows: all of them, or what maxHeight leaves after the top and the axis (one row at least)
  protected readonly rowsViewHeight = computed(() => {
    const max = this.maxHeight();
    return max === null
      ? this.rowsHeight()
      : Math.min(this.rowsHeight(), Math.max(ROW_HEIGHT, max - TOP_HEIGHT - AXIS_HEIGHT));
  });

  private scale(ms: number, start: number, end: number): number {
    return ((ms - start) / (end - start)) * this.barsWidth();
  }

  private tipOf(
    item: EolRunwayItem,
    state: EolRunwayState,
    eol: number,
    eoas: number | undefined,
    today: number,
  ): EolRunwayTip {
    return {
      label: item.label,
      eol: `${item.eolFrom} (${this.relative(eol, today)})`,
      eoas: eoas === undefined ? undefined : `${item.eoasFrom} (${this.relative(eoas, today)})`,
      securityFixesOnly: state === 'eoas',
      endsSoon: state === 'risky',
    };
  }

  private relative(ms: number, today: number): string {
    return eolRelative(ms, today);
  }

  private parse(day: string | undefined): number | undefined {
    return parseEolDay(day);
  }
}
