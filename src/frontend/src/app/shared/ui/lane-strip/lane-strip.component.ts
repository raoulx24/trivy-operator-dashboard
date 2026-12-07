import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  model,
  output,
} from '@angular/core';

import { cornerMarkerPath } from '../corner-marker/corner-marker-path';
import { CHART_TIP_SOURCE, ChartTip } from '../popover/chart-tip';
import { ScrollerComponent } from '../scroller/scroller.component';
import { PopoverDirective } from '../popover/popover.directive';

import { LaneStripCell, LaneStripCellClick, LaneStripLane, LaneStripRow, LaneStripSelection, LaneStripTipContext } from './lane-strip.types';

// the steps of color of a non-empty cell: the levels of the activity heatmap (quantiles of the values of the lane, the
// --tod-heatmap-level-N colors)
const LEVELS = 4;
// the longest a cell takes to light on (ms)
const MAX_FADE = 300;
// the height of the track of the marks (px), under the lanes; its bars are 2 * MARK_RADIUS high, with round ends
const MARK_ROW_HEIGHT = 10;
// the track is this much lower than the gap between the lanes (px), so it reads as apart from them
const MARK_OFFSET = 3;
const MARK_RADIUS = 3;
// the width of the bar of one marked column, as a share of the cell above it
const MARK_WIDTH = 0.8;

// lanes of squares on one shared horizontal axis: a caption on the left and a total on the right stay put, the squares
// scroll between them (app-scroller, at the end by default)
// - everything comes from the inputs: columns (their labels), lanes (caption, values, optional total), and per lane the columns to mark with a
//   triangle (emphasis1, emphasis2)
// - marks: the columns with a fact of the whole column (not of a lane), in one slim track under the lanes: a bar per run
//   of consecutive columns (a lone one is 80% of a cell wide), on a dashed line along the whole track; hovering a
//   marked column shows the popover with mark = true
// - the lightness of a cell is the level of its value among the values of its lane (quantiles, as in the activity
//   heatmap); zero is an empty cell
// - animate: when the data of a lane arrives (new values) its cells with a value light on one by one, in a random order of
//   place, all within animationDuration (ms) in total; a lane with the same values does not play again; the empty cells
//   are always there
// - the control does not know what the lanes or the columns mean
@Component({
  selector: 'app-lane-strip',
  standalone: true,
  imports: [PopoverDirective, ScrollerComponent],
  templateUrl: './lane-strip.component.html',
  styleUrl: './lane-strip.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [{ provide: CHART_TIP_SOURCE, useExisting: LaneStripComponent }],
})
export class LaneStripComponent {
  // the label of each column (the tooltip title), e.g. the day
  columns = input<string[]>([]);
  lanes = input<LaneStripLane[]>([]);

  // the selected cell, two-way: a click on a cell with a value selects it, a click on the selected one unselects it (the owner can also set it); null = none
  selected = model<LaneStripSelection | null>(null);

  // the cells light on when the data (lanes) is received; the whole animation takes animationDuration ms
  animate = input<boolean>(false);
  animationDuration = input<number>(600);

  cellSize = input<number>(24);
  cellGap = input<number>(4);

  // the cells with a value can be clicked (cellClicked)
  clickable = input<boolean>(true);

  // a fact of the whole column (not of one lane), e.g. a day of a visit: a bar in one track under the lanes, so it is
  // drawn once per column and not once per lane; the track is there only when there are marks
  marks = input<number[]>([]);
  // the text on the left of the track
  marksCaption = input<string>('');
  // a note after the caption, e.g. "(last 10)"; none when empty
  marksNote = input<string>('');

  cellClicked = output<LaneStripCellClick>();

  // the popover of an item is up to the owner (see ChartTipDirective)
  readonly tipShow = output<ChartTip<LaneStripTipContext>>();
  readonly tipMove = output<MouseEvent>();
  readonly tipHide = output<void>();


  protected readonly step = computed(() => this.cellSize() + this.cellGap());

  protected readonly width = computed(() => {
    const count = this.columns().length;
    return count === 0 ? 0 : count * this.step() - this.cellGap();
  });

  // room at both ends of the strip for what grows past its first and last cells (hover scale 1.12, the ring)
  protected readonly edgePad = 4;
  protected readonly markRowHeight = MARK_ROW_HEIGHT;
  protected readonly markOffset = MARK_OFFSET;
  protected readonly markRadius = MARK_RADIUS;

  // the marks: a set (tooltip) and their bars (only the columns that exist): a marked column is a rounded bar as wide as
  // MARK_WIDTH of a cell, under it; consecutive columns are one bar, from the start of the bar of the first to the end of
  // the bar of the last; the gaps show the dashed line
  private readonly markSet = computed(() => new Set(this.marks()));
  protected readonly hasMarks = computed(() => this.marks().length > 0);
  private readonly markColumns = computed(() => {
    const count = this.columns().length;
    return [...this.markSet()].filter((column) => column >= 0 && column < count).sort((a, b) => a - b);
  });
  private readonly markTop = computed(() => this.lanesHeight() + this.cellGap() + MARK_OFFSET);

  protected readonly markBars = computed(() => {
    const step = this.step();
    const inset = (this.cellSize() * (1 - MARK_WIDTH)) / 2;
    const y = this.markTop() + MARK_ROW_HEIGHT / 2 - MARK_RADIUS;

    const runs: { first: number; last: number }[] = [];
    for (const column of this.markColumns()) {
      const run = runs[runs.length - 1];
      if (run && column === run.last + 1) run.last = column;
      else runs.push({ first: column, last: column });
    }

    return runs.map((run) => ({
      first: run.first,
      x: run.first * step + inset,
      y,
      width: (run.last - run.first) * step + this.cellSize() - 2 * inset,
      height: 2 * MARK_RADIUS,
    }));
  });

  // the hover areas of the marks, one per marked column (a bar of several days shows the day under the pointer): the
  // column, the whole height of the track
  protected readonly markHits = computed(() => {
    const step = this.step();
    const y = this.markTop();
    return this.markColumns().map((column) => ({ column, x: column * step, y, width: step, height: MARK_ROW_HEIGHT }));
  });

  // the dashed line of the track: from the center of the first column to the center of the last one
  // split at the oldest mark: before it (xSparse to xSplit) the dashes are sparser, as nothing is known there (e.g. visits
  // older than the ones kept); from it on (xSplit to x2) the usual dashes
  protected readonly markTrack = computed(() => {
    const half = this.cellSize() / 2;
    const x2 = Math.max(half, this.width() - half);
    const oldest = this.markColumns()[0];
    const xSplit = oldest === undefined ? half : Math.min(x2, oldest * this.step() + half);
    return {
      x1: half,
      xSplit,
      x2,
      y: this.markTop() + MARK_ROW_HEIGHT / 2,
    };
  });

  private readonly lanesHeight = computed(() => {
    const count = this.lanes().length;
    return count === 0 ? 0 : count * this.step() - this.cellGap();
  });

  protected readonly height = computed(() => {
    const lanes = this.lanesHeight();
    return this.hasMarks() && lanes > 0 ? lanes + this.cellGap() + MARK_OFFSET + MARK_ROW_HEIGHT : lanes;
  });

  // how long one cell takes to light on (the last one starts at animationDuration minus this, so everything is done
  // within animationDuration)
  protected readonly fade = computed(() => Math.min(MAX_FADE, Math.max(0, this.animationDuration())));

  // when each cell of a lane lights on, per lane and kept while the lane is unchanged: a changed delay would restart the
  // animation of a cell that has already lit on (only the lanes that received new values play)
  private delayCache = new Map<string, (number | null)[]>();

  // [column] in ms (null: not animated): a random order over the cells with a value or a marker, evenly spread over the
  // time left after the fade of the last one
  private delaysOf(lane: LaneStripLane, count: number): (number | null)[] {
    const delays = new Array<number | null>(count).fill(null);
    const marked = new Set([...(lane.emphasis1 ?? []), ...(lane.emphasis2 ?? [])]);
    const columns: number[] = [];
    for (let column = 0; column < count; column++) {
      if ((lane.values[column] ?? 0) > 0 || marked.has(column)) columns.push(column);
    }

    // Fisher-Yates
    for (let i = columns.length - 1; i > 0; i--) {
      const j = Math.floor(Math.random() * (i + 1));
      [columns[i], columns[j]] = [columns[j], columns[i]];
    }

    const spread = Math.max(0, this.animationDuration() - this.fade());
    columns.forEach((column, i) => {
      delays[column] = columns.length > 1 ? (i / (columns.length - 1)) * spread : 0;
    });
    return delays;
  }

  protected readonly rows = computed<LaneStripRow[]>(() => {
    const size = this.cellSize();
    const step = this.step();
    const selected = this.selected();
    const count = this.columns().length;
    const animate = this.animate();
    const previousDelays = this.delayCache;
    const delayCache = new Map<string, (number | null)[]>();

    const rows = this.lanes().map((lane, laneIndex) => {
      const thresholds = this.thresholdsOf(lane.values);
      // a lane is the same lane while its values are (the animation plays again only for the lanes that changed)
      const key = `${laneIndex}|${lane.caption}|${count}|${lane.values.join(',')}`;
      const delayKey = `${key}|${this.animationDuration()}`;
      const delays = animate ? (previousDelays.get(delayKey) ?? this.delaysOf(lane, count)) : [];
      if (animate) delayCache.set(delayKey, delays);
      const emphasis1 = new Set(lane.emphasis1 ?? []);
      const emphasis2 = new Set(lane.emphasis2 ?? []);

      const cells: LaneStripCell[] = Array.from({ length: count }, (_, columnIndex) => {
        const value = lane.values[columnIndex] ?? 0;
        return {
          columnIndex,
          value,
          background: value > 0 ? `var(--tod-heatmap-level-${1 + thresholds.filter((t) => value > t).length})` : null,
          emphasis1Path: emphasis1.has(columnIndex)
            ? cornerMarkerPath(columnIndex * step, laneIndex * step, size, 'bottom-left')
            : null,
          emphasis2Path: emphasis2.has(columnIndex)
            ? cornerMarkerPath(columnIndex * step, laneIndex * step, size, 'top-right')
            : null,
          selected: selected?.laneIndex === laneIndex && selected.columnIndex === columnIndex,
          litDelay: delays[columnIndex] ?? null,
        };
      });

      return { key, lane, total: lane.total ?? lane.values.reduce((sum, v) => sum + v, 0), cells };
    });

    // only the delays of the lanes still there are kept
    this.delayCache = delayCache;
    return rows;
  });

  // the upper bounds of the quantile steps, distinct (fewer steps when the values have few distinct ones); as the heatmap
  private thresholdsOf(laneValues: number[]): number[] {
    const values = laneValues.filter((v) => v > 0).sort((a, b) => a - b);
    const result: number[] = [];
    if (values.length === 0) return result;

    for (let k = 1; k < LEVELS; k++) {
      const t = values[Math.max(0, Math.ceil((k / LEVELS) * values.length) - 1)];
      if (t < values[values.length - 1] && !result.includes(t)) result.push(t);
    }
    return result;
  }

  protected onCellClick(row: LaneStripRow, laneIndex: number, cell: LaneStripCell): void {
    if (!this.clickable() || cell.value <= 0) return;
    // a click on the selected cell unselects it
    this.selected.set(cell.selected ? null : { laneIndex, columnIndex: cell.columnIndex });
    this.cellClicked.emit({
      laneIndex,
      columnIndex: cell.columnIndex,
      lane: row.lane,
      column: this.columns()[cell.columnIndex],
      value: cell.value,
    });
  }

  protected tipContext(row: LaneStripRow, laneIndex: number, cell: LaneStripCell): LaneStripTipContext {
    return {
      column: this.columns()[cell.columnIndex],
      caption: row.lane.caption,
      value: cell.value,
      emphasis1: cell.emphasis1Path !== null,
      emphasis2: cell.emphasis2Path !== null,
      marked: this.markSet().has(cell.columnIndex),
      mark: false,
      laneIndex,
      columnIndex: cell.columnIndex,
    };
  }

  // the context of a marked column of the track (not of a lane: laneIndex -1, the caption of the track)
  protected markTipContext(columnIndex: number): LaneStripTipContext {
    return {
      column: this.columns()[columnIndex],
      caption: this.marksCaption(),
      value: 0,
      emphasis1: false,
      emphasis2: false,
      marked: true,
      mark: true,
      laneIndex: -1,
      columnIndex,
    };
  }
}
