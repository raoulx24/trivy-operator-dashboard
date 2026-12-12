import { combineLatest, map, Observable } from 'rxjs';

import { DemoFixtureStore } from '../data/demo-fixture-store';
import { DemoHomeFilter, ordinal } from '../data/demo-home-filter';
import { DemoRequest, DemoRoute, entryOf, fixtureNameOf, fixtureRoute } from '../http/demo-route';

// The home page. Recorded for the kept namespaces, every severity and the whole window (build/demo/record.mjs); here
// filtered down to what a widget asks, where the items carry it (namespaces, severity, a date). What an item counts
// (its images, namespaces, workloads) stays as recorded: an answer does not say how it splits per namespace.
// - the lists whose counts depend on the severities: recorded once per choice of severities ('<name>_by-severities')
// - the lists of rows (one severity each): recorded per severity, merged here in the server's order
// - the searches: their whole result sets, searched here with the server's rules
// - the details: maps by key ('<name>' = the endpoint's fixture name), loaded in parts

interface ItemsDto<T> {
  items: T[];
}

interface NamespacedItem {
  namespaceNames?: string[] | null;
}

// a row: one vulnerability of one package (new vulnerabilities, new fixes, waiting fixes)
interface VulnerabilityRow extends NamespacedItem {
  vulnerabilityId: string;
  severityId: number;
  images: number;
  workloads: number;
  imageDigests?: string[][] | null;
  firstSeenAt?: string | null;
  fixAppearedAt?: string | null;
  fixSince?: string | null;
}

interface Totals {
  vulnerabilityIds: number;
  activeVulnerabilities: number;
  images: number;
  namespaces: number;
  workloads: number;
}

type RowDateKey = 'firstSeenAt' | 'fixAppearedAt';
type Handler = (request: DemoRequest, fixtures: DemoFixtureStore, filter: DemoHomeFilter) => Observable<unknown>;

const get = (path: string, handle: Handler): DemoRoute => ({
  method: 'GET',
  path,
  handle: (request, context) => handle(request, context.fixtures, DemoHomeFilter.fromQuery(request.query)),
});

// the key of a detail map (the same as build/demo/demo-config.mjs homeKey)
const homeKey = (...parts: string[]): string => parts.join('|');

const bySeverities = (path: string): string => `${fixtureNameOf(path)}_by-severities`;

// ---------------------------------------------------------------------------------------------------------------------
// orders (HomeService)

// the most images first
const byReach = (a: VulnerabilityRow, b: VulnerabilityRow): number =>
  b.images - a.images || a.severityId - b.severityId || ordinal(a.vulnerabilityId, b.vulnerabilityId);

// the longest waiting first; without a date by reach only
function byWaiting(a: VulnerabilityRow, b: VulnerabilityRow): number {
  const aSince = a.fixSince ? Date.parse(a.fixSince) : undefined;
  const bSince = b.fixSince ? Date.parse(b.fixSince) : undefined;
  if (aSince === undefined || bSince === undefined) {
    if (aSince !== bSince) return aSince === undefined ? 1 : -1;
  } else if (aSince !== bSince) {
    return aSince - bSince;
  }
  return b.images - a.images || a.severityId - b.severityId;
}

// ---------------------------------------------------------------------------------------------------------------------
// lists

// the items of the asked namespaces, then the limit
function namespacedList<T extends NamespacedItem>(path: string, take = true): DemoRoute {
  const name = fixtureNameOf(path);
  return get(path, (_request, fixtures, filter) =>
    fixtures.load<ItemsDto<T>>(name).pipe(
      map((dto) => {
        const items = dto.items.filter((x) => filter.inNamespaces(x.namespaceNames));
        return { ...dto, items: take ? filter.take(items) : items };
      }),
    ),
  );
}

// recorded per choice of severities: that answer, then (when the items carry them) the asked namespaces and the limit
function bySeveritiesList<T>(
  path: string,
  shape?: (items: T[], filter: DemoHomeFilter, request: DemoRequest) => T[],
): DemoRoute {
  return get(path, (request, fixtures, filter) =>
    entryOf<ItemsDto<T>>(fixtures, bySeverities(path), filter.severityKey).pipe(
      map((dto) => ({ ...dto, items: filter.take(shape ? shape(dto.items, filter, request) : dto.items) })),
    ),
  );
}

// recorded per choice of severities, answered as it is (counts per day)
const bySeveritiesFixture = (path: string): DemoRoute =>
  get(path, (_request, fixtures, filter) => entryOf(fixtures, bySeverities(path), filter.severityKey));

// the totals of the rows left after the namespaces / the window: the workloads are an upper bound (a row does not say
// which of its workloads are in the other rows)
function totalsOf(items: VulnerabilityRow[], filter: DemoHomeFilter, recorded: Totals | undefined): Totals {
  const workloads = items.reduce((sum, x) => sum + x.workloads, 0);
  return {
    vulnerabilityIds: new Set(items.map((x) => x.vulnerabilityId)).size,
    activeVulnerabilities: items.length,
    images: new Set(items.flatMap((x) => (x.imageDigests ?? []).flat())).size,
    namespaces: new Set(items.flatMap((x) => x.namespaceNames ?? []).filter((x) => filter.inNamespace(x))).size,
    workloads: Math.min(workloads, recorded?.workloads ?? workloads),
  };
}

// a list of rows: the asked severities (from the rows of each severity), namespaces and window, in the server's order;
// the totals as recorded for the severities when nothing else was left out
function rowsList(path: string, order: (a: VulnerabilityRow, b: VulnerabilityRow) => number, dateKey?: RowDateKey) {
  const name = fixtureNameOf(path);
  return get(path, (_request, fixtures, filter) =>
    combineLatest([
      fixtures.load<ItemsDto<VulnerabilityRow>>(name),
      fixtures.entry<{ totals: Totals }>(`${name}_totals_by-severities`, filter.severityKey),
    ]).pipe(
      map(([dto, recorded]) => {
        const ofSeverities = dto.items.filter((x) => filter.hasSeverity(x.severityId));
        const items = ofSeverities
          .filter((x) => filter.inNamespaces(x.namespaceNames) && (!dateKey || filter.isSince(x[dateKey])))
          .sort(order);
        const totals =
          items.length === ofSeverities.length && recorded
            ? recorded.totals
            : totalsOf(items, filter, recorded?.totals);
        return { ...dto, ...(dateKey ? { since: filter.since } : {}), totals, items: filter.take(items) };
      }),
    ),
  );
}

// the denormalized rows (the "all rows" table): severities, namespaces, window where they apply
function rowsDenormalized(path: string, dateKey?: RowDateKey, withSeverities = true): DemoRoute {
  const name = fixtureNameOf(path);
  return get(path, (_request, fixtures, filter) =>
    fixtures.load<ItemsDto<VulnerabilityRow>>(name).pipe(
      map((dto) => ({
        ...dto,
        since: filter.since,
        items: dto.items.filter(
          (x) =>
            (!withSeverities || filter.hasSeverity(x.severityId)) &&
            filter.inNamespaces(x.namespaceNames) &&
            (!dateKey || filter.isSince(x[dateKey])),
        ),
      })),
    ),
  );
}

// known exploited: all of them, the ones that became known exploited in the window first
interface KnownExploitedItem {
  vulnerabilityId: string;
  severityId: number;
  images: number;
  kevDateAdded?: string | null;
  euvdExploitedSince?: string | null;
  isNewSince: boolean;
}

// the earliest of the KEV and EUVD dates (ActiveVulnerability.KnownExploitedSince)
function exploitedSinceOf(item: { kevDateAdded?: string | null; euvdExploitedSince?: string | null }) {
  const dates = [item.kevDateAdded, item.euvdExploitedSince].filter((x): x is string => !!x);
  return dates.sort((a, b) => Date.parse(a) - Date.parse(b))[0];
}

const knownExploitedList = get('api/home/known-exploited', (_request, fixtures, filter) =>
  fixtures.load<ItemsDto<KnownExploitedItem>>('home_known-exploited').pipe(
    map((dto) => {
      const items = dto.items
        .map((x) => ({ ...x, isNewSince: filter.isSince(exploitedSinceOf(x)) }))
        .sort(
          (a, b) =>
            Number(b.isNewSince) - Number(a.isNewSince) ||
            b.images - a.images ||
            a.severityId - b.severityId ||
            ordinal(a.vulnerabilityId, b.vulnerabilityId),
        );
      return {
        ...dto,
        since: filter.since,
        newSinceCount: items.filter((x) => x.isNewSince).length,
        items: filter.take(items),
      };
    }),
  ),
);

// the heatmaps' normalized answers: entries (or images) of the asked namespaces, their pairs of the asked severities
interface NormalizedDto {
  namespaceNames: string[];
  pairs: { severityId: number }[];
}

interface NormalizedEntry {
  namespaceIndexes: number[];
  pairs: { pairIndex: number }[];
}

function filterNormalized<T extends NormalizedEntry>(entries: T[], dto: NormalizedDto, filter: DemoHomeFilter): T[] {
  return entries
    .filter((x) => filter.inNamespaces(x.namespaceIndexes.map((i) => dto.namespaceNames[i])))
    .map((x) => ({
      ...x,
      // only the asked namespaces, as the server writes them
      namespaceIndexes: x.namespaceIndexes.filter((i) => filter.inNamespace(dto.namespaceNames[i])),
      pairs: x.pairs.filter((p) => filter.hasSeverity(dto.pairs[p.pairIndex]?.severityId)),
    }))
    .filter((x, i) => x.pairs.length > 0 || entries[i]?.pairs.length === 0);
}

const newImagesNormalized = get('api/home/new-images/normalized', (_request, fixtures, filter) =>
  fixtures
    .load<NormalizedDto & { images: NormalizedEntry[] }>('home_new-images_normalized')
    .pipe(map((dto) => ({ ...dto, images: filterNormalized(dto.images, dto, filter) }))),
);

// "running images only" (the default) or every image
const historyDriftSuffix = (request: DemoRequest): string =>
  request.query.get('activeImagesOnly') === 'false' ? '_all-images' : '';

interface DriftDay {
  day: string;
  added: number;
  addedBySeverity: Record<string, number>;
  addedKnownExploited: number;
}

interface DriftEntry extends NormalizedEntry {
  imageIndex: number;
  addedAt: string;
}

// the recorded drift rows (all the kept namespaces), with what the sanitizer adds for the namespaces filter
interface DriftRows extends NormalizedDto {
  pairs: { severityId: number; isKnownExploited: boolean }[];
  entries: DriftEntry[];
  demoScope: { imageRunningIn: string[][]; pairActiveIn: string[][] };
}

// the rows of the asked severities and namespaces, as the server picks them (HomeTimelineService.CollectHistoryDrift):
// an image running in the namespaces counts, a stale one by the namespaces of its history; a pair counts when its
// vulnerability is still active in them; an entry left without pairs is not there
function driftEntries(rows: DriftRows, filter: DemoHomeFilter): DriftEntry[] {
  const { imageRunningIn, pairActiveIn } = rows.demoScope;
  return rows.entries
    .filter(
      (x) =>
        !filter.namespaces ||
        imageRunningIn[x.imageIndex].some((ns) => filter.inNamespace(ns)) ||
        x.namespaceIndexes.some((i) => filter.inNamespace(rows.namespaceNames[i])),
    )
    .map((x) => ({
      ...x,
      namespaceIndexes: x.namespaceIndexes.filter((i) => filter.inNamespace(rows.namespaceNames[i])),
      pairs: x.pairs.filter(
        (p) =>
          filter.hasSeverity(rows.pairs[p.pairIndex]?.severityId) &&
          (!filter.namespaces || pairActiveIn[p.pairIndex].some((ns) => filter.inNamespace(ns))),
      ),
    }))
    .filter((x) => x.pairs.length > 0);
}

const SEVERITY_KEYS = ['critical', 'high', 'medium', 'low', 'unknown'];

// the days (HomeTimelineService.GetHistoryDrift): the distinct (vulnerability, severity) pairs added on each day to any
// image of the asked namespaces, counted from the rows (as recorded, they match the server's days for every choice of
// severities); the recorded answer gives the days. An entry the date shift moved past the last day counts on it
const historyDrift = get('api/home/history-drift', (request, fixtures, filter) =>
  combineLatest([
    entryOf<{ days?: DriftDay[] }>(
      fixtures,
      `home_history-drift${historyDriftSuffix(request)}_by-severities`,
      filter.severityKey,
    ),
    fixtures.load<DriftRows>(`home_history-drift_normalized${historyDriftSuffix(request)}`),
  ]).pipe(
    map(([dto, rows]) => {
      if (!dto.days?.length) return dto;
      const pairsOfDay = new Map(dto.days.map((x) => [x.day, new Set<number>()]));
      const lastDay = dto.days[dto.days.length - 1].day;
      for (const entry of driftEntries(rows, filter)) {
        const day = entry.addedAt.slice(0, 10);
        const pairs = pairsOfDay.get(day > lastDay ? lastDay : day);
        entry.pairs.forEach((p) => pairs?.add(p.pairIndex));
      }
      return {
        ...dto,
        days: dto.days.map((x) => {
          const pairs = [...(pairsOfDay.get(x.day) ?? [])].map((i) => rows.pairs[i]);
          return {
            ...x,
            added: pairs.length,
            addedBySeverity: Object.fromEntries(
              SEVERITY_KEYS.map((key, severityId) => [key, pairs.filter((p) => p.severityId === severityId).length]),
            ),
            addedKnownExploited: pairs.filter((p) => p.isKnownExploited).length,
          };
        }),
      };
    }),
  ),
);

const historyDriftNormalized = get('api/home/history-drift/normalized', (request, fixtures, filter) =>
  fixtures.load<DriftRows>(`home_history-drift_normalized${historyDriftSuffix(request)}`).pipe(
    // the demo's own scope data stays out of the answer
    map(({ demoScope, ...dto }) => ({ ...dto, entries: driftEntries({ ...dto, demoScope }, filter) })),
  ),
);

// exposed secrets: the images of the asked namespaces, their totals
interface SecretImage extends NamespacedItem {
  secretCount: number;
}

const exposedSecrets = get('api/home/exposed-secrets', (_request, fixtures, filter) =>
  fixtures.load<ItemsDto<SecretImage>>('home_exposed-secrets').pipe(
    map((dto) => {
      const items = dto.items.filter((x) => filter.inNamespaces(x.namespaceNames));
      return {
        ...dto,
        totalImages: items.length,
        totalSecrets: items.reduce((sum, x) => sum + x.secretCount, 0),
        items: filter.take(items),
      };
    }),
  ),
);

// ---------------------------------------------------------------------------------------------------------------------
// searches (HomeSearchService): the whole result set, matched and ordered with the server's rules; the namespaces do
// not narrow it (an item does not say where it is)

interface SearchDto<T> extends ItemsDto<T> {
  query: string;
  note: string | null;
  totalMatches: number;
}

function searchRoute<T>(
  path: string,
  minLength: number,
  matches: (item: T, query: string) => boolean,
  order: (query: string) => (a: T, b: T) => number,
): DemoRoute {
  const name = fixtureNameOf(path);
  return get(path, (request, fixtures, filter) =>
    fixtures.load<SearchDto<T>>(name).pipe(
      map((dto) => {
        const query = (request.query.get('query') ?? '').trim();
        if (query.length < minLength) {
          return { ...dto, query, note: `Type at least ${minLength} characters.`, totalMatches: 0, items: [] };
        }
        const items = dto.items.filter((x) => matches(x, query)).sort(order(query));
        return { ...dto, query, totalMatches: items.length, items: filter.take(items) };
      }),
    ),
  );
}

const sameText = (a: string, b: string): boolean => a.toLowerCase() === b.toLowerCase();

interface VulnerabilitySearchItem {
  vulnerabilityId: string;
  severityId: number;
  images: number;
}

const vulnerabilitySearch = searchRoute<VulnerabilitySearchItem>(
  'api/home/where-is/vulnerability',
  4,
  (x, query) => x.vulnerabilityId.toLowerCase().startsWith(query.toLowerCase()),
  (query) => (a, b) =>
    Number(sameText(b.vulnerabilityId, query)) - Number(sameText(a.vulnerabilityId, query)) ||
    b.images - a.images ||
    a.severityId - b.severityId ||
    ordinal(a.vulnerabilityId, b.vulnerabilityId),
);

interface PackageSearchItem {
  packageKey: string;
  version: string;
  name: string;
  images: number;
}

// "pkg:..." = a purl prefix (on the package key and, after an "@", the version); anything else = part of the name
function packageMatches(item: PackageSearchItem, query: string): boolean {
  const lower = query.toLowerCase();
  if (!lower.startsWith('pkg:')) return item.name.toLowerCase().includes(lower);
  const at = lower.indexOf('@');
  const keyPrefix = at < 0 ? lower : lower.slice(0, at);
  const versionPrefix = at < 0 ? '' : lower.slice(at + 1);
  return item.packageKey.toLowerCase().startsWith(keyPrefix) && item.version.toLowerCase().startsWith(versionPrefix);
}

const packageSearch = searchRoute<PackageSearchItem>(
  'api/home/where-is/package',
  3,
  packageMatches,
  (query) => (a, b) =>
    Number(sameText(b.name, query)) - Number(sameText(a.name, query)) ||
    b.images - a.images ||
    ordinal(a.packageKey, b.packageKey) ||
    ordinal(a.version, b.version),
);

interface LicenseSearchItem {
  license: string;
  images: number;
}

const licenseSearch = searchRoute<LicenseSearchItem>(
  'api/home/where-is/license',
  2,
  (x, query) => x.license.toLowerCase().includes(query.toLowerCase()),
  (query) => (a, b) =>
    Number(sameText(b.license, query)) - Number(sameText(a.license, query)) ||
    b.images - a.images ||
    ordinal(a.license, b.license),
);

interface CheckSearchItem {
  checkId: string;
  title: string;
  severityId: number;
  resources: number;
}

// KSV014, KSV-0014, AVD-KSV-0014 -> KSV14 (HomeSearchService.NormalizeCheckId)
function normalizeCheckId(checkId: string): string {
  let value = checkId.trim().toUpperCase();
  if (value.startsWith('AVD-')) value = value.slice(4);
  value = value.replaceAll('-', '');
  const match = /^([A-Z]+)([0-9]+)$/.exec(value);
  return match ? `${match[1]}${Number(match[2])}` : value;
}

const checkSearch = searchRoute<CheckSearchItem>(
  'api/home/where-is/check',
  3,
  (x, query) =>
    normalizeCheckId(x.checkId) === normalizeCheckId(query) ||
    x.checkId.toLowerCase().includes(query.toLowerCase()) ||
    x.title.toLowerCase().includes(query.toLowerCase()),
  (query) => {
    const normalized = normalizeCheckId(query);
    const isIdMatch = (x: CheckSearchItem): number => Number(normalizeCheckId(x.checkId) === normalized);
    return (a, b) =>
      isIdMatch(b) - isIdMatch(a) ||
      a.severityId - b.severityId ||
      b.resources - a.resources ||
      ordinal(a.checkId, b.checkId);
  },
);

// ---------------------------------------------------------------------------------------------------------------------
// details: one recorded answer per key, then what the widget asks of it where the answer carries it

interface Detail<T> {
  item: T | null;
}

interface PackagesItem {
  packages: (VulnerabilityRow & { severityId: number })[];
}

function detailRoute<T>(
  path: string,
  keyOf: (request: DemoRequest) => string,
  shape?: (dto: Detail<T>, filter: DemoHomeFilter) => unknown,
): DemoRoute {
  const name = fixtureNameOf(path);
  return get(path, (request, fixtures, filter) =>
    entryOf<Detail<T>>(fixtures, name, keyOf(request)).pipe(map((dto) => (shape ? shape(dto, filter) : dto))),
  );
}

const param = (request: DemoRequest, key: string): string => request.query.get(key) ?? '';
const byVulnerabilityId = (request: DemoRequest): string => param(request, 'vulnerabilityId');
const byCheck = (request: DemoRequest): string => homeKey(param(request, 'family'), param(request, 'checkId'));

// the packages of the asked severities (and, for the "new" ones, of the window); none left, no item
function packagesOf(dateKey?: RowDateKey) {
  return (dto: Detail<PackagesItem>, filter: DemoHomeFilter) => {
    if (!dto.item) return { ...dto, ...(dateKey ? { since: filter.since } : {}) };
    const packages = dto.item.packages.filter(
      (x) => filter.hasSeverity(x.severityId) && (!dateKey || filter.isSince(x[dateKey])),
    );
    return {
      ...dto,
      ...(dateKey ? { since: filter.since } : {}),
      item: packages.length > 0 ? { ...dto.item, packages } : null,
    };
  };
}

// the assessed resources of a check in the asked namespaces (the cluster-scoped ones always)
interface CheckDetailItem {
  rows: { namespaceName: string | null }[];
  byNamespace?: { namespaceName: string }[];
}

function checkRowsOf(dto: Detail<CheckDetailItem>, filter: DemoHomeFilter) {
  if (!dto.item) return dto;
  const rows = dto.item.rows.filter((x) => x.namespaceName === null || filter.inNamespace(x.namespaceName));
  const byNamespace = dto.item.byNamespace?.filter((x) => filter.inNamespace(x.namespaceName));
  return {
    ...dto,
    item: { ...dto.item, rows, resources: rows.length, ...(byNamespace ? { byNamespace } : {}) },
  };
}

const worstControls = get('api/home/compliance/worst-controls', (request, fixtures, filter) =>
  entryOf<ItemsDto<unknown>>(fixtures, 'home_compliance_worst-controls', param(request, 'reportUid')).pipe(
    map((dto) => ({ ...dto, items: filter.take(dto.items) })),
  ),
);

// ---------------------------------------------------------------------------------------------------------------------

interface BaseOsItem extends NamespacedItem {
  images: number;
  namespaces: number;
  imageDetails: { imageDigest: string }[];
}

interface BaseOsImage {
  namespaceName: string;
  imageDigest: string;
}

// the base OS cycles (HomeService.GetBaseOs): every cycle running in the asked namespaces, in the recorded order; the
// limit cuts each cycle's images and namespaces, not the cycles. Its images in the asked namespaces from the running
// images list; the workload counts stay as recorded
const baseOsList = get('api/home/base-os', (_request, fixtures, filter) =>
  combineLatest([
    fixtures.load<ItemsDto<BaseOsItem>>('home_base-os'),
    fixtures.load<ItemsDto<BaseOsImage>>('home_base-os_images'),
  ]).pipe(
    map(([dto, running]) => {
      const inScope = new Set(
        running.items.filter((x) => filter.inNamespace(x.namespaceName)).map((x) => x.imageDigest),
      );
      const items = dto.items
        .filter((x) => filter.inNamespaces(x.namespaceNames))
        .map((x) => {
          const imageDetails = x.imageDetails.filter((image) => inScope.has(image.imageDigest));
          const namespaceNames = (x.namespaceNames ?? []).filter((ns) => filter.inNamespace(ns));
          return {
            ...x,
            images: filter.namespaces ? imageDetails.length : x.images,
            namespaces: namespaceNames.length,
            imageDetails: filter.take(imageDetails),
            namespaceNames: filter.take(namespaceNames),
          };
        })
        .filter((x) => x.images > 0);
      return { ...dto, items };
    }),
  ),
);

export const homeRoutes: DemoRoute[] = [
  fixtureRoute('api/home/namespaces'),
  fixtureRoute('api/home/compliance'),
  fixtureRoute('api/home/data-health'),
  fixtureRoute('api/home/base-os/images'),
  fixtureRoute('api/home/known-exploited/summary'),
  worstControls,

  baseOsList,
  namespacedList('api/home/tag-drift', false),
  exposedSecrets,

  bySeveritiesList('api/home/failing-checks'),
  bySeveritiesList<NamespacedItem>('api/home/image-updates', (items, filter) =>
    items.filter((x) => filter.inNamespaces(x.namespaceNames)),
  ),
  bySeveritiesList<NamespacedItem>('api/home/oldest-images', (items, filter) =>
    items.filter((x) => filter.inNamespaces(x.namespaceNames)),
  ),
  bySeveritiesList('api/home/package-hotspots'),
  bySeveritiesList<{ epssPercentile: number }>('api/home/reach-epss', (items, _filter, request) => {
    const minEpss = Number(request.query.get('minEpss') ?? 0) || 0;
    return items.filter((x) => x.epssPercentile >= minEpss);
  }),
  bySeveritiesFixture('api/home/new-vulnerabilities/summary'),
  bySeveritiesFixture('api/home/new-fixes/summary'),
  bySeveritiesFixture('api/home/new-images'),
  newImagesNormalized,
  historyDrift,
  historyDriftNormalized,

  rowsList('api/home/fix-waiting', byWaiting),
  rowsList('api/home/new-vulnerabilities', byReach, 'firstSeenAt'),
  rowsList('api/home/new-fixes', byReach, 'fixAppearedAt'),
  rowsDenormalized('api/home/new-vulnerabilities/denormalized', 'firstSeenAt'),
  rowsDenormalized('api/home/new-fixes/denormalized', 'fixAppearedAt'),
  rowsDenormalized('api/home/known-exploited/denormalized', undefined, false),
  knownExploitedList,

  vulnerabilitySearch,
  packageSearch,
  licenseSearch,
  checkSearch,

  detailRoute('api/home/fix-waiting/detailed', byVulnerabilityId, packagesOf()),
  detailRoute('api/home/new-vulnerabilities/detailed', byVulnerabilityId, packagesOf('firstSeenAt')),
  detailRoute('api/home/new-fixes/detailed', byVulnerabilityId, packagesOf('fixAppearedAt')),
  detailRoute<{ exploitedSince?: string | null }>(
    'api/home/known-exploited/detailed',
    byVulnerabilityId,
    (dto, filter) => ({
      ...dto,
      since: filter.since,
      item: dto.item ? { ...dto.item, isNewSince: filter.isSince(dto.item.exploitedSince) } : null,
    }),
  ),
  detailRoute('api/home/failing-checks/detailed', byCheck, checkRowsOf),
  detailRoute('api/home/where-is/check/detailed', byCheck, checkRowsOf),
  detailRoute('api/home/where-is/vulnerability/detailed', byVulnerabilityId),
  detailRoute('api/home/where-is/package/detailed', (request) =>
    homeKey(param(request, 'packageKey'), param(request, 'version')),
  ),
  detailRoute('api/home/where-is/license/detailed', (request) => param(request, 'license')),
];
