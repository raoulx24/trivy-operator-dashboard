// the levels of the cells of a heatmap (activity-heatmap, matrix-heatmap): 0 for no value, then 1 up to the number of levels

// the upper bounds of the quantile steps of the values above 0, distinct (fewer steps when the values have few distinct ones)
export function quantileThresholds(values: number[], levels: number): number[] {
  const sorted = values.filter((v) => v > 0).sort((a, b) => a - b);

  if (sorted.length === 0) return [];

  const result: number[] = [];
  for (let k = 1; k < levels; k++) {
    const t = sorted[Math.max(0, Math.ceil((k / levels) * sorted.length) - 1)];
    if (t < sorted[sorted.length - 1] && !result.includes(t)) result.push(t);
  }
  return result;
}

export function levelOf(value: number, thresholds: number[]): number {
  if (value <= 0) return 0;
  return 1 + thresholds.filter((t) => value > t).length;
}
