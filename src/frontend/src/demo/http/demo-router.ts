import { HttpHeaders, HttpParams } from '@angular/common/http';
import { inject, Injectable, InjectionToken } from '@angular/core';

import { DemoRequest, DemoRoute } from './demo-route';

// every route of the demo backend (provideDemoBackend fills it)
export const DEMO_ROUTES = new InjectionToken<DemoRoute[]>('DEMO_ROUTES');

interface CompiledRoute {
  readonly route: DemoRoute;
  readonly segments: string[];
  // more literal segments win: 'api/x/active-namespaces' over 'api/x/{uid}'
  readonly literalCount: number;
}

// finds the route of a request
@Injectable()
export class DemoRouter {
  private readonly routes: CompiledRoute[] = inject(DEMO_ROUTES).map((route) => {
    const segments = route.path.split('/');
    return { route, segments, literalCount: segments.filter((x) => !this.isPlaceholder(x)).length };
  });

  // path: relative to the api root, without the query (e.g. 'api/vulnerability-reports/abc')
  match(
    method: string,
    path: string,
    query: HttpParams,
    headers: HttpHeaders,
  ): { route: DemoRoute; request: DemoRequest } | undefined {
    const pathSegments = path.split('/');
    let best: { compiled: CompiledRoute; pathParams: Record<string, string> } | undefined;

    for (const compiled of this.routes) {
      if (compiled.route.method !== method || compiled.segments.length !== pathSegments.length) continue;

      const pathParams = this.matchSegments(compiled.segments, pathSegments);
      if (pathParams && (!best || compiled.literalCount > best.compiled.literalCount)) {
        best = { compiled, pathParams };
      }
    }

    return best ? { route: best.compiled.route, request: { pathParams: best.pathParams, query, headers } } : undefined;
  }

  private matchSegments(templateSegments: string[], pathSegments: string[]): Record<string, string> | undefined {
    const pathParams: Record<string, string> = {};
    for (let i = 0; i < templateSegments.length; i++) {
      const template = templateSegments[i];
      if (this.isPlaceholder(template)) {
        pathParams[template.slice(1, -1)] = decodeURIComponent(pathSegments[i]);
      } else if (template !== pathSegments[i]) {
        return undefined;
      }
    }
    return pathParams;
  }

  private isPlaceholder(segment: string): boolean {
    return segment.startsWith('{') && segment.endsWith('}');
  }
}
