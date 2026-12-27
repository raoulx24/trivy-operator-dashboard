import { describe, expect, it } from 'vitest';

import { levelOf, quantileThresholds } from './heatmap-levels';

describe('the levels of a heatmap', () => {
  it('split the values above 0 in equal parts, whatever their order', () => {
    expect(quantileThresholds([8, 0, 3, 1, 6, 2, 7, 4, 5, 0], 4)).toEqual([2, 4, 6]);
    // not in equal parts: the lower levels get the more
    expect(quantileThresholds([1, 2, 3, 4, 5], 4)).toEqual([2, 3, 4]);
  });

  it('are fewer when the values have few distinct ones, and the highest value has its own', () => {
    expect(quantileThresholds([1, 1, 1, 9], 4)).toEqual([1]);
    expect(quantileThresholds([5, 5], 4)).toEqual([]);
    expect(quantileThresholds([3, 7], 4)).toEqual([3]);
  });

  it('are none without a value above 0', () => {
    expect(quantileThresholds([], 4)).toEqual([]);
    expect(quantileThresholds([0, -1], 4)).toEqual([]);
  });

  it('put a value in the first level that holds it: 0 only for no value', () => {
    expect([-1, 0, 1, 2, 3, 6, 7, 99].map((x) => levelOf(x, [2, 4, 6]))).toEqual([0, 0, 1, 1, 2, 3, 4, 4]);
    expect(levelOf(5, [])).toBe(1);
  });

  it('do not reorder the values given', () => {
    const values = [3, 1, 2];
    quantileThresholds(values, 4);

    expect(values).toEqual([3, 1, 2]);
  });
});
