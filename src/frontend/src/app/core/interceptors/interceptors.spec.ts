import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { provideApiConfiguration } from '@api/api-configuration';
import { InMemoryPersistenceService } from '../../../testing/in-memory-persistence.service';
import { RecordingLogSink } from '../../../testing/recording-log-sink';
import { LOG_SINKS } from '../logging/log-sink';
import { PersistenceService } from '../persistence/persistence.service';
import { SessionRedirectService } from '../services/session-redirect.service';
import { httpErrorLoggingInterceptor } from './http-error-logging.interceptor';
import { kubernetesContextInterceptor } from './kubernetes-context.interceptor';
import { sessionExpiredInterceptor } from './session-expired.interceptor';

// the three together, in the order of app.config.ts, with the real KubernetesContextStateService
describe('the HTTP interceptors', () => {
  // relative, as in the environments (it works under an ingress path)
  const root = './';
  const contextsUrl = `${root}api/kubernetes-contexts`;
  const redirectToLogin = vi.fn();
  const sink = new RecordingLogSink();
  let http: HttpClient;
  let backend: HttpTestingController;

  beforeEach(() => {
    redirectToLogin.mockClear();
    sink.entries.length = 0;
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(
          withInterceptors([httpErrorLoggingInterceptor, kubernetesContextInterceptor, sessionExpiredInterceptor]),
        ),
        provideHttpClientTesting(),
        provideApiConfiguration(root),
        { provide: PersistenceService, useClass: InMemoryPersistenceService },
        { provide: LOG_SINKS, useValue: sink, multi: true },
        { provide: SessionRedirectService, useValue: { redirectToLogin } },
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => backend.verify());

  // sends a request, answers it with the status, gives the error the caller sees
  const fail = (url: string, status: number) => {
    let error: unknown;
    http.get(url).subscribe({ error: (e: unknown) => (error = e) });
    backend.expectOne(url).flush(null, { status, statusText: 'x' });
    return error;
  };
  const answerContexts = () => {
    backend.expectOne(contextsUrl).flush({ contexts: ['dev', 'prod'], current: 'dev' });
    TestBed.tick();
  };

  describe('the Kubernetes context', () => {
    it('is not on the first request, nor on the one of the contexts it sends', () => {
      http.get(`${root}api/x`).subscribe();

      expect(backend.expectOne(`${root}api/x`).request.headers.has('X-Kubernetes-Context')).toBe(false);
      expect(backend.expectOne(contextsUrl).request.headers.has('X-Kubernetes-Context')).toBe(false);
    });

    it('is on the requests after it is known', () => {
      http.get(`${root}api/x`).subscribe();
      backend.expectOne(`${root}api/x`);
      answerContexts();

      http.get(`${root}api/y`).subscribe();
      expect(backend.expectOne(`${root}api/y`).request.headers.get('X-Kubernetes-Context')).toBe('dev');
    });
  });

  describe('the session', () => {
    it('signs in again on a 401 of the backend, and the caller still gets the error', () => {
      const error = fail(`${root}api/x`, 401);
      answerContexts();

      expect(redirectToLogin).toHaveBeenCalledOnce();
      expect(error).toBeInstanceOf(HttpErrorResponse);
      expect(error).toMatchObject({ status: 401 });
    });

    it.each([
      ['a 403', `${root}api/x`, 403],
      ['a 500', `${root}api/x`, 500],
      ['a 401 of another host', 'https://other/api/x', 401],
      ['a 401 of the same host, outside the app', '/other-app/x', 401],
    ])('does nothing on %s', (_, url, status) => {
      const error = fail(url, status);
      answerContexts();

      expect(redirectToLogin).not.toHaveBeenCalled();
      expect(error).toMatchObject({ status });
    });
  });

  it('logs a failed request without a toast, and the caller still gets the error', () => {
    const error = fail(`${root}api/x`, 500);
    answerContexts();

    expect(error).toMatchObject({ status: 500 });
    expect(sink.entries).toHaveLength(1);
    expect(sink.entries[0]).toMatchObject({
      level: 'error',
      source: 'HTTP',
      message: `GET ${root}api/x failed (500)`,
      toast: false,
    });
  });
});
