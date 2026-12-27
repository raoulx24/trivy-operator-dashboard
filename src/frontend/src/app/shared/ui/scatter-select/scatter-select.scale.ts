import { ScatterAxis, ScatterVertex } from './scatter-select.types';

// the maths of the scatter plot: the scales of its axes with their ticks, and what a region holds

const TARGET_TICKS = 4;
// room around the data when the axis has no min / max (linear: share of the range; log: factor)
const LINEAR_PAD = 0.05;
const LOG_PAD = 1.25;

export interface Scale {
  toPx(value: number): number;
  fromPx(px: number): number;
  ticks: number[];
}

// the scale of an axis over the values, drawn between the px from and to
export function buildScale(axis: ScatterAxis, values: number[], from: number, to: number): Scale {
  const log = axis.scale === 'log';
  const usable = log ? values.filter((v) => v > 0) : values;

  let min = axis.min ?? (usable.length ? Math.min(...usable) : log ? 1 : 0);
  let max = axis.max ?? (usable.length ? Math.max(...usable) : log ? 10 : 1);

  if (log) {
    min = Math.max(min, Number.MIN_VALUE);
    if (axis.min === undefined) min /= LOG_PAD;
    if (axis.max === undefined) max *= LOG_PAD;
    if (max <= min) max = min * 10;
    const lo = Math.log(min);
    const span = Math.log(max) - lo;
    return {
      toPx: (v) => from + ((Math.log(Math.max(v, min)) - lo) / span) * (to - from),
      fromPx: (px) => Math.exp(lo + ((px - from) / (to - from)) * span),
      ticks: logTicks(min, max),
    };
  }

  if (max <= min) {
    min -= 1;
    max += 1;
  }
  const pad = (max - min) * LINEAR_PAD;
  if (axis.min === undefined) min -= pad;
  if (axis.max === undefined) max += pad;
  const span = max - min;
  return {
    toPx: (v) => from + ((v - min) / span) * (to - from),
    fromPx: (px) => min + ((px - from) / (to - from)) * span,
    ticks: linearTicks(min, max),
  };
}

export function linearTicks(min: number, max: number): number[] {
  const raw = (max - min) / TARGET_TICKS;
  const magnitude = Math.pow(10, Math.floor(Math.log10(raw)));
  const step = ([1, 2, 5, 10].find((m) => m * magnitude >= raw) ?? 10) * magnitude;
  const result: number[] = [];
  for (let t = Math.ceil(min / step) * step; t <= max + step * 1e-9; t += step) {
    result.push(+t.toPrecision(12));
  }
  return result;
}

// the powers of ten inside the range; when the range holds fewer than three of them, also their 2x and 5x (1, 2, 5, 10, 20);
// when it is narrower than that, its two ends
export function logTicks(min: number, max: number): number[] {
  const result: number[] = [];
  for (let e = Math.ceil(Math.log10(min)); Math.pow(10, e) <= max; e++) result.push(Math.pow(10, e));
  if (result.length >= 3) return result;

  const fine: number[] = [];
  for (let e = Math.floor(Math.log10(min)); Math.pow(10, e) <= max; e++) {
    for (const m of [1, 2, 5]) {
      const v = m * Math.pow(10, e);
      if (v >= min && v <= max) fine.push(+v.toPrecision(12));
    }
  }
  if (fine.length >= 2) return fine;
  return result.length >= 2 ? result : [min, max].map((v) => +v.toPrecision(2));
}

// is the point inside the polygon (ray casting)
export function isInside(x: number, y: number, polygon: ScatterVertex[]): boolean {
  let result = false;
  for (let i = 0, j = polygon.length - 1; i < polygon.length; j = i++) {
    const a = polygon[i];
    const b = polygon[j];
    if (a.y > y !== b.y > y && x < ((b.x - a.x) * (y - a.y)) / (b.y - a.y) + a.x) result = !result;
  }
  return result;
}
