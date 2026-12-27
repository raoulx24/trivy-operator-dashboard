import { HttpErrorResponse } from '@angular/common/http';
import { defer, of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { isTransientError, RetryPolicy, retryWithBackoff } from './retry-policy.utils';

const http = (status: number) => new HttpErrorResponse({ status });

afterEach(() => {
  vi.restoreAllMocks();
  vi.useRealTimers();
});

describe('RetryPolicy', () => {
  it('doubles the delay up to the cap', () => {
    const policy = new RetryPolicy({ initialDelayMs: 1_000, maxDelayMs: 5_000, multiplier: 2, jitter: 'none' });

    expect([0, 1, 2, 3, 4].map((attempt) => policy.delayFor(attempt))).toEqual([1_000, 2_000, 4_000, 5_000, 5_000]);
  });

  it('gives no delay once the retries are used', () => {
    const policy = new RetryPolicy({ maxRetries: 2 });

    expect(policy.delayFor(1)).not.toBeNull();
    expect(policy.delayFor(2)).toBeNull();
  });

  it('retries forever by default, at most 30s apart', () => {
    const delay = new RetryPolicy().delayFor(10_000);

    expect(delay).toBeGreaterThanOrEqual(15_000);
    expect(delay).toBeLessThanOrEqual(30_000);
  });

  it.each([
    ['equal', 0, 500],
    ['equal', 0.5, 750],
    ['full', 0, 0],
    ['full', 0.5, 500],
  ] as const)('with the %s jitter and a random of %d waits %d ms', (jitter, random, expected) => {
    vi.spyOn(Math, 'random').mockReturnValue(random);

    expect(new RetryPolicy({ initialDelayMs: 1_000, jitter }).delayFor(0)).toBe(expected);
  });
});

describe('isTransientError', () => {
  it.each([0, 408, 429, 500, 503])('retries a %i', (status) => {
    expect(isTransientError(http(status))).toBe(true);
  });

  it.each([400, 401, 403, 404])('does not retry a %i', (status) => {
    expect(isTransientError(http(status))).toBe(false);
  });

  it('retries what is not an HTTP answer, as a timeout', () => {
    expect(isTransientError(new Error('timeout'))).toBe(true);
  });
});

describe('retryWithBackoff', () => {
  const policy = new RetryPolicy({ initialDelayMs: 100, multiplier: 2, jitter: 'none', maxRetries: 2 });

  // fails with the errors, one per call, then answers 'ok'
  const run = (errors: unknown[], shouldRetry?: (err: unknown) => boolean) => {
    const seen = { calls: 0, values: [] as string[], error: undefined as unknown, retries: [] as [number, number][] };
    defer(() => {
      const error = errors[seen.calls++];
      return error ? throwError(() => error) : of('ok');
    })
      .pipe(
        retryWithBackoff(policy, {
          shouldRetry,
          onRetry: (attempt, delayMs) => seen.retries.push([attempt, delayMs]),
        }),
      )
      .subscribe({ next: (x) => seen.values.push(x), error: (e: unknown) => (seen.error = e) });
    return seen;
  };

  beforeEach(() => vi.useFakeTimers());

  it('waits before each retry, then answers', () => {
    const seen = run([http(503), http(503)]);
    expect(seen.calls).toBe(1);

    vi.advanceTimersByTime(99);
    expect(seen.calls).toBe(1);
    vi.advanceTimersByTime(1);
    expect(seen.calls).toBe(2);
    vi.advanceTimersByTime(200);

    expect(seen.values).toEqual(['ok']);
    expect(seen.retries).toEqual([
      [1, 100],
      [2, 200],
    ]);
  });

  it('gives the last error once the retries are used', () => {
    const last = http(500);
    const seen = run([http(503), http(503), last]);
    vi.runAllTimers();

    expect(seen.calls).toBe(3);
    expect(seen.error).toBe(last);
  });

  it('gives an error not worth retrying at once', () => {
    const seen = run([http(404)]);

    expect(seen.error).toMatchObject({ status: 404 });
    expect(seen.retries).toEqual([]);
  });

  it('asks the caller which errors to retry, when it says', () => {
    const seen = run([http(404)], () => true);
    vi.runAllTimers();

    expect(seen.values).toEqual(['ok']);
  });
});
