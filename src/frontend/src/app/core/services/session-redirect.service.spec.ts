import { DOCUMENT } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { RecordingLogSink } from '../../../testing/recording-log-sink';
import { LOG_SINKS } from '../logging/log-sink';
import { SessionRedirectService } from './session-redirect.service';

describe('SessionRedirectService', () => {
  const assign = vi.fn();
  let sink: RecordingLogSink;

  // a page of the app, freshly loaded
  const open = (href: string, baseURI = 'https://host/') => {
    TestBed.resetTestingModule();
    sink = new RecordingLogSink();
    TestBed.configureTestingModule({
      providers: [
        { provide: DOCUMENT, useValue: { baseURI, location: { href, assign } } },
        { provide: LOG_SINKS, useValue: sink, multi: true },
      ],
    });
    return TestBed.inject(SessionRedirectService);
  };

  beforeEach(() => {
    vi.useFakeTimers();
    sessionStorage.clear();
    assign.mockClear();
  });

  afterEach(() => {
    vi.restoreAllMocks();
    vi.useRealTimers();
    sessionStorage.clear();
  });

  it.each([
    ['the app at the root', 'https://host/sbom-reports', 'https://host/', '~/sbom-reports'],
    ['an ingress path', 'https://host/trivy/sbom-reports', 'https://host/trivy/', '~/sbom-reports'],
    ['the query and the fragment', 'https://host/page?a=1&b=2#x', 'https://host/', '~/page?a=1&b=2#x'],
    ['a page outside the base', 'https://host/another-app/page', 'https://host/trivy/', '~/'],
  ])('goes to sign in, and back to the page: %s', (_, href, base, returnUrl) => {
    open(href, base).redirectToLogin();

    expect(assign).toHaveBeenCalledOnce();
    const url = new URL(assign.mock.calls[0][0] as string);
    expect(url.origin + url.pathname).toBe(`${base}auth/login`);
    expect(Object.fromEntries(url.searchParams)).toEqual({ returnUrl });
  });

  it('goes once, however many calls fail', () => {
    const service = open('https://host/');
    service.redirectToLogin();
    service.redirectToLogin();
    service.redirectToLogin();

    expect(assign).toHaveBeenCalledOnce();
    expect(sink.entries).toEqual([]);
  });

  it('does not loop: a 401 right after signing in shows one error', () => {
    open('https://host/').redirectToLogin();
    vi.advanceTimersByTime(29_999);

    const reloaded = open('https://host/');
    reloaded.redirectToLogin();
    reloaded.redirectToLogin();

    expect(assign).toHaveBeenCalledOnce();
    expect(sink.entries).toHaveLength(1);
    expect(sink.entries[0]).toMatchObject({ level: 'error', toast: true });
  });

  it('goes again once the session of a later page ends', () => {
    open('https://host/').redirectToLogin();
    vi.advanceTimersByTime(30_000);
    open('https://host/').redirectToLogin();

    expect(assign).toHaveBeenCalledTimes(2);
  });

  it('works without a session storage', () => {
    const denied = () => {
      throw new Error('denied');
    };
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(denied);
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(denied);

    open('https://host/').redirectToLogin();

    expect(assign).toHaveBeenCalledOnce();
  });
});
