import { HttpParams } from '@angular/common/http';
import { combineLatest, forkJoin, map, of, switchMap } from 'rxjs';

import { DemoFixtureStore } from '../data/demo-fixture-store';
import { DemoRoute, entryOf, errorOf, fixtureRoute } from '../http/demo-route';

// the pages besides the reports and the home page: vulnerability history, image updates, the image overview, the
// vulnerability overview and the public records; what the demo does not do (scan on demand, SBOM downloads) answers as
// such

// ---------------------------------------------------------------------------------------------------------------------
// vulnerability history (VulnerabilityReportsHistoryMappings): recorded for the kept namespaces, every severity and
// status; here filtered as the server does

interface HistoryMoment {
  moment: string;
  addedCount: number[];
  droppedCount: number[];
}

interface HistoryImage {
  digest: string;
  namespaceNames: string[];
  status: number;
  criticalCount: number;
  highCount: number;
  mediumCount: number;
  lowCount: number;
  unknownCount: number;
  details: HistoryMoment[];
}

const COUNTERS = ['criticalCount', 'highCount', 'mediumCount', 'lowCount', 'unknownCount'] as const;
const STATUS_IDS: Record<string, number> = { Fresh: 0, Active: 1, Stale: 2 };

class HistoryFilter {
  private constructor(
    readonly namespaces: ReadonlySet<string> | undefined,
    readonly severities: ReadonlySet<number> | undefined,
    readonly statuses: ReadonlySet<number> | undefined,
  ) {}

  static fromQuery(query: HttpParams): HistoryFilter {
    const namespaces = query.getAll('namespaceNames') ?? [];
    const excluded = new Set(
      (query.get('excludedSeverities') ?? '')
        .split(',')
        .filter((x) => x.trim() !== '')
        .map(Number),
    );
    const statuses = (query.getAll('statuses') ?? []).map((x) => STATUS_IDS[x] ?? Number(x));
    return new HistoryFilter(
      namespaces.length > 0 ? new Set(namespaces) : undefined,
      excluded.size > 0 ? new Set([0, 1, 2, 3, 4].filter((x) => !excluded.has(x))) : undefined,
      statuses.length > 0 ? new Set(statuses) : undefined,
    );
  }

  includesNamespace(ns: string): boolean {
    return !this.namespaces || this.namespaces.has(ns);
  }

  // a count of a severity left out is -1 ("--")
  count(severityId: number, value: number): number {
    return !this.severities || this.severities.has(severityId) ? value : -1;
  }

  // as if Trivy only knew the asked severities: an image whose history never had one of them is not there
  hasAnySeverity(image: HistoryImage): boolean {
    if (!this.severities) return true;
    return [...this.severities].some(
      (id) =>
        image[COUNTERS[id]] > 0 ||
        image.details.some((x) => (x.addedCount[id] ?? 0) > 0 || (x.droppedCount[id] ?? 0) > 0),
    );
  }
}

const historyList: DemoRoute = {
  method: 'GET',
  path: 'api/vulnerability-reports-history',
  handle: (request, context) =>
    combineLatest([
      context.fixtures.load<HistoryImage[]>('vulnerability-reports-history'),
      context.fixtures.load<Record<string, HistoryImage[]>>('vulnerability-reports-history_by-namespaces'),
    ]).pipe(
      map(([all, byNamespaces]) => {
        const filter = HistoryFilter.fromQuery(request.query);
        // the server's answer for the namespaces asked (an image's timeline and counts are per namespace); all of
        // them (or none asked): the whole list
        const images = (filter.namespaces && byNamespaces[[...filter.namespaces].sort().join(',')]) || all;
        return (
          images
            .filter((x) => x.namespaceNames.some((ns) => filter.includesNamespace(ns)) && filter.hasAnySeverity(x))
            // the status as the server gave it (the timeline here is trimmed to the recorded snapshots)
            .map((x) => {
              return {
                ...x,
                namespaceNames: x.namespaceNames.filter((ns) => filter.includesNamespace(ns)),
                ...Object.fromEntries(COUNTERS.map((key, id) => [key, filter.count(id, x[key])])),
                details: x.details.map((d) => ({
                  ...d,
                  addedCount: d.addedCount.map((count, id) => filter.count(id, count)),
                  droppedCount: d.droppedCount.map((count, id) => filter.count(id, count)),
                })),
              };
            })
            .filter((x) => !filter.statuses || filter.statuses.has(x.status))
        );
      }),
    ),
};

interface HistoryRow {
  resourceNamespace: string;
}

// the denormalized rows, of one namespace when the page asks for one
const historyDenormalized: DemoRoute = {
  method: 'GET',
  path: 'api/vulnerability-reports-history/denormalized',
  handle: (request, context) =>
    context.fixtures.load<HistoryRow[]>('vulnerability-reports-history_denormalized').pipe(
      map((rows) => {
        const ns = request.query.get('namespaceName');
        return ns === null ? rows : rows.filter((x) => x.resourceNamespace === ns);
      }),
    ),
};

// the snapshots of the asked images (the latest recorded of each)
const historySnapshots: DemoRoute = {
  method: 'POST',
  path: 'api/vulnerability-reports-history/snapshots',
  handle: (request, context) => {
    const digests = Array.isArray(request.body) ? (request.body as string[]) : [];
    if (digests.length === 0) return of([]);
    return forkJoin(
      digests.map((digest) =>
        context.fixtures.entry<unknown[]>('vulnerability-reports-history_snapshots', digest).pipe(map((x) => x ?? [])),
      ),
    ).pipe(map((lists) => lists.flat()));
  },
};

// ---------------------------------------------------------------------------------------------------------------------
// image updates, the image overview, CVE details

interface TagBuilds {
  registry: string;
  repository: string;
  tag: string;
  value: unknown;
}

const tagBuilds: DemoRoute = {
  method: 'GET',
  path: 'api/image-updates/tag-builds',
  handle: (request, context) =>
    context.fixtures.load<TagBuilds[]>('image-updates_tag-builds').pipe(
      switchMap((list) => {
        const [registry, repository, tag] = ['registry', 'repository', 'tag'].map((x) => request.query.get(x));
        const found = list.find((x) => x.registry === registry && x.repository === repository && x.tag === tag);
        return found ? of(found.value) : errorOf(404, 'Not Found', 'api/image-updates/tag-builds');
      }),
    ),
};

const imageOverview: DemoRoute = {
  method: 'GET',
  path: 'api/image-overview/digest',
  handle: (request, context) => entryOf(context.fixtures, 'image-overview_digest', request.query.get('digest') ?? ''),
};

// 200 when the overview is there, 404 when not
const imageOverviewCheck: DemoRoute = {
  method: 'GET',
  path: 'api/image-overview/digest/check',
  handle: (request, context) =>
    entryOf(context.fixtures, 'image-overview_digest', request.query.get('digest') ?? '').pipe(map(() => null)),
};

// the overview of a vulnerability id: as recorded (sanitized); an id not recorded is in no report the demo has, which
// the server answers with an empty overview
const vulnerabilityOverview: DemoRoute = {
  method: 'GET',
  path: 'api/vulnerability-overview/{vulnerabilityId}',
  handle: (request, { fixtures }) => {
    const id = (request.pathParams['vulnerabilityId'] ?? '').trim().toUpperCase();
    return fixtures.entry('vulnerability-overview', id).pipe(
      map(
        (entry) =>
          entry ?? {
            isAvailable: true,
            unavailableReason: null,
            vulnerabilityId: id,
            title: null,
            link: null,
            published: null,
            modified: null,
            severityId: null,
            packages: [],
            images: [],
          },
      ),
    );
  },
};

// a public record (CVE.org / OSV.dev), as recorded: public facts, so its dates are not moved; fetched "now". An id
// without one answers 404, as the server does when the source has no record
function publicRecordOf(fixtures: DemoFixtureStore, name: string, id: string, title: string, detail: string) {
  return fixtures
    .entry<Record<string, unknown>>(name, id, { shiftDates: false })
    .pipe(
      switchMap((entry) =>
        entry
          ? of({ ...entry, fetchedAt: new Date().toISOString() })
          : errorOf(404, title, `api/${name}/${id}`, detail),
      ),
    );
}

const cveDetails: DemoRoute = {
  method: 'GET',
  path: 'api/cve-details/{cveId}',
  handle: (request, { fixtures }) => {
    const id = (request.pathParams['cveId'] ?? '').trim().toUpperCase();
    return publicRecordOf(
      fixtures,
      'cve-details',
      id,
      'CVE details not found',
      `The CVE details provider has no record of ${id} (yet).`,
    );
  },
};

// the Debian temporary ids have no public record, as in the backend
const advisoryDetails: DemoRoute = {
  method: 'GET',
  path: 'api/advisory-details/{id}',
  handle: (request, { fixtures }) => {
    const id = (request.pathParams['id'] ?? '').trim().toUpperCase();
    const detail = id.startsWith('TEMP-')
      ? `${id} is a Debian temporary id - it has no public record; see the Trivy page.`
      : `OSV.dev has no record of ${id} (yet).`;
    return publicRecordOf(fixtures, 'advisory-details', id, 'Advisory details not found', detail);
  },
};

// ---------------------------------------------------------------------------------------------------------------------
// not in the demo

const NOT_IN_DEMO = 'Not available in the demo';

export const pageRoutes: DemoRoute[] = [
  historyList,
  historyDenormalized,
  historySnapshots,
  fixtureRoute('api/image-updates'),
  tagBuilds,
  imageOverview,
  imageOverviewCheck,
  vulnerabilityOverview,
  cveDetails,
  advisoryDetails,
  fixtureRoute('api/cve-enrichment'),

  // scan on demand: the recorded scans and their results; nothing new is scanned, cancelled or deleted
  fixtureRoute('api/scan-on-demand/scans'),
  {
    method: 'GET',
    path: 'api/scan-on-demand/results/{digest}',
    handle: (request, { fixtures }) => entryOf(fixtures, 'scan-on-demand_results', request.pathParams['digest'] ?? ''),
  },
  ...(
    [
      ['POST', 'api/scan-on-demand/scans'],
      ['DELETE', 'api/scan-on-demand/scans/{id}'],
      ['POST', 'api/scan-on-demand/scans/{id}/cancel'],
      ['DELETE', 'api/scan-on-demand/results/{digest}'],
    ] as const
  ).map(([method, path]): DemoRoute => ({
    method,
    path,
    handle: () => errorOf(501, NOT_IN_DEMO, path, 'Scanning images is not available in the demo.'),
  })),
  // the SBOM download (a zip the server builds)
  {
    method: 'POST',
    path: 'api/sbom-reports/export',
    handle: () =>
      errorOf(501, NOT_IN_DEMO, 'api/sbom-reports/export', 'Downloading SBOMs is not available in the demo.'),
  },
];
