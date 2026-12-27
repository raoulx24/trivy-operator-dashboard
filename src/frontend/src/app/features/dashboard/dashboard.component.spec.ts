import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { HomeService } from '@api/services/home.service';
import { PersistenceService } from '@core/persistence/persistence.service';
import { MainAppInitService } from '@core/services/main-app-init.service';
import { AccessTrackingService } from '@features/history-reports/access-tracking.service';
import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { DashboardComponent } from './dashboard.component';

const NOW = '2026-06-30T12:00:00.000Z';
const today = { day: '2026-06-30', utc: NOW };

// the window and the filters; the class, without its template
describe('DashboardComponent', () => {
  let persistence: PersistenceService;
  let visits: { day: string; utc: string }[];
  let namespaces: Observable<string[]>;

  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date(NOW));
    visits = [today, { day: '2026-06-28', utc: '2026-06-28T09:00:00.000Z' }];
    namespaces = of(['web', 'api']);
    TestBed.configureTestingModule({
      providers: [
        { provide: HomeService, useValue: { getHomeNamespaces: () => namespaces } },
        { provide: AccessTrackingService, useValue: { trackAccess: () => visits } },
        { provide: MainAppInitService, useValue: { backendSettingsDto: signal({ vrHistoryMaxAgeDays: 10 }) } },
        { provide: PersistenceService, useClass: InMemoryPersistenceService },
      ],
    });
    TestBed.overrideComponent(DashboardComponent, { set: { template: '', imports: [] } });
    persistence = TestBed.inject(PersistenceService);
  });

  afterEach(() => vi.useRealTimers());

  const open = () => {
    const { componentInstance } = TestBed.createComponent(DashboardComponent);
    TestBed.tick();
    return componentInstance;
  };

  it.each([
    ['lastVisit', '2026-06-28T09:00:00.000Z'],
    ['24h', '2026-06-29T12:00:00.000Z'],
    ['7d', '2026-06-23T12:00:00.000Z'],
    ['history', '2026-06-20T12:00:00.000Z'],
  ])('the window %s starts at %s', (mode, since) => {
    persistence.setString('home.windowMode', mode);

    expect(open()['since']()).toBe(since);
  });

  it('starts no earlier than the history, for an old visit', () => {
    visits = [today, { day: '2026-01-01', utc: '2026-01-01T09:00:00.000Z' }];

    expect(open()['since']()).toBe('2026-06-20T12:00:00.000Z');
  });

  it('takes the history window on a first visit, and offers no previous one', () => {
    visits = [today];
    const page = open();

    expect([page['windowMode'](), page['changedWindow']()]).toEqual(['history', null]);
    expect(page['windowOptions']().map((x) => x.disabled)).toEqual([true, false, false, false]);
  });

  it('names the window only when it is not the default one', () => {
    const page = open();
    expect(page['changedWindow']()).toBeNull();
    expect(page['windowOptions']().some((x) => x.disabled)).toBe(false);
    page['windowMode'].set('7d');
    expect(page['changedWindow']()).toBe('Last 7 days');
  });

  it('starts with the defaults when the saved filters cannot be used', () => {
    persistence.setString('home.windowMode', 'century');
    persistence.setObject('home.severityIds', [9, '1']);
    persistence.setObject('home.namespaces', { web: true });
    const page = open();

    expect([page['windowMode'](), page['severityIds'](), page['namespaces']()]).toEqual(['lastVisit', [0, 1], []]);
    expect(page['activeImagesOnly']()).toBe(true);
  });

  it('keeps what can be used of the saved filters', () => {
    persistence.setObject('home.severityIds', [4, 9, 0]);
    persistence.setObject('home.namespaces', ['old', 7]);
    persistence.setString('home.activeImagesOnly', 'false');
    const page = open();

    expect([page['severityIds'](), page['namespaces'](), page['activeImagesOnly']()]).toEqual([[4, 0], ['old'], false]);
    // a selected namespace without data can still be removed
    expect(page['namespaceOptions']()).toEqual(['api', 'old', 'web']);
  });

  it('saves the filters as they change', () => {
    const page = open();
    page['severityIds'].set([2]);
    page['windowMode'].set('24h');
    TestBed.tick();

    expect(persistence.getObject('home.severityIds')).toEqual([2]);
    expect(persistence.getString('home.windowMode')).toBe('24h');
  });

  it('has only the selected namespaces when they cannot be read', () => {
    namespaces = throwError(() => new Error('down'));
    persistence.setObject('home.namespaces', ['web']);

    expect(open()['namespaceOptions']()).toEqual(['web']);
  });

  it('writes on the widgets what they count', () => {
    const page = open();
    expect(page['changesHint']()).toBe('since 2026-06-28 (UTC) · critical/high');
    page['severityIds'].set([0, 1, 2, 3, 4]);
    page['namespaces'].set(['web']);
    expect(page['stateHint']()).toBe('now · all severities · 1 namespace');
    page['namespaces'].set(['web', 'api']);
    page['activeImagesOnly'].set(false);
    expect(page['historyDriftHint']()).toBe(
      'per UTC day, history retention · all severities · 2 namespaces · with stale images',
    );
  });

  it('follows the day of the widget selected, not of the one that collapses', () => {
    const page = open();
    page['onGlanceDay']('drift', '2026-06-29');
    page['onGlanceDay']('images', null);
    expect(page['glanceSelection']()).toEqual({ lane: 'drift', day: '2026-06-29' });
    page['onGlanceDay']('drift', null);
    expect(page['glanceSelection']()).toBeNull();
  });
});
