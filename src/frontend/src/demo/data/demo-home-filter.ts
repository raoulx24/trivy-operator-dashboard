import { HttpParams } from '@angular/common/http';

// the server's defaults and maximum (HomeController, HomeService)
const DEFAULT_SEVERITY_IDS = [0, 1];
const DEFAULT_LIMIT = 20;
const MAX_LIMIT = 500;
const DEFAULT_WINDOW_MS = 86_400_000;

// the home widgets' parameters, as the backend reads them (HomeFilter): the namespaces (none = all), the severities
// (none = critical and high), the window start (none = the last 24 hours), the number of items
export class DemoHomeFilter {
  private constructor(
    readonly namespaces: ReadonlySet<string> | undefined,
    readonly severityIds: readonly number[],
    readonly since: string,
    readonly limit: number,
  ) {}

  static fromQuery(query: HttpParams): DemoHomeFilter {
    const namespaces = query.getAll('namespaces') ?? [];
    const severityIds = (query.getAll('severities') ?? []).map(Number).filter((x) => Number.isInteger(x));
    const limit = Number(query.get('limit') ?? DEFAULT_LIMIT);

    return new DemoHomeFilter(
      namespaces.length > 0 ? new Set(namespaces) : undefined,
      severityIds.length > 0 ? [...new Set(severityIds)].sort((a, b) => a - b) : DEFAULT_SEVERITY_IDS,
      query.get('since') ?? new Date(Date.now() - DEFAULT_WINDOW_MS).toISOString(),
      Math.min(Math.max(Number.isFinite(limit) ? limit : DEFAULT_LIMIT, 1), MAX_LIMIT),
    );
  }

  // the key of the answers recorded once per choice of severities
  get severityKey(): string {
    return this.severityIds.join(',');
  }

  hasSeverity(severityId: number | null | undefined): boolean {
    return severityId !== null && severityId !== undefined && this.severityIds.includes(severityId);
  }

  // an item of some namespaces: in the scope when one of them is asked for (or no namespace is)
  inNamespaces(names: readonly string[] | null | undefined): boolean {
    return !this.namespaces || (names ?? []).some((x) => this.namespaces!.has(x));
  }

  inNamespace(name: string | null | undefined): boolean {
    return !this.namespaces || (name !== null && name !== undefined && this.namespaces.has(name));
  }

  // at or after the window start (a missing date never is)
  isSince(date: string | null | undefined): boolean {
    return !!date && Date.parse(date) >= Date.parse(this.since);
  }

  take<T>(items: readonly T[]): T[] {
    return items.slice(0, this.limit);
  }
}

// ordinal string order (as the server's StringComparer.Ordinal)
export function ordinal(a: string, b: string): number {
  return a < b ? -1 : a > b ? 1 : 0;
}
