import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Observable, of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { KubernetesContextsDto } from '@api/models/kubernetes-contexts-dto';
import { KubernetesContextsService } from '@api/services/kubernetes-contexts.service';
import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { PersistenceService } from '../persistence/persistence.service';
import { KubernetesContextStateService } from './kubernetes-context-state.service';

const KEY = 'settings.selectedKubernetesContext';

describe('KubernetesContextStateService', () => {
  let persistence: PersistenceService;
  let answer: () => Observable<KubernetesContextsDto>;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        { provide: PersistenceService, useClass: InMemoryPersistenceService },
        // a getter per subscription, so a retry asks again
        {
          provide: KubernetesContextsService,
          useValue: { getKubernetesContexts: () => new Observable((o) => answer().subscribe(o)) },
        },
      ],
    });
    persistence = TestBed.inject(PersistenceService);
    answer = () => of({ contexts: ['dev', 'prod'], current: 'dev' });
  });

  afterEach(() => vi.useRealTimers());

  const create = () => {
    const service = TestBed.inject(KubernetesContextStateService);
    TestBed.tick();
    return service;
  };

  it.each([
    ['the saved context', 'prod', 'dev', 'prod'],
    ['the one of the backend when nothing is saved', null, 'dev', 'dev'],
    ['the one of the backend when the saved one is gone', 'removed', 'dev', 'dev'],
    ['none when neither is in the list', 'removed', 'unknown', null],
    ['none when nothing is saved and the one of the backend is not in the list', null, 'unknown', null],
  ])('starts with %s, and saves it', (_, saved, current, expected) => {
    if (saved) persistence.setString(KEY, saved);
    answer = () => of({ contexts: ['dev', 'prod'], current });

    const service = create();

    expect(service.selectedContext()).toBe(expected);
    expect(service.selectedContextSync).toBe(expected);
    expect(persistence.getString(KEY)).toBe(expected);
  });

  it('selects a context of the list, and refuses another', () => {
    const service = create();

    service.setSelectedContext('prod');
    expect(service.selectedContext()).toBe('prod');
    expect(persistence.getString(KEY)).toBe('prod');

    service.setSelectedContext('unknown');
    expect(service.selectedContext()).toBe('prod');
    expect(persistence.getString(KEY)).toBe('prod');
  });

  it('has no contexts when the backend refuses, and keeps the saved one for the next time', () => {
    persistence.setString(KEY, 'prod');
    answer = () => throwError(() => new HttpErrorResponse({ status: 403 }));

    const service = create();

    expect(service.contexts()).toEqual([]);
    expect(service.selectedContext()).toBeNull();
    expect(persistence.getString(KEY)).toBe('prod');
  });

  it('asks again while the backend is down', () => {
    vi.useFakeTimers();
    vi.spyOn(console, 'warn').mockImplementation(() => undefined);
    const up = answer;
    answer = () => throwError(() => new HttpErrorResponse({ status: 503 }));
    const service = create();
    expect(service.selectedContext()).toBeNull();

    answer = up;
    vi.advanceTimersByTime(500);
    TestBed.tick();

    expect(service.selectedContext()).toBe('dev');
  });
});
