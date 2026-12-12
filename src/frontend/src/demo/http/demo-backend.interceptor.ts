import { HttpErrorResponse, HttpInterceptorFn, HttpParams, HttpRequest, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { map, Observable, of, throwError } from 'rxjs';

import { ApiConfiguration } from '@api/api-configuration';
import { injectLogger } from '@core/logging/inject-logger';
import { DemoFixtureStore } from '../data/demo-fixture-store';
import { DemoRouter } from './demo-router';

// reported once per path (a page may call the same missing endpoint many times)
const reportedMissing = new Set<string>();
let isMutationReported = false;

// the demo backend: answers every api call from the recorded fixtures; nothing leaves the browser
export const demoBackendInterceptor: HttpInterceptorFn = (req, next) => {
  const path = apiPathOf(req, inject(ApiConfiguration).rootUrl);
  if (path === undefined) {
    return next(req);
  }

  const log = injectLogger('Demo');
  const match = inject(DemoRouter).match(req.method, path, queryOf(req), req.headers);

  if (!match) {
    if (req.method !== 'GET') {
      // changes are not possible in the demo: answered as done, told once
      if (!isMutationReported) {
        isMutationReported = true;
        log.info('Changes are not available in the demo.', { toast: true });
      }
      return respond(req, null);
    }

    if (!reportedMissing.has(path)) {
      reportedMissing.add(path);
      console.warn(`[demo] no data for GET ${path}`);
    }
    return throwError(() => new HttpErrorResponse({ status: 404, statusText: 'Not Found (demo)', url: req.url }));
  }

  // a fixture that fails to load errors like a backend would: the app's error handling shows it
  const body$: Observable<unknown> = match.route.handle(
    { ...match.request, body: req.body },
    { fixtures: inject(DemoFixtureStore) },
  );
  return body$.pipe(map((body) => new HttpResponse({ status: 200, body: asResponseType(req, body), url: req.url })));
};

// 'api/...' relative to the api root, without the query; undefined for anything else (assets, other hosts)
function apiPathOf(req: HttpRequest<unknown>, rootUrl: string): string | undefined {
  if (!req.url.startsWith(rootUrl)) return undefined;

  const path = req.url
    .slice(rootUrl.length)
    .split('?')[0]
    .replace(/^\.?\//, '');
  return path.startsWith('api/') ? path : undefined;
}

// the query of the request: its params plus whatever was written into the url itself
function queryOf(req: HttpRequest<unknown>): HttpParams {
  const inUrl = req.url.split('?')[1];
  if (!inUrl) return req.params;

  let query = req.params;
  new URLSearchParams(inUrl).forEach((value, key) => (query = query.append(key, value)));
  return query;
}

// a text request (the exports) gets text, everything else the object as it is
function asResponseType(req: HttpRequest<unknown>, body: unknown): unknown {
  return req.responseType === 'text' && typeof body !== 'string' ? JSON.stringify(body) : body;
}

function respond(req: HttpRequest<unknown>, body: unknown): Observable<HttpResponse<unknown>> {
  return of(new HttpResponse({ status: 200, body, url: req.url }));
}
