import { describe, expect, it } from 'vitest';

import { buildScale, isInside, linearTicks, logTicks } from './scatter-select.scale';

describe('the scale of a scatter axis', () => {
  it('leaves 5% around the data, and nothing at an end that is given', () => {
    const free = buildScale({}, [0, 100], 0, 110);
    expect([free.toPx(0), free.toPx(100)]).toEqual([5, 105]);

    const fixed = buildScale({ min: 0, max: 200 }, [50, 100], 0, 100);
    expect([0, 100, 200].map(fixed.toPx)).toEqual([0, 50, 100]);
  });

  it('is the same back from the px, also downwards (the y axis)', () => {
    for (const scale of [buildScale({}, [3, 80], 200, 10), buildScale({ scale: 'log' }, [3, 80], 200, 10)]) {
      expect(scale.toPx(80)).toBeLessThan(scale.toPx(3));
      expect(scale.fromPx(scale.toPx(42))).toBeCloseTo(42, 6);
    }
  });

  it('puts equal factors at equal distances when log', () => {
    const scale = buildScale({ scale: 'log', min: 1, max: 1000 }, [], 0, 300);

    expect([1, 10, 100, 1000].map((x) => Math.round(scale.toPx(x)))).toEqual([0, 100, 200, 300]);
  });

  it('leaves a factor of 1.25 around the data when log', () => {
    const scale = buildScale({ scale: 'log' }, [10, 100], 0, 100);

    expect(scale.fromPx(0)).toBeCloseTo(8);
    expect(scale.fromPx(100)).toBeCloseTo(125);
  });

  it('puts what a log scale cannot show at its start, and does not count it', () => {
    const scale = buildScale({ scale: 'log' }, [0, -5, 10, 100], 0, 100);

    expect([scale.toPx(0), scale.toPx(-5)]).toEqual([0, 0]);
    expect(scale.fromPx(0)).toBeCloseTo(8);
  });

  it('has a range also for one value, or none', () => {
    const one = buildScale({}, [5], 0, 100);
    expect(one.toPx(5)).toBeCloseTo(50);
    expect(one.ticks).toEqual([4, 5, 6]);
    expect(buildScale({}, [], 0, 100).ticks).toContain(0);

    expect(buildScale({ scale: 'log', min: 5, max: 5 }, [], 0, 100).fromPx(100)).toBeCloseTo(50);
    expect(buildScale({ scale: 'log' }, [], 0, 100).ticks).toEqual([1, 2, 5, 10]);
  });
});

describe('the ticks', () => {
  it('are round numbers, a few of them, inside the range', () => {
    expect(linearTicks(0, 100)).toEqual([0, 50, 100]);
    expect(linearTicks(3, 11)).toEqual([4, 6, 8, 10]);
    expect(linearTicks(-1, 1)).toEqual([-1, -0.5, 0, 0.5, 1]);
    // no 0.30000000000000004
    expect(linearTicks(0, 0.4)).toEqual([0, 0.1, 0.2, 0.3, 0.4]);
  });

  it('are the powers of ten when log, with their 2x and 5x when they are few', () => {
    expect(logTicks(0.5, 2000)).toEqual([1, 10, 100, 1000]);
    expect(logTicks(1.6, 25)).toEqual([2, 5, 10, 20]);
    expect(logTicks(0.01, 0.1)).toEqual([0.01, 0.02, 0.05, 0.1]);
  });

  it('are the two ends when the range holds none', () => {
    expect(logTicks(3.14, 4.2)).toEqual([3.1, 4.2]);
  });
});

describe('isInside', () => {
  const at = (...points: [number, number][]) => points.map(([x, y]) => ({ x, y }));

  it('tells the points in the region, also in a hollow one', () => {
    // a U
    const region = at([0, 0], [10, 0], [10, 10], [7, 10], [7, 3], [3, 3], [3, 10], [0, 10]);

    expect(isInside(1, 8, region)).toBe(true);
    expect(isInside(9, 8, region)).toBe(true);
    expect(isInside(5, 1, region)).toBe(true);
    expect(isInside(5, 8, region)).toBe(false);
    expect(isInside(11, 5, region)).toBe(false);
    expect(isInside(-1, 5, region)).toBe(false);
  });

  it('follows the slanted sides', () => {
    const triangle = at([0, 0], [10, 0], [0, 10]);

    expect([isInside(4, 4, triangle), isInside(6, 6, triangle)]).toEqual([true, false]);
  });

  it('has nothing in a line, or without points', () => {
    expect([isInside(0, 0, []), isInside(1, 1, at([0, 0], [2, 2]))]).toEqual([false, false]);
  });
});
