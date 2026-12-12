import { HttpErrorResponse, HttpHeaders, HttpParams } from '@angular/common/http';
import { Observable, of, switchMap, throwError } from 'rxjs';

import { DemoFixtureLoadOptions, DemoFixtureStore } from '../data/demo-fixture-store';

// one endpoint of the demo backend
export interface DemoRoute {
  readonly method: 'GET' | 'POST' | 'PUT' | 'DELETE';
  // the swagger path without the leading slash, e.g. 'api/vulnerability-reports/{uid}'
  readonly path: string;

  // the response body
  handle(request: DemoRequest, context: DemoContext): Observable<unknown>;
}

// what a handler gets from the request
export interface DemoRequest {
  // the values of the {placeholders} in the route path, decoded
  readonly pathParams: Readonly<Record<string, string>>;
  readonly query: HttpParams;
  // Accept, for the exports that answer json or xml
  readonly headers: HttpHeaders;
  // the body of a POST / PUT (what the app sent), undefined otherwise
  readonly body?: unknown;
}

// what a handler can use
export interface DemoContext {
  readonly fixtures: DemoFixtureStore;
}

// the fixture name of an api path: 'api/app-versions/latest' -> 'app-versions_latest'
export function fixtureNameOf(path: string): string {
  return path.replace(/^api\//, '').replace(/\//g, '_');
}

// a GET answered with its recorded fixture as it is (no parameters to apply)
export function fixtureRoute(path: string, options?: DemoFixtureLoadOptions): DemoRoute {
  const name = fixtureNameOf(path);
  return {
    method: 'GET',
    path,
    handle: (_request, context) => context.fixtures.load(name, options),
  };
}

// an error answer, as the server would send it
export function errorOf(status: number, statusText: string, url: string, detail?: string): Observable<never> {
  return throwError(
    () =>
      new HttpErrorResponse({
        status,
        statusText,
        url,
        error: detail ? { title: statusText, detail, status } : null,
      }),
  );
}

// one answer of a map fixture written in parts; 404 when it was not recorded
export function entryOf<T>(
  fixtures: DemoFixtureStore,
  name: string,
  key: string,
  options?: DemoFixtureLoadOptions,
): Observable<T> {
  return fixtures
    .entry<T>(name, key, options)
    .pipe(switchMap((entry) => (entry === undefined ? errorOf(404, 'Not Found', name) : of(entry))));
}
