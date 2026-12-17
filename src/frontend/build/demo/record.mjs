// npm run demo:record
// records the backend's answers (it must be running: BACKEND_URL) into RAW_DIR, as they are; sanitize.mjs turns them
// into the demo fixtures. The raw files hold the cluster's real names: they stay in the git-ignored tmp folder.
import fs from 'node:fs';
import path from 'node:path';

import {
  BACKEND_URL,
  HISTORY_NAMESPACE_CHOICES_MAX,
  HOME_SKIPPED_NAMESPACES,
  RAW_DIR,
  digestFileName,
  fixtureNameOf,
  homeKey,
  isKeptNamespaceName,
  loadPrivateConfig,
  namespacesKey,
} from './demo-config.mjs';

const { droppedNamespaces } = loadPrivateConfig();

async function get(apiPath, query = {}) {
  const url = new URL(apiPath, BACKEND_URL);
  for (const [key, value] of Object.entries(query)) {
    for (const item of [value].flat()) url.searchParams.append(key, item);
  }
  const response = await fetch(url);
  if (!response.ok) throw new Error(`GET ${url} -> ${response.status}`);
  return response.text();
}

// an answer, or null when the server has none (404; 400 for an id it does not take, e.g. a DLA for the CVE details)
async function getOrNull(apiPath, query = {}) {
  const url = new URL(apiPath, BACKEND_URL);
  for (const [key, value] of Object.entries(query)) {
    for (const item of [value].flat()) url.searchParams.append(key, item);
  }
  const response = await fetch(url);
  if (response.status === 404 || response.status === 400) return null;
  if (!response.ok) throw new Error(`GET ${url} -> ${response.status}`);
  return JSON.parse(await response.text());
}

async function post(apiPath, body) {
  const response = await fetch(new URL(apiPath, BACKEND_URL), {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`POST ${apiPath} -> ${response.status}`);
  return JSON.parse(await response.text());
}

// a map written as it is (key -> answer)
function writeMap(name, map) {
  logSize(write(name, JSON.stringify(map)), `${name} (${Object.keys(map).length})`);
}

function write(name, text) {
  const file = path.join(RAW_DIR, `${name}.json`);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, text);
  return text.length;
}

const logSize = (size, name) => console.log(`${String(Math.round(size / 1024)).padStart(8)} KB  ${name}`);

async function record(apiPath, query, name = fixtureNameOf(apiPath)) {
  const text = await get(apiPath, query);
  logSize(write(name, text), name);
  return JSON.parse(text);
}

// one answer per key (a detail endpoint asked for every item of a list), as a map: key -> answer
async function recordMap(apiPath, entries, name = fixtureNameOf(apiPath)) {
  const map = {};
  for (const [key, query] of entries) map[key] = JSON.parse(await get(apiPath, query));
  logSize(write(name, JSON.stringify(map)), `${name} (${entries.length})`);
  return map;
}

fs.rmSync(RAW_DIR, { recursive: true, force: true });
fs.mkdirSync(RAW_DIR, { recursive: true });

// the namespaces kept: the server then leaves the dropped ones out of what it groups and counts
const activeNamespaces = JSON.parse(await get('api/vulnerability-reports/active-namespaces'));
const keptNamespaces = activeNamespaces.filter((x) => isKeptNamespaceName(x, droppedNamespaces));
const inKept = { namespaceNames: keptNamespaces };

// core
for (const apiPath of [
  'api/auth/me',
  'api/backend-settings',
  'api/app-versions',
  'api/app-versions/latest',
  'api/app-versions/current-version',
  'api/kubernetes-contexts',
  'api/watcher-status',
  'api/alerts',
  'api/severities',
]) {
  await record(apiPath);
}

// cluster reports
for (const apiPath of [
  'api/cluster-compliance-reports',
  'api/cluster-compliance-reports/denormalized',
  'api/cluster-config-audit-reports',
  'api/cluster-config-audit-reports/denormalized',
  'api/cluster-infra-assessment-reports',
  'api/cluster-infra-assessment-reports/denormalized',
  'api/cluster-rbac-assessment-reports',
  'api/cluster-rbac-assessment-reports/denormalized',
  'api/cluster-sbom-reports',
  'api/cluster-sbom-reports/minimal',
  'api/cluster-vulnerability-reports',
  'api/cluster-vulnerability-reports/denormalized',
]) {
  await record(apiPath);
}

// namespaced reports: the lists the pages filter are recorded for the kept namespaces; the rest whole (the sanitizer
// drops the other namespaces)
for (const kind of ['config-audit-reports', 'infra-assessment-reports', 'rbac-assessment-reports']) {
  await record(`api/${kind}`, inKept);
  await record(`api/${kind}/denormalized`);
  await record(`api/${kind}/active-namespaces`);
}
for (const kind of ['exposed-secret-reports', 'vulnerability-reports']) {
  await record(`api/${kind}/grouped-by-image`, inKept);
  await record(`api/${kind}/grouped-by-image/minimal`);
  await record(`api/${kind}/denormalized`);
  await record(`api/${kind}/active-namespaces`);
}

// SBOMs: the list, then each image of the kept namespaces (the sanitizer keeps a few per repository)
await record('api/sbom-reports/grouped-by-image/minimal');
await record('api/sbom-reports/active-namespaces');
const sbomImages = JSON.parse(
  fs.readFileSync(path.join(RAW_DIR, 'sbom-reports_grouped-by-image_minimal.json'), 'utf8'),
);
let sbomCount = 0;
let sbomBytes = 0;
for (const image of sbomImages.filter((x) => x.namespaceNames.some((ns) => keptNamespaces.includes(ns)))) {
  const text = await get(`api/sbom-reports/grouped-by-image/${encodeURIComponent(image.digest)}`);
  sbomBytes += write(`sbom-reports_grouped-by-image/${digestFileName(image.digest)}`, text);
  sbomCount++;
}
console.log(
  `${String(Math.round(sbomBytes / 1024)).padStart(8)} KB  sbom-reports_grouped-by-image/* (${sbomCount} images)`,
);

// ---------------------------------------------------------------------------------------------------------------------
// home: everything for the kept namespaces and the whole window (the demo filters namespaces and the window where the
// items carry them). The severities: the lists whose items are rows (one severity each) once per severity, which the
// demo merges in the server's order (the first 500 of any choice are among the first 500 of each severity); the lists
// whose counts depend on the severities once per choice of them (31), as maps: '0,1' -> answer

const HOME_LIMIT = 500; // the server's maximum
const homeNamespaces = keptNamespaces.filter((x) => !HOME_SKIPPED_NAMESPACES.includes(x));
const inKeptNs = { namespaces: homeNamespaces };
const sinceAll = { since: '2000-01-01T00:00:00Z' };
const max = { limit: HOME_LIMIT };
const distinct = (items) => [...new Set(items)];
const SEVERITY_IDS = [0, 1, 2, 3, 4];
// every non-empty choice of severities, as the home filter sends it (ascending)
const SEVERITY_SETS = [...Array(2 ** SEVERITY_IDS.length).keys()]
  .slice(1)
  .map((mask) => SEVERITY_IDS.filter((_, i) => mask & (1 << i)));
const allSeverities = { ...inKeptNs, severities: SEVERITY_IDS };

const recordPerSeveritySet = (apiPath, query, name = fixtureNameOf(apiPath)) =>
  recordMap(
    apiPath,
    SEVERITY_SETS.map((ids) => [ids.join(','), { ...query, severities: ids }]),
    `${name}_by-severities`,
  );

// the rows of each severity, together (each cut at the server's maximum: said, as the first 500 of a choice of
// severities that holds it may then miss some)
async function recordPerSeverity(apiPath, query) {
  let first;
  const items = [];
  for (const id of SEVERITY_IDS) {
    const answer = JSON.parse(await get(apiPath, { ...query, severities: [id] }));
    first ??= answer;
    items.push(...answer.items);
    if (answer.totals && answer.totals.activeVulnerabilities > answer.items.length) {
      console.log(
        `    note: ${apiPath} severity ${id}: ${answer.items.length} of ${answer.totals.activeVulnerabilities}`,
      );
    }
  }
  const name = fixtureNameOf(apiPath);
  logSize(write(name, JSON.stringify({ ...first, items })), `${name} (${items.length})`);
  return { items };
}

await record('api/home/namespaces');
const compliance = await record('api/home/compliance');
await record('api/home/data-health');
await record('api/home/base-os/images');
await record('api/home/base-os', { ...inKeptNs, ...max });
await record('api/home/exposed-secrets', { namespaces: keptNamespaces, ...max });
await record('api/home/tag-drift', inKeptNs);

const failingChecks = await record('api/home/failing-checks', { ...allSeverities, ...max });
for (const kind of ['failing-checks', 'image-updates', 'oldest-images', 'package-hotspots', 'reach-epss']) {
  await recordPerSeveritySet(`api/home/${kind}`, { ...inKeptNs, ...max });
}
const fixWaiting = await recordPerSeverity('api/home/fix-waiting', { ...inKeptNs, ...max });
await recordPerSeveritySet('api/home/fix-waiting', { ...inKeptNs, limit: 1 }, 'home_fix-waiting_totals');
const newLists = {};
for (const kind of ['new-vulnerabilities', 'new-fixes']) {
  newLists[kind] = await recordPerSeverity(`api/home/${kind}`, { ...inKeptNs, ...sinceAll, ...max });
  await recordPerSeveritySet(`api/home/${kind}`, { ...inKeptNs, ...sinceAll, limit: 1 }, `home_${kind}_totals`);
  await record(`api/home/${kind}/denormalized`, { ...allSeverities, ...sinceAll });
  await recordPerSeveritySet(`api/home/${kind}/summary`, inKeptNs);
}
const knownExploited = await record('api/home/known-exploited', { ...inKeptNs, ...sinceAll, ...max });
await record('api/home/known-exploited/denormalized', { ...inKeptNs, ...sinceAll });
await record('api/home/known-exploited/summary', inKeptNs);
await recordPerSeveritySet('api/home/new-images', inKeptNs);
await record('api/home/new-images/normalized', allSeverities);
// the heatmap's "running images only" switch: both answers
for (const activeImagesOnly of [true, false]) {
  const suffix = activeImagesOnly ? '' : '_all-images';
  await recordPerSeveritySet(
    'api/home/history-drift',
    { ...inKeptNs, activeImagesOnly },
    `home_history-drift${suffix}`,
  );
  await record(
    'api/home/history-drift/normalized',
    { ...allSeverities, activeImagesOnly },
    `home_history-drift_normalized${suffix}`,
  );
}

// the details
await recordMap(
  'api/home/compliance/worst-controls',
  compliance.items.map((x) => [x.uid, { reportUid: x.uid, limit: HOME_LIMIT }]),
);
await recordMap(
  'api/home/failing-checks/detailed',
  failingChecks.items.map((x) => [homeKey(x.family, x.checkId), { family: x.family, checkId: x.checkId, ...inKeptNs }]),
);
const byId = (list, query) =>
  distinct(list.items.map((x) => x.vulnerabilityId)).map((id) => [id, { vulnerabilityId: id, ...query }]);
await recordMap('api/home/fix-waiting/detailed', byId(fixWaiting, allSeverities));
for (const kind of ['new-vulnerabilities', 'new-fixes']) {
  await recordMap(`api/home/${kind}/detailed`, byId(newLists[kind], { ...allSeverities, ...sinceAll }));
}
await recordMap('api/home/known-exploited/detailed', byId(knownExploited, { ...inKeptNs, ...sinceAll }));

// the searches: the queries that together match everything; a query that matches more than one answer holds is split
// by one more character (the prefix searches only; matching ignores the case, '@' starts a package version, a space
// is trimmed). complete: the seeds do not overlap, so their totals add up to the whole set
const SPLIT_CHARS = [...Array(0x7f - 0x21).keys()]
  .map((x) => String.fromCharCode(x + 0x21))
  .filter((x) => !/[A-Z@]/.test(x));

async function searchAll(apiPath, seeds, keyOf, { split = false } = {}) {
  const items = new Map();
  let first;
  let seedTotal = 0;
  const queue = seeds.map((query) => ({ query, isSeed: true }));
  while (queue.length > 0) {
    const { query, isSeed } = queue.shift();
    const answer = JSON.parse(await get(apiPath, { query, ...inKeptNs, ...max }));
    first ??= answer;
    if (isSeed) seedTotal += answer.totalMatches;
    if (answer.totalMatches > answer.items.length) {
      if (!split) throw new Error(`${apiPath}: '${query}' matches ${answer.totalMatches}, more than one answer holds`);
      queue.push(...SPLIT_CHARS.map((x) => ({ query: query + x, isSeed: false })));
      continue;
    }
    for (const item of answer.items) items.set(keyOf(item), item);
  }
  if (split && items.size !== seedTotal) {
    throw new Error(`${apiPath}: ${items.size} found by splitting, the seeds match ${seedTotal}`);
  }
  const name = fixtureNameOf(apiPath);
  const value = { ...first, query: '', totalMatches: items.size, items: [...items.values()] };
  logSize(write(name, JSON.stringify(value)), `${name} (${items.size})`);
  return value.items;
}

const rawOf = (name) => JSON.parse(fs.readFileSync(path.join(RAW_DIR, `${name}.json`), 'utf8'));
const vulnerabilitySeeds = distinct(
  rawOf('vulnerability-reports_denormalized').map((x) => x.vulnerabilityId.slice(0, 4).toUpperCase()),
).filter((x) => x.length === 4);
const checkSeeds = distinct(
  [
    'config-audit',
    'infra-assessment',
    'rbac-assessment',
    'cluster-config-audit',
    'cluster-infra-assessment',
    'cluster-rbac-assessment',
  ]
    .flatMap((kind) => rawOf(`${kind}-reports_denormalized`))
    .map((x) => x.checkId?.slice(0, 3).toLowerCase())
    .filter((x) => x?.length === 3),
);
const sbomDir = path.join(RAW_DIR, 'sbom-reports_grouped-by-image');
const licenseSeeds = distinct(
  fs
    .readdirSync(sbomDir)
    .flatMap((file) => JSON.parse(fs.readFileSync(path.join(sbomDir, file), 'utf8')).details ?? [])
    .flatMap((x) => x.licenses ?? [])
    .map((x) => x.slice(0, 2).toLowerCase())
    .filter((x) => x.trim().length === 2),
);

const vulnerabilities = await searchAll(
  'api/home/where-is/vulnerability',
  vulnerabilitySeeds,
  (x) => x.vulnerabilityId,
  {
    split: true,
  },
);
const packages = await searchAll('api/home/where-is/package', ['pkg:'], (x) => homeKey(x.packageKey, x.version), {
  split: true,
});
const licenses = await searchAll('api/home/where-is/license', licenseSeeds, (x) => x.license);
const checks = await searchAll('api/home/where-is/check', checkSeeds, (x) => homeKey(x.family, x.checkId));

await recordMap(
  'api/home/where-is/vulnerability/detailed',
  vulnerabilities.map((x) => [x.vulnerabilityId, { vulnerabilityId: x.vulnerabilityId, ...inKeptNs }]),
);
await recordMap(
  'api/home/where-is/package/detailed',
  packages.map((x) => [
    homeKey(x.packageKey, x.version),
    { packageKey: x.packageKey, version: x.version, ...inKeptNs },
  ]),
);
await recordMap(
  'api/home/where-is/license/detailed',
  licenses.map((x) => [x.license, { license: x.license, ...inKeptNs }]),
);
await recordMap(
  'api/home/where-is/check/detailed',
  checks.map((x) => [homeKey(x.family, x.checkId), { family: x.family, checkId: x.checkId, ...inKeptNs }]),
);

// ---------------------------------------------------------------------------------------------------------------------
// the rest of the pages: vulnerability history (with its snapshots), image updates (with their tag builds), the image
// overview of every image, the CVE details and enrichment of every vulnerability id

const history = await record('api/vulnerability-reports-history', inKept);
await record('api/vulnerability-reports-history/denormalized');
// the list for each choice of namespaces short of all of them (all of them: the list above)
const historyByNamespaces = {};
if (keptNamespaces.length <= HISTORY_NAMESPACE_CHOICES_MAX) {
  for (let mask = 1; mask < (1 << keptNamespaces.length) - 1; mask++) {
    const namespaces = keptNamespaces.filter((_, i) => mask & (1 << i));
    historyByNamespaces[namespacesKey(namespaces)] = JSON.parse(
      await get('api/vulnerability-reports-history', { namespaceNames: namespaces }),
    );
  }
}
write('vulnerability-reports-history_by-namespaces', JSON.stringify(historyByNamespaces));
const historyDigests = distinct(history.map((x) => x.digest));
const snapshots = {};
for (const digest of historyDigests)
  snapshots[digest] = await post('api/vulnerability-reports-history/snapshots', [digest]);
writeMap('vulnerability-reports-history_snapshots', snapshots);

const imageUpdates = await record('api/image-updates');
const tagBuilds = [];
for (const { registry, repository, tag } of imageUpdates.filter((x) => x.tag)) {
  tagBuilds.push({
    registry,
    repository,
    tag,
    value: await getOrNull('api/image-updates/tag-builds', { registry, repository, tag }),
  });
}
logSize(write('image-updates_tag-builds', JSON.stringify(tagBuilds)), `image-updates_tag-builds (${tagBuilds.length})`);

const imageDigests = distinct([
  ...rawOf('vulnerability-reports_grouped-by-image').map((x) => x.digest),
  ...rawOf('exposed-secret-reports_grouped-by-image').map((x) => x.digest),
  ...sbomImages.filter((x) => x.namespaceNames.some((ns) => keptNamespaces.includes(ns))).map((x) => x.digest),
  ...historyDigests,
]);
const overviews = {};
for (const digest of imageDigests) overviews[digest] = await getOrNull('api/image-overview/digest', { digest });
writeMap('image-overview_digest', overviews);

const vulnerabilityIds = distinct([
  ...rawOf('vulnerability-reports_grouped-by-image').flatMap((x) => x.details.map((d) => d.vulnerabilityId)),
  ...vulnerabilities.map((x) => x.vulnerabilityId),
  ...Object.values(snapshots).flatMap((list) => list.flatMap((x) => x.details.map((d) => d.vulnerabilityId))),
  ...rawOf('cluster-vulnerability-reports_denormalized').map((x) => x.vulnerabilityId),
]).filter(Boolean);
// the ids keep the enrichment, the overviews and the public records to what the demo shows
write('vulnerability-ids', JSON.stringify(vulnerabilityIds));
await record('api/cve-enrichment');

// per id: its overview (what the cluster has), then its public record: CVE details for a CVE, advisory details (OSV.dev)
// for another id; a Debian TEMP- id has none (the server answers 404 without asking). A few requests at a time: the
// public records are asked by the server to CVE.org / OSV.dev, one call per id, and the answers stay in its cache
const isCve = (id) => id.toUpperCase().startsWith('CVE-');
const hasAdvisoryRecord = (id) => !isCve(id) && !id.toUpperCase().startsWith('TEMP-');
// an id the server fails on (e.g. the outside service is down) is left out and counted, not the end of the recording
const PER_ID_CONCURRENCY = 4;
async function recordPerId(apiPath, ids, name) {
  const map = {};
  const failed = [];
  let next = 0;
  const worker = async () => {
    while (next < ids.length) {
      const id = ids[next++];
      try {
        map[id] = await getOrNull(`${apiPath}/${encodeURIComponent(id)}`);
      } catch (error) {
        failed.push(`${id}: ${error.message}`);
      }
    }
  };
  await Promise.all(Array.from({ length: PER_ID_CONCURRENCY }, worker));
  writeMap(name, map);
  if (failed.length) console.warn(`  ${failed.length} failed, left out:\n    ${failed.slice(0, 10).join('\n    ')}`);
}
await recordPerId('api/vulnerability-overview', vulnerabilityIds, 'vulnerability-overview');
await recordPerId('api/cve-details', vulnerabilityIds.filter(isCve), 'cve-details');
await recordPerId('api/advisory-details', vulnerabilityIds.filter(hasAdvisoryRecord), 'advisory-details');

// scan on demand: the scans, and the result of each scanned digest (kept or not by the sanitizer)
const scans = await record('api/scan-on-demand/scans');
const results = {};
for (const digest of distinct(scans.map((x) => x.imageDigest).filter(Boolean))) {
  results[digest] = await getOrNull(`api/scan-on-demand/results/${encodeURIComponent(digest)}`);
}
writeMap('scan-on-demand_results', results);

// last: the demo moves the data so that this moment is "now" (nothing recorded is later); a recording that stopped
// halfway has none, and the sanitizer refuses it
fs.writeFileSync(path.join(RAW_DIR, 'manifest.json'), JSON.stringify({ capturedAt: new Date().toISOString() }));
