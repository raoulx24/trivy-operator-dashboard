import { HttpParams } from '@angular/common/http';

// the severity counters of a report dto, by severity id (as the backend's SeverityCounters / TrivyReportFilter.Count)
const COUNTER_BY_SEVERITY: Readonly<Record<number, string>> = {
  0: 'criticalCount',
  1: 'highCount',
  2: 'mediumCount',
  3: 'lowCount',
  4: 'unknownCount',
  5: 'noneCount',
};
const ALL_SEVERITIES = [0, 1, 2, 3, 4, 5];

// the toolbar filter of a report page, applied as the backend applies it (TrivyReportFilter + TrivyQuerySupport):
// a report stays when it is in one of the namespaces and has one of the severities; then the details of the other
// severities are dropped, their counters sent as -1 ("--"), and an image's occurrences in other namespaces dropped
export class DemoReportFilter {
  private constructor(
    // null: no filter on that dimension
    readonly namespaces: ReadonlySet<string> | null,
    readonly includedSeverities: ReadonlySet<number> | null,
  ) {}

  // namespaceNames (repeated) and excludedSeverities (comma separated ids), as the report pages send them
  static fromQuery(query: HttpParams): DemoReportFilter {
    const namespaces = (query.getAll('namespaceNames') ?? []).filter((x) => x.trim() !== '');
    const excluded = new Set(
      (query.get('excludedSeverities') ?? '')
        .split(',')
        .map((x) => x.trim())
        .filter((x) => x !== '')
        .map(Number),
    );
    const included = ALL_SEVERITIES.filter((id) => !excluded.has(id));

    return new DemoReportFilter(
      namespaces.length ? new Set(namespaces) : null,
      included.length === ALL_SEVERITIES.length ? null : new Set(included),
    );
  }

  // grouped by image (vulnerability, exposed secret): the occurrences are resources and imageInfos, side by side
  imageReports<T extends object>(reports: readonly T[]): T[] {
    return reports
      .filter((report) => this.hasAnySeverity(report))
      .map((report) => this.trimOccurrences(report))
      .filter((report): report is T => report !== undefined)
      .map((report) => this.trimSeverities(report));
  }

  // one per resource (config audit, rbac, infra; the cluster ones have no namespace)
  resourceReports<T extends object>(reports: readonly T[]): T[] {
    return reports
      .filter((report) => {
        const namespace = (report as Record<string, unknown>)['resourceNamespace'];
        return !this.namespaces || (typeof namespace === 'string' && this.namespaces.has(namespace));
      })
      .filter((report) => this.hasAnySeverity(report))
      .map((report) => this.trimSeverities(report));
  }

  private hasAnySeverity(report: object): boolean {
    if (!this.includedSeverities) return true;

    const counters = report as Record<string, unknown>;
    return [...this.includedSeverities].some((id) => {
      const count = counters[COUNTER_BY_SEVERITY[id]];
      return typeof count === 'number' && count > 0;
    });
  }

  private trimSeverities<T extends object>(report: T): T {
    const included = this.includedSeverities;
    if (!included) return report;

    const result = { ...report } as Record<string, unknown>;
    for (const [id, counter] of Object.entries(COUNTER_BY_SEVERITY)) {
      if (typeof result[counter] === 'number' && !included.has(Number(id))) result[counter] = -1;
    }
    if (Array.isArray(result['details'])) {
      result['details'] = (result['details'] as { severityId?: number }[]).filter(
        (detail) => detail.severityId === undefined || included.has(detail.severityId),
      );
    }
    return result as T;
  }

  // undefined: no occurrence left in the namespaces (the image is not there)
  private trimOccurrences<T extends object>(report: T): T | undefined {
    const namespaces = this.namespaces;
    if (!namespaces) return report;

    const image = report as Record<string, unknown>;
    const resources = (image['resources'] ?? []) as { namespaceName?: string }[];
    const imageInfos = (image['imageInfos'] ?? []) as { nameAndTag?: string; registry?: string }[];
    const indexes = resources
      .map((resource, i) => (resource.namespaceName && namespaces.has(resource.namespaceName) ? i : -1))
      .filter((i) => i >= 0);
    if (!indexes.length) return undefined;

    const keptInfos = imageInfos.length === resources.length ? indexes.map((i) => imageInfos[i]) : imageInfos;
    const last =
      keptInfos.find(
        (x) => x.nameAndTag === image['lastImageNameAndTag'] && x.registry === image['lastImageRegistry'],
      ) ?? keptInfos[0];
    const keptResources = indexes.map((i) => resources[i]);

    return {
      ...report,
      resources: keptResources,
      imageInfos: keptInfos,
      namespaceNames: [...new Set(keptResources.map((x) => x.namespaceName ?? ''))].sort(),
      lastImageNameAndTag: last?.nameAndTag ?? 'N/A',
      lastImageRegistry: last?.registry ?? 'N/A',
    };
  }
}

// rows of a denormalized list in one namespace (the namespaceName query parameter); all of them without it
export function inNamespace<T extends { resourceNamespace?: string | null }>(
  rows: readonly T[],
  query: HttpParams,
): T[] {
  const namespace = query.get('namespaceName');
  return namespace ? rows.filter((row) => row.resourceNamespace === namespace) : [...rows];
}

// a digest as a fixture file name ('sha256:ab..' -> 'sha256_ab..'), as the sanitizer writes it
export function digestFileName(digest: string): string {
  return digest.replace(/[^a-zA-Z0-9._-]/g, '_');
}
