import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { PersistenceService } from '@core/persistence/persistence.service';
import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { AccessTrackingService } from './access-tracking.service';

const KEY = 'vulnerabilityReportsHistory.accessDays';

describe('AccessTrackingService', () => {
  let service: AccessTrackingService;
  let persistence: PersistenceService;

  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      providers: [{ provide: PersistenceService, useClass: InMemoryPersistenceService }],
    });
    service = TestBed.inject(AccessTrackingService);
    persistence = TestBed.inject(PersistenceService);
  });

  afterEach(() => vi.useRealTimers());

  const visit = (utc: string) => {
    vi.setSystemTime(new Date(utc));
    return service.trackAccess('Vulnerability Reports History');
  };

  it('keeps one visit per UTC day, the last one, newest first', () => {
    visit('2026-06-29T08:00:00Z');
    visit('2026-06-30T00:30:00+02:00');
    const days = visit('2026-06-30T10:00:00Z');

    expect(days).toEqual([
      { day: '2026-06-30', utc: '2026-06-30T10:00:00.000Z' },
      { day: '2026-06-29', utc: '2026-06-29T22:30:00.000Z' },
    ]);
    expect(JSON.parse(persistence.getString(KEY) ?? '')).toEqual(days);
  });

  it('keeps the last 20 days visited', () => {
    for (let i = 1; i <= 22; i++) visit(`2026-06-${String(i).padStart(2, '0')}T08:00:00Z`);
    const days = visit('2026-08-01T08:00:00Z');

    expect(days).toHaveLength(20);
    expect([days[0].day, days[1].day, days[19].day]).toEqual(['2026-08-01', '2026-06-22', '2026-06-04']);
  });

  it.each(['{not json', '{"day":"2026-06-29"}', 'null'])('starts over from a value it cannot use: %s', (value) => {
    persistence.setString(KEY, value);

    expect(visit('2026-06-30T10:00:00Z').map((x) => x.day)).toEqual(['2026-06-30']);
    expect(JSON.parse(persistence.getString(KEY) ?? '')).toHaveLength(1);
  });
});
