// npm run demo:sanitize
// turns the recorded answers (RAW_DIR, see record.mjs) into the demo fixtures (FIXTURES_DIR): drops the left-out
// namespaces, trims the old reports, renames, maps the private registry to the public ones, redacts the secrets, then
// fails if anything identifying is left
import fs from 'node:fs';
import path from 'node:path';

import {
  CLUSTER_CONFIG_AUDIT_KEEP,
  CLUSTER_RBAC_KEEP,
  DEMO_VERSION,
  FIXTURES_DIR,
  HISTORY_SNAPSHOTS_PER_IMAGE,
  HOME_SKIPPED_NAMESPACES,
  MADE_UP_NAMESPACES,
  MAX_DIGESTS_PER_REPOSITORY,
  MAX_REPORTS_PER_WORKLOAD,
  NAMESPACE_KEEP_PREFIXES,
  RANDOM_SEED,
  RAW_DIR,
  REGISTRY_HOST_ALIASES,
  SCAN_ON_DEMAND_KEEP_IMAGES,
  SECRET_KEEP_IMAGES,
  SECRET_PLACEHOLDER,
  SHARD_TARGET_BYTES,
  WORKLOAD_KINDS,
  digestFileName,
  homeKey,
  isKeptNamespaceName,
  loadPrivateConfig,
  shardOf,
} from './demo-config.mjs';

const config = loadPrivateConfig();
const fixtures = new Map(); // fixture name -> value
const shardedMaps = new Set(); // the fixtures (maps: key -> answer) written in parts

// ---------------------------------------------------------------------------------------------------------------------
// io

const readRaw = (name) => JSON.parse(fs.readFileSync(path.join(RAW_DIR, `${name}.json`), 'utf8'));
if (!fs.existsSync(path.join(RAW_DIR, 'manifest.json'))) {
  throw new Error(`${RAW_DIR} has no manifest.json: the recording did not finish, run demo:record again`);
}
const put = (name, value) => fixtures.set(name, value);
const passThrough = (...names) => names.forEach((name) => put(name, readRaw(name)));

// ---------------------------------------------------------------------------------------------------------------------
// what stays

const isKeptNamespace = (ns) => isKeptNamespaceName(ns, config.droppedNamespaces);

const hasDroppedNamePart = (text) => config.droppedNameParts.some((part) => text.includes(part));

// a resource stays when its namespace stays, its name is not dropped and, in the namespaces limited to well-known apps,
// its name is one of them
function isKeptResource(ns, name) {
  if (!isKeptNamespace(ns) || hasDroppedNamePart(name)) return false;
  const prefixes = NAMESPACE_KEEP_PREFIXES[ns];
  return !prefixes || prefixes.some((prefix) => name.startsWith(prefix));
}

// in a namespace that keeps only some apps, an image stays when a kept app runs its repository (any digest of it): the
// repositories by namespace, from the resources of the image reports
// an image name without its tag (SBOMs give it so, the history with the tag)
const repositoryOf = (imageName) => imageName.replace(/:[^:/]+$/, '');
const keptRepositories = new Set(
  ['vulnerability-reports_grouped-by-image', 'exposed-secret-reports_grouped-by-image'].flatMap((name) =>
    readRaw(name).flatMap((image) =>
      (image.resources ?? [])
        .filter((r) => NAMESPACE_KEEP_PREFIXES[r.namespaceName] && isKeptResource(r.namespaceName, r.name))
        .flatMap((r) => (image.imageInfos ?? []).map((info) => `${r.namespaceName}|${repositoryOf(info.nameAndTag)}`)),
    ),
  ),
);
const isKeptImageIn = (ns, imageName) =>
  isKeptNamespace(ns) && (!NAMESPACE_KEEP_PREFIXES[ns] || keptRepositories.has(`${ns}|${repositoryOf(imageName)}`));

const resourceKey = (ns, kind, name) => `${ns}|${kind}|${name}`;

// the workload a report belongs to: an old ReplicaSet / Job carries a generated suffix
function workloadKey(ns, kind, name) {
  if (kind === 'ReplicaSet') return resourceKey(ns, kind, name.replace(/-[a-z0-9]{6,10}$/, ''));
  if (kind === 'Job') return resourceKey(ns, kind, name.replace(/-[a-z0-9]{5,10}$/, ''));
  return resourceKey(ns, kind, name);
}

// a seeded random (mulberry32), so every run picks the same reports
function seededRandom(seed) {
  let state = seed >>> 0;
  return () => {
    state = (state + 0x6d2b79f5) >>> 0;
    let t = state;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const random = seededRandom(RANDOM_SEED);

function shuffled(items) {
  const result = [...items];
  for (let i = result.length - 1; i > 0; i--) {
    const j = Math.floor(random() * (i + 1));
    [result[i], result[j]] = [result[j], result[i]];
  }
  return result;
}

// entries: { id, group, isActive } -> the ids kept: per group every active one, then random others up to max;
// a group with no active entry is dropped
function pickPerGroup(entries, max) {
  const groups = new Map();
  for (const entry of entries) {
    if (!groups.has(entry.group)) groups.set(entry.group, new Map());
    groups.get(entry.group).set(entry.id, entry.isActive);
  }

  const kept = new Set();
  for (const group of [...groups.keys()].sort()) {
    const members = groups.get(group);
    const ids = [...members.keys()].sort();
    const active = ids.filter((id) => members.get(id));
    if (!active.length) continue;
    const others = shuffled(ids.filter((id) => !members.get(id))).slice(0, Math.max(0, max - active.length));
    [...active, ...others].forEach((id) => kept.add(id));
  }
  return kept;
}

// the "active" workloads: the ones with a vulnerability report (recorded for the kept namespaces)
const vulnerabilityImages = readRaw('vulnerability-reports_grouped-by-image');
const activeResources = new Set(
  vulnerabilityImages
    .flatMap((image) => image.resources)
    .filter((r) => isKeptResource(r.namespaceName, r.name))
    .map((r) => resourceKey(r.namespaceName, r.kind, r.name)),
);
const isActive = (ns, kind, name) => activeResources.has(resourceKey(ns, kind, name));

// the occurrences of the reports of a type that stay: the dropped ones out, then the old workload reports trimmed
function keptOccurrences(occurrences) {
  const candidates = occurrences.filter((o) => isKeptResource(o.ns, o.name));
  const workloads = candidates.filter((o) => WORKLOAD_KINDS.includes(o.kind));
  const kept = pickPerGroup(
    workloads.map((o) => ({
      id: resourceKey(o.ns, o.kind, o.name),
      group: workloadKey(o.ns, o.kind, o.name),
      isActive: isActive(o.ns, o.kind, o.name),
    })),
    MAX_REPORTS_PER_WORKLOAD,
  );
  candidates
    .filter((o) => !WORKLOAD_KINDS.includes(o.kind))
    .forEach((o) => kept.add(resourceKey(o.ns, o.kind, o.name)));
  return kept;
}

const distinctSorted = (items) => [...new Set(items)].sort();

// ---------------------------------------------------------------------------------------------------------------------
// image reports (grouped by image: one per digest, with its occurrences = resources + imageInfos, side by side)

// keeps the occurrences in kept; an image left with none is dropped
function trimImageOccurrences(images, kept) {
  return images
    .map((image) => {
      const indexes = image.resources
        .map((r, i) => (kept.has(resourceKey(r.namespaceName, r.kind, r.name)) ? i : -1))
        .filter((i) => i >= 0);
      if (!indexes.length) return undefined;

      const resources = indexes.map((i) => image.resources[i]);
      // side by side in the vulnerability / secret reports; the SBOMs send the distinct ones (kept as they are)
      const isParallel = image.imageInfos.length === image.resources.length;
      const imageInfos = isParallel ? indexes.map((i) => image.imageInfos[i]) : image.imageInfos;
      const last =
        imageInfos.find((x) => x.nameAndTag === image.lastImageNameAndTag && x.registry === image.lastImageRegistry) ??
        imageInfos[0];
      return {
        ...image,
        resources,
        imageInfos,
        namespaceNames: distinctSorted(resources.map((r) => r.namespaceName)),
        lastImageNameAndTag: last.nameAndTag,
        lastImageRegistry: last.registry,
      };
    })
    .filter(Boolean);
}

const occurrencesOfImages = (images) =>
  images.flatMap((image) => image.resources.map((r) => ({ ns: r.namespaceName, kind: r.kind, name: r.name })));

// the minimal list of an image report type: the kept images, with their kept namespaces
function minimalOf(minimal, images) {
  const byDigest = new Map(images.map((image) => [image.digest, image]));
  return minimal
    .filter((x) => byDigest.has(x.digest))
    .map((x) => ({ ...x, namespaceNames: byDigest.get(x.digest).namespaceNames }));
}

const keptRows = (rows, kept) =>
  rows.filter((row) => kept.has(resourceKey(row.resourceNamespace, row.resourceKind, row.resourceName)));

const activeNamespacesOf = (images) => distinctSorted(images.flatMap((image) => image.namespaceNames));

// vulnerability reports: they define what is active, so nothing is trimmed, only the dropped resources go
{
  const kept = new Set([...activeResources]);
  const images = trimImageOccurrences(vulnerabilityImages, kept);
  put('vulnerability-reports_grouped-by-image', images);
  put(
    'vulnerability-reports_grouped-by-image_minimal',
    minimalOf(readRaw('vulnerability-reports_grouped-by-image_minimal'), images),
  );
  const digests = new Set(images.map((x) => x.digest));
  put(
    'vulnerability-reports_denormalized',
    keptRows(readRaw('vulnerability-reports_denormalized'), kept).filter((row) => digests.has(row.imageDigest)),
  );
  put('vulnerability-reports_active-namespaces', activeNamespacesOf(images));
}

// exposed secrets: old workloads trimmed, matches redacted (except the public false positive kept on purpose)
{
  const raw = readRaw('exposed-secret-reports_grouped-by-image');
  const kept = keptOccurrences(occurrencesOfImages(raw));
  const isKeptSecretImage = (imageText) => SECRET_KEEP_IMAGES.some((x) => imageText.includes(x));

  const images = trimImageOccurrences(raw, kept).map((image) => ({
    ...image,
    details: isKeptSecretImage(image.lastImageNameAndTag)
      ? image.details
      : image.details.map((d) => ({ ...d, match: SECRET_PLACEHOLDER })),
  }));
  put('exposed-secret-reports_grouped-by-image', images);
  put(
    'exposed-secret-reports_grouped-by-image_minimal',
    minimalOf(readRaw('exposed-secret-reports_grouped-by-image_minimal'), images),
  );
  const digests = new Set(images.map((x) => x.digest));
  put(
    'exposed-secret-reports_denormalized',
    keptRows(readRaw('exposed-secret-reports_denormalized'), kept)
      .filter((row) => digests.has(row.imageDigest))
      .map((row) => (isKeptSecretImage(row.imageName) ? row : { ...row, match: SECRET_PLACEHOLDER })),
  );
  put('exposed-secret-reports_active-namespaces', activeNamespacesOf(images));
}

// SBOMs: per repository, the active digests (with a vulnerability report) and a few old ones; then the kept images'
// details, trimmed like the other image reports
{
  const isKeptSbomImage = (image) => image.namespaceNames.some((ns) => isKeptImageIn(ns, image.imageName));
  const candidates = readRaw('sbom-reports_grouped-by-image_minimal').filter(isKeptSbomImage);
  const keptDigests = pickPerGroup(
    candidates.map((x) => ({
      id: x.digest,
      group: `${x.imageRegistry}/${x.imageName}`,
      isActive: x.hasVulnerabilityReport,
    })),
    MAX_DIGESTS_PER_REPOSITORY,
  );

  const details = [...keptDigests].map((digest) => readRaw(`sbom-reports_grouped-by-image/${digestFileName(digest)}`));
  const kept = new Set(
    occurrencesOfImages(details)
      .filter((o) => isKeptResource(o.ns, o.name))
      .map((o) => resourceKey(o.ns, o.kind, o.name)),
  );
  const images = trimImageOccurrences(details, kept);
  images.forEach((image) => put(`sbom-reports_grouped-by-image/${digestFileName(image.digest)}`, image));
  put('sbom-reports_grouped-by-image_minimal', minimalOf(candidates, images));
  put('sbom-reports_active-namespaces', activeNamespacesOf(images));
}

// ---------------------------------------------------------------------------------------------------------------------
// resource reports (one per Kubernetes resource)

for (const type of ['config-audit-reports', 'infra-assessment-reports', 'rbac-assessment-reports']) {
  const list = readRaw(type);
  // rbac reports have no kind (roles): never trimmed as workloads
  const occurrenceOf = (x) => ({ ns: x.resourceNamespace, kind: x.resourceKind ?? 'Role', name: x.resourceName });
  const kept = keptOccurrences(list.map(occurrenceOf));
  const isKept = (x) => kept.has(resourceKey(...Object.values(occurrenceOf(x))));

  const items = list.filter(isKept);
  put(type, items);
  put(`${type}_denormalized`, readRaw(`${type}_denormalized`).filter(isKept));
  put(`${type}_active-namespaces`, distinctSorted(items.map((x) => x.resourceNamespace)));
}

// ---------------------------------------------------------------------------------------------------------------------
// home: recorded for the kept namespaces, but a namespace that keeps only well-known apps (NAMESPACE_KEEP_PREFIXES) still has the others
// in the server's answers; what is left of them goes by the images that stay (the digests of the kept image reports)

const keptDigests = new Set(
  ['vulnerability-reports_grouped-by-image', 'exposed-secret-reports_grouped-by-image']
    .flatMap((name) => fixtures.get(name))
    .concat([...fixtures].filter(([name]) => name.startsWith('sbom-reports_grouped-by-image/')).map(([, x]) => x))
    .map((x) => x.digest),
);
const keptHomeNamespaces = new Set(
  fixtures.get('vulnerability-reports_active-namespaces').filter((x) => !HOME_SKIPPED_NAMESPACES.includes(x)),
);
const PRUNED = Symbol('pruned');

// an image set (the images of an item side by side: imageNames, imageDigests and, in the details,
// imageNamespaceIndexes into namespaceNames, and the imageIndexes of the packages): only the kept images stay and the
// indexes follow; an item left without images is marked PRUNED (its list drops it). The workload counts stay as
// recorded (an answer does not say which workloads an image runs in)
function pruneImageSet(item) {
  const keep = item.imageNames.map(
    (name, i) => !hasDroppedNamePart(name) && [item.imageDigests[i]].flat().some((x) => keptDigests.has(x)),
  );
  if (keep.every(Boolean)) return item;
  const newIndex = [];
  let count = 0;
  keep.forEach((isKept, i) => {
    if (isKept) newIndex[i] = count++;
  });
  if (count === 0) return PRUNED;
  const pick = (array) => array.filter((_, i) => keep[i]);
  const result = { ...item, imageNames: pick(item.imageNames), imageDigests: pick(item.imageDigests), images: count };
  if (Array.isArray(item.imageNamespaceIndexes)) {
    const namespaceIndexes = pick(item.imageNamespaceIndexes);
    const used = [...new Set(namespaceIndexes.flat())].sort((a, b) => a - b);
    const usedIndex = new Map(used.map((x, i) => [x, i]));
    result.imageNamespaceIndexes = namespaceIndexes.map((xs) => xs.map((x) => usedIndex.get(x)));
    result.namespaceNames = used.map((x) => item.namespaceNames[x]);
    result.namespaces = used.length;
  }
  for (const key of ['packages', 'packageVersions']) {
    if (!Array.isArray(item[key])) continue;
    result[key] = item[key]
      .map((x) => {
        if (!Array.isArray(x.imageIndexes)) return x;
        const imageIndexes = x.imageIndexes.filter((i) => keep[i]).map((i) => newIndex[i]);
        return { ...x, imageIndexes, images: imageIndexes.length };
      })
      .filter((x) => !Array.isArray(x.imageIndexes) || x.imageIndexes.length > 0);
  }
  return result;
}

function pruneImageSets(value) {
  if (Array.isArray(value)) return value.map(pruneImageSets).filter((x) => x !== PRUNED);
  if (!value || typeof value !== 'object') return value;
  const result = {};
  for (const [key, item] of Object.entries(value)) {
    const pruned = pruneImageSets(item);
    result[key] = pruned === PRUNED ? null : pruned;
  }
  return Array.isArray(value.imageNames) && Array.isArray(value.imageDigests) ? pruneImageSet(result) : result;
}

const homeRaw = (name) => pruneImageSets(readRaw(name));
const withItems = (dto, filter) => ({ ...dto, items: dto.items.filter(filter) });
const byKeptDigest = (key) => (x) => keptDigests.has(x[key]);

put(
  'home_namespaces',
  readRaw('home_namespaces').filter((x) => keptHomeNamespaces.has(x)),
);
put(
  'home_base-os_images',
  withItems(
    readRaw('home_base-os_images'),
    (x) => keptHomeNamespaces.has(x.namespaceName) && keptDigests.has(x.imageDigest),
  ),
);
{
  const raw = readRaw('home_base-os');
  const items = raw.items
    .map((x) => {
      const imageDetails = x.imageDetails.filter(byKeptDigest('imageDigest'));
      return { ...x, imageDetails, images: imageDetails.length };
    })
    .filter((x) => x.images > 0);
  put('home_base-os', { ...raw, items });
}
{
  const raw = withItems(readRaw('home_exposed-secrets'), byKeptDigest('digest'));
  put('home_exposed-secrets', {
    ...raw,
    totalImages: raw.items.length,
    totalSecrets: raw.items.reduce((sum, x) => sum + x.secretCount, 0),
  });
}
// a map of answers (one per choice of severities, or per key): each answer the same way
const mapValues = (map, fn) => Object.fromEntries(Object.entries(map).map(([key, value]) => [key, fn(value)]));
const putMap = (name, value) => {
  put(name, value);
  shardedMaps.add(name);
};
// image updates: the server has one entry per registry, so an image pulled both from the private registry and from its
// public one is two entries. The demo writes the private registry as the public one, so the two would read as one image
// twice: the private entry goes (from the lists and from the counts of home's widget)
const IMAGE_UPDATE_STATUS = ['pending', 'checked', 'notChecked', 'failed']; // ImageUpdateStatus -> home's count
const TAG_STATE_MOVED = 2; // TagDigestState.Moved
const sameImage = (a, b) => a.repository === b.repository && a.tag === b.tag && a.digest === b.digest;
const registryTwins = (() => {
  const all = readRaw('image-updates');
  return all.filter(
    (x) =>
      x.registry === config.privateRegistry &&
      keptDigests.has(x.digest) &&
      all.some((y) => y.registry !== config.privateRegistry && sameImage(x, y)),
  );
})();
const isRegistryTwin = (x) => registryTwins.some((twin) => twin.registry === x.registry && sameImage(twin, x));
const withoutRegistryTwins = (dto) => {
  if (!dto.items) return dto;
  const counts = { ...dto };
  for (const twin of registryTwins) {
    const item = dto.items.find((x) => x.registry === twin.registry && sameImage(twin, x));
    counts.total -= 1;
    counts[IMAGE_UPDATE_STATUS[twin.status]] -= 1;
    if (twin.newerPatch) counts.withNewerPatch -= 1;
    if (twin.newerMinor) counts.withNewerMinor -= 1;
    if (twin.tagState === TAG_STATE_MOVED && !twin.awaitingRescan) counts.rebuiltUpstream -= 1;
    if (item?.newerPatch && item.fixPublished?.length > 0) counts.withNewerPatchAndFix -= 1;
  }
  return { ...counts, items: dto.items.filter((x) => !isRegistryTwin(x)) };
};
for (const kind of ['oldest-images', 'image-updates']) {
  const name = `home_${kind}_by-severities`;
  putMap(
    name,
    mapValues(readRaw(name), (dto) => {
      const kept = withItems(dto, byKeptDigest('digest'));
      return kind === 'image-updates' ? withoutRegistryTwins(kept) : kept;
    }),
  );
}
for (const kind of ['new-vulnerabilities', 'new-fixes', 'known-exploited']) {
  put(`home_${kind}_denormalized`, withItems(readRaw(`home_${kind}_denormalized`), byKeptDigest('imageDigest')));
}
// the assessed resources of a check: the dropped ones go
for (const name of ['home_failing-checks_detailed', 'home_where-is_check_detailed']) {
  const map = readRaw(name);
  for (const [key, dto] of Object.entries(map)) {
    if (!dto.item) continue;
    const rows = dto.item.rows.filter(
      (x) => x.namespaceName === null || isKeptResource(x.namespaceName, x.resourceName),
    );
    map[key] = { ...dto, item: { ...dto.item, rows, resources: rows.length } };
  }
  putMap(name, map);
}
// the heatmap's images are referenced by index: an image dropped by name takes its entries along
for (const suffix of ['', '_all-images']) {
  const raw = readRaw(`home_history-drift_normalized${suffix}`);
  const newIndex = [];
  const images = raw.images.filter((x, i) => {
    if (hasDroppedNamePart(JSON.stringify(x))) return false;
    newIndex[i] = newIndex.filter((y) => y !== undefined).length;
    return true;
  });
  const entries = raw.entries
    .filter((x) => newIndex[x.imageIndex] !== undefined)
    .map((x) => ({ ...x, imageIndex: newIndex[x.imageIndex] }));
  put(`home_history-drift_normalized${suffix}`, { ...raw, images, entries });
  putMap(`home_history-drift${suffix}_by-severities`, readRaw(`home_history-drift${suffix}_by-severities`));
}
for (const name of [
  'home_compliance',
  'home_compliance_worst-controls',
  'home_data-health',
  'home_tag-drift',
  'home_failing-checks_by-severities',
  'home_fix-waiting',
  'home_fix-waiting_totals_by-severities',
  'home_fix-waiting_detailed',
  'home_package-hotspots_by-severities',
  'home_reach-epss_by-severities',
  'home_new-vulnerabilities',
  'home_new-vulnerabilities_totals_by-severities',
  'home_new-vulnerabilities_detailed',
  'home_new-vulnerabilities_summary_by-severities',
  'home_new-fixes',
  'home_new-fixes_totals_by-severities',
  'home_new-fixes_detailed',
  'home_new-fixes_summary_by-severities',
  'home_known-exploited',
  'home_known-exploited_detailed',
  'home_known-exploited_summary',
  'home_new-images_by-severities',
  'home_new-images_normalized',
  'home_where-is_vulnerability',
  'home_where-is_vulnerability_detailed',
  'home_where-is_package',
  'home_where-is_package_detailed',
  'home_where-is_license',
  'home_where-is_license_detailed',
  'home_where-is_check',
]) {
  if (/_detailed$|_worst-controls$|_by-severities$/.test(name)) putMap(name, homeRaw(name));
  else put(name, homeRaw(name));
}

// ---------------------------------------------------------------------------------------------------------------------
// home, second pass: the server counted the home namespaces whole, the apps they leave out (NAMESPACE_KEEP_PREFIXES)
// included. What a widget shows goes by the details above (pruned to the kept images): an item stays when
// its details still have images, with their counts

const detailsOf = (name) => fixtures.get(name);
const itemOf = (map, key) => map[key]?.item ?? null;
const distinctCount = (items) => new Set(items).size;
{
  // the packages still in a kept image: their images and namespaces, over all versions
  const packages = new Map();
  for (const [key, dto] of Object.entries(detailsOf('home_where-is_package_detailed'))) {
    if (!dto?.item) continue;
    const packageKey = key.slice(0, key.lastIndexOf('|'));
    const entry = packages.get(packageKey) ?? { digests: new Set(), namespaces: new Set() };
    dto.item.imageDigests.flat().forEach((x) => entry.digests.add(x));
    dto.item.namespaceNames.forEach((x) => entry.namespaces.add(x));
    packages.set(packageKey, entry);
  }
  const vulnerabilities = detailsOf('home_where-is_vulnerability_detailed');
  const withCounts = (dto, keep) => {
    const items = dto.items.map(keep).filter(Boolean);
    return { ...dto, items, ...('totalMatches' in dto ? { totalMatches: items.length } : {}) };
  };
  const countsOf = (item) => item && { images: item.images, namespaces: item.namespaces, workloads: item.workloads };

  // the searches and their details
  const searches = [
    ['home_where-is_vulnerability', (x) => x.vulnerabilityId],
    ['home_where-is_package', (x) => homeKey(x.packageKey, x.version)],
    ['home_where-is_license', (x) => x.license],
  ];
  for (const [name, keyOf] of searches) {
    const details = detailsOf(`${name}_detailed`);
    put(
      name,
      withCounts(fixtures.get(name), (x) => {
        const item = itemOf(details, keyOf(x));
        return item && { ...x, ...countsOf(item) };
      }),
    );
  }
  // checks: by their assessed resources (already the kept ones)
  const checkCounts = (details, x) => {
    const item = itemOf(details, homeKey(x.family, x.checkId));
    if (!item || item.rows.length === 0) return null;
    return {
      ...x,
      resources: item.rows.length,
      namespaces: distinctCount(item.rows.map((r) => r.namespaceName).filter(Boolean)),
    };
  };
  put(
    'home_where-is_check',
    withCounts(fixtures.get('home_where-is_check'), (x) => checkCounts(detailsOf('home_where-is_check_detailed'), x)),
  );
  putMap(
    'home_failing-checks_by-severities',
    mapValues(fixtures.get('home_failing-checks_by-severities'), (dto) =>
      dto.items ? withCounts(dto, (x) => checkCounts(detailsOf('home_failing-checks_detailed'), x)) : dto,
    ),
  );
  // the rows (a vulnerability in a package): their vulnerability still in a kept image, and their package too
  for (const kind of ['fix-waiting', 'new-vulnerabilities', 'new-fixes', 'known-exploited']) {
    const details = detailsOf(`home_${kind}_detailed`);
    put(
      `home_${kind}`,
      withCounts(fixtures.get(`home_${kind}`), (x) =>
        itemOf(details, x.vulnerabilityId) && (!x.packageKey || packages.has(x.packageKey)) ? x : null,
      ),
    );
  }
  putMap(
    'home_package-hotspots_by-severities',
    mapValues(fixtures.get('home_package-hotspots_by-severities'), (dto) =>
      dto.items
        ? withCounts(dto, (x) => {
            const entry = packages.get(x.packageKey);
            return entry && { ...x, images: entry.digests.size, namespaces: entry.namespaces.size };
          })
        : dto,
    ),
  );
  putMap(
    'home_reach-epss_by-severities',
    mapValues(fixtures.get('home_reach-epss_by-severities'), (dto) =>
      dto.items
        ? withCounts(dto, (x) => {
            const item = itemOf(vulnerabilities, x.vulnerabilityId);
            return item && { ...x, images: item.images, namespaces: item.namespaces };
          })
        : dto,
    ),
  );

  // the details left without images: nothing lists them any more (and their keys still name what was left out)
  for (const name of [...shardedMaps].filter((x) => x.startsWith('home_') && x.endsWith('_detailed'))) {
    put(name, Object.fromEntries(Object.entries(fixtures.get(name)).filter(([, dto]) => dto?.item)));
  }

  // the image timelines (new images, history drift): the kept apps' images, and only the pairs (vulnerability,
  // severity) they still point to
  const pruneTimeline = (dto) => {
    // an image's namespaces: its own (new images), else those of its entries (history drift)
    const namespacesOf = (image, i) =>
      image.namespaceIndexes ??
      (dto.entries ?? []).filter((x) => x.imageIndex === i).flatMap((x) => x.namespaceIndexes ?? []);
    const isKept = (image, i) =>
      !hasDroppedNamePart(image.repository) &&
      namespacesOf(image, i).some((n) => isKeptImageIn(dto.namespaceNames[n], image.repository));
    const newImageIndex = [];
    const images = dto.images.filter((image, i) => {
      if (!isKept(image, i)) return false;
      newImageIndex[i] = newImageIndex.filter((x) => x !== undefined).length;
      return true;
    });
    const entries = dto.entries
      ?.filter((x) => newImageIndex[x.imageIndex] !== undefined)
      .map((x) => ({ ...x, imageIndex: newImageIndex[x.imageIndex] }));
    const used = [
      ...new Set([...images, ...(entries ?? [])].flatMap((x) => (x.pairs ?? []).map((p) => p.pairIndex))),
    ].sort((a, b) => a - b);
    const newPairIndex = new Map(used.map((x, i) => [x, i]));
    const repair = (x) =>
      x.pairs ? { ...x, pairs: x.pairs.map((p) => ({ ...p, pairIndex: newPairIndex.get(p.pairIndex) })) } : x;
    return {
      ...dto,
      pairs: used.map((i) => dto.pairs[i]),
      images: images.map(repair),
      ...(entries ? { entries: entries.map(repair) } : {}),
    };
  };
  for (const name of [
    'home_new-images_normalized',
    'home_history-drift_normalized',
    'home_history-drift_normalized_all-images',
  ]) {
    put(name, pruneTimeline(fixtures.get(name)));
  }

  // history drift under a namespaces filter (HomeTimelineService.CollectHistoryDrift): an entry counts when its image
  // runs in the asked namespaces (else, stale, by the namespaces of its history), and a pair when its vulnerability is
  // still active in them. What the demo needs for that, next to the rows: the namespaces each image runs in and those
  // each pair's vulnerability is active in (from the vulnerability reports)
  const runningIn = new Map();
  const activeIn = new Map();
  for (const report of fixtures.get('vulnerability-reports_grouped-by-image')) {
    const namespaces = report.namespaceNames ?? [];
    runningIn.set(report.digest, new Set([...(runningIn.get(report.digest) ?? []), ...namespaces]));
    for (const detail of report.details) {
      const set = activeIn.get(detail.vulnerabilityId) ?? new Set();
      namespaces.forEach((x) => set.add(x));
      activeIn.set(detail.vulnerabilityId, set);
    }
  }
  for (const name of ['home_history-drift_normalized', 'home_history-drift_normalized_all-images']) {
    const dto = fixtures.get(name);
    put(name, {
      ...dto,
      demoScope: {
        imageRunningIn: dto.images.map((x) => [...(runningIn.get(x.digest) ?? [])].sort()),
        pairActiveIn: dto.pairs.map((x) => [...(activeIn.get(x.vulnerabilityId) ?? [])].sort()),
      },
    });
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// home: two new fixes (one critical, one high), for the new fixes widget to show some. Real vulnerabilities of the kept
// images that have a fix (from fix waiting), with the fix appearing some hours before the end of the recording (the
// demo's "now"): the high one at the time the server saw it when that was in the last day (it is real), else made up

const NEW_FIXES = [
  { vulnerabilityId: 'CVE-2026-31789', hoursAgo: 3, keepRecent: false }, // openssl, critical
  { vulnerabilityId: 'CVE-2026-116591', hoursAgo: 6, keepRecent: true }, // klauspost/compress, high
];
const HOUR_MS = 3_600_000;
{
  const capturedAt = readRaw('manifest').capturedAt;
  const fixWaiting = fixtures.get('home_fix-waiting');
  const fixWaitingDetails = fixtures.get('home_fix-waiting_detailed');
  const newFixes = fixtures.get('home_new-fixes');
  const newFixesDetails = fixtures.get('home_new-fixes_detailed');
  const denormalized = fixtures.get('home_new-fixes_denormalized');
  const registryOf = new Map(
    fixtures.get('vulnerability-reports_grouped-by-image').map((x) => [x.digest, x.lastImageRegistry]),
  );
  const added = [];
  for (const fix of NEW_FIXES) {
    const rows = fixWaiting.items.filter((x) => x.vulnerabilityId === fix.vulnerabilityId);
    const detail = fixWaitingDetails[fix.vulnerabilityId];
    if (rows.length === 0 || !detail?.item) throw new Error(`new fix ${fix.vulnerabilityId}: not in fix waiting`);
    const end = Date.parse(capturedAt);
    const recorded = rows.map((x) => x.fixSince).sort()[0];
    const isRecent = recorded && end - Date.parse(recorded) < 20 * HOUR_MS && Date.parse(recorded) <= end;
    const at =
      fix.keepRecent && isRecent
        ? recorded
        : new Date(Math.floor((end - fix.hoursAgo * HOUR_MS) / 60_000) * 60_000).toISOString().replace('.000Z', 'Z');
    const fixedRows = rows.map((x) => ({ ...x, fixSince: at, fixAppearedAt: at }));
    const item = {
      ...detail.item,
      packages: detail.item.packages.map((p) => ({ ...p, fixSince: at, fixAppearedAt: at })),
    };
    // fix waiting: the same rows, waiting since the fix appeared
    fixWaiting.items = fixWaiting.items.map((x) =>
      x.vulnerabilityId === fix.vulnerabilityId ? { ...x, fixSince: at, fixAppearedAt: at } : x,
    );
    fixWaitingDetails[fix.vulnerabilityId] = { ...detail, item };
    // new fixes: the rows, the details, the "all rows" table
    newFixes.items = [...newFixes.items.filter((x) => x.vulnerabilityId !== fix.vulnerabilityId), ...fixedRows];
    newFixesDetails[fix.vulnerabilityId] = {
      isAvailable: true,
      unavailableReason: null,
      vulnerabilityId: fix.vulnerabilityId,
      since: Object.values(newFixesDetails)[0]?.since ?? '2000-01-01T00:00:00Z',
      note: null,
      item,
    };
    denormalized.items = [
      ...denormalized.items.filter((x) => x.vulnerabilityId !== fix.vulnerabilityId),
      ...item.packages.flatMap((p) =>
        p.imageIndexes.map((i) => ({
          vulnerabilityId: item.vulnerabilityId,
          title: item.title,
          severityId: p.severityId,
          isKnownExploited: item.isKnownExploited,
          epssPercentile: item.epssPercentile,
          packageName: p.packageName,
          installedVersions: p.installedVersions,
          fixedVersion: p.fixedVersion,
          firstSeenAt: p.firstSeenAt,
          fixSince: at,
          fixAppearedAt: at,
          exploitedSince: null,
          kevDateAdded: item.kevDateAdded,
          imageRegistry: registryOf.get(item.imageDigests[i][0]) ?? null,
          imageName: item.imageNames[i],
          imageDigest: item.imageDigests[i][0],
          namespaceNames: item.imageNamespaceIndexes[i].map((n) => item.namespaceNames[n]),
        })),
      ),
    ];
    added.push(...fixedRows.map((x) => ({ ...x, day: at.slice(0, 10) })));
  }
  // the totals and the daily counts of each choice of severities that has some of the added rows
  const totals = fixtures.get('home_new-fixes_totals_by-severities');
  const summary = fixtures.get('home_new-fixes_summary_by-severities');
  for (const [key, dto] of Object.entries(totals)) {
    const severities = new Set(key.split(',').map(Number));
    if (!added.some((x) => severities.has(x.severityId))) continue;
    const rows = newFixes.items.filter((x) => severities.has(x.severityId));
    const workloads = rows.reduce((sum, x) => sum + x.workloads, 0);
    const addedWorkloads = added.filter((x) => severities.has(x.severityId)).reduce((sum, x) => sum + x.workloads, 0);
    totals[key] = {
      ...dto,
      totals: {
        vulnerabilityIds: new Set(rows.map((x) => x.vulnerabilityId)).size,
        activeVulnerabilities: rows.length,
        images: new Set(rows.flatMap((x) => x.imageDigests.flat())).size,
        namespaces: new Set(rows.flatMap((x) => x.namespaceNames)).size,
        workloads: Math.min(workloads, (dto.totals?.workloads ?? 0) + addedWorkloads),
      },
    };
  }
  for (const [key, dto] of Object.entries(summary)) {
    const severities = new Set(key.split(',').map(Number));
    const rows = added.filter((x) => severities.has(x.severityId));
    if (rows.length === 0 || !dto.days) continue;
    summary[key] = {
      ...dto,
      days: dto.days.map((d) => {
        const ofDay = rows.filter((x) => x.day === d.day);
        return ofDay.length === 0
          ? d
          : {
              ...d,
              activeVulnerabilities: d.activeVulnerabilities + ofDay.length,
              vulnerabilityIds: d.vulnerabilityIds + new Set(ofDay.map((x) => x.vulnerabilityId)).size,
            };
      }),
    };
  }
}

// ---------------------------------------------------------------------------------------------------------------------
// vulnerability history: the images of the kept apps, each with its latest snapshots and the timeline of those

const isKeptImageOf = (namespaceNames, imageName) => namespaceNames.some((ns) => isKeptImageIn(ns, imageName));
const keptHistoryDigests = new Set();
{
  const snapshots = readRaw('vulnerability-reports-history_snapshots');
  const keptSnapshots = {};
  const items = readRaw('vulnerability-reports-history')
    .filter((x) => isKeptImageOf(x.namespaceNames, x.lastImageNameAndTag) && !hasDroppedNamePart(x.lastImageNameAndTag))
    .map((item) => {
      // the snapshots of its timeline (the server answers those of every namespace), the latest of them
      const onTimeline = new Set(item.details.map((x) => Date.parse(x.moment)));
      const latest = (snapshots[item.digest] ?? [])
        .filter((x) => onTimeline.has(Date.parse(x.firstSeenAt)))
        .sort((a, b) => Date.parse(b.firstSeenAt) - Date.parse(a.firstSeenAt))
        .slice(0, HISTORY_SNAPSHOTS_PER_IMAGE);
      // an image can run in a dropped namespace too
      keptSnapshots[item.digest] = latest.map((x) => ({
        ...x,
        namespaceNames: x.namespaceNames.filter(isKeptNamespace),
      }));
      keptHistoryDigests.add(item.digest);
      const moments = new Set(latest.map((x) => Date.parse(x.firstSeenAt)));
      return { ...item, details: item.details.filter((x) => moments.has(Date.parse(x.moment))) };
    });
  put('vulnerability-reports-history', items);
  // the list of each choice of namespaces: the same images, their timelines trimmed to the same snapshots
  const trimmed = (list) =>
    list
      .filter((item) => keptHistoryDigests.has(item.digest))
      .map((item) => {
        const moments = new Set((keptSnapshots[item.digest] ?? []).map((x) => Date.parse(x.firstSeenAt)));
        return {
          ...item,
          namespaceNames: item.namespaceNames.filter(isKeptNamespace),
          details: item.details.filter((x) => moments.has(Date.parse(x.moment))),
        };
      });
  put(
    'vulnerability-reports-history_by-namespaces',
    mapValues(readRaw('vulnerability-reports-history_by-namespaces'), trimmed),
  );
  putMap('vulnerability-reports-history_snapshots', keptSnapshots);
  const rows = readRaw('vulnerability-reports-history_denormalized');
  const digestOf = (row) => row.imageDigest ?? row.digest;
  put(
    'vulnerability-reports-history_denormalized',
    rows.filter((row) => keptHistoryDigests.has(digestOf(row)) && isKeptNamespace(row.resourceNamespace)),
  );
}

// image updates: the kept images, and the tag builds of their tags
{
  // an image that also runs in a dropped namespace keeps the others; one that runs only there goes
  const items = readRaw('image-updates')
    .filter((x) => keptDigests.has(x.digest) && !isRegistryTwin(x))
    .map((x) => ({ ...x, namespaceNames: x.namespaceNames.filter(isKeptNamespace) }))
    .filter((x) => x.namespaceNames.length > 0);
  put('image-updates', items);
  const tags = new Set(items.map((x) => `${x.registry}|${x.repository}|${x.tag}`));
  put(
    'image-updates_tag-builds',
    readRaw('image-updates_tag-builds').filter((x) => x.value && tags.has(`${x.registry}|${x.repository}|${x.tag}`)),
  );
}

// the image overview of every kept image (an image left out answers 404, as an unknown one does)
{
  const overviews = readRaw('image-overview_digest');
  putMap(
    'image-overview_digest',
    Object.fromEntries(
      Object.entries(overviews)
        .filter(([digest, value]) => value && (keptDigests.has(digest) || keptHistoryDigests.has(digest)))
        .map(([digest, value]) => [
          digest,
          { ...value, workloads: (value.workloads ?? []).filter((x) => isKeptResource(x.namespaceName, x.name)) },
        ]),
    ),
  );
}

// the enrichment of the ids the demo shows
const shownVulnerabilityIds = new Set(readRaw('vulnerability-ids').map((x) => x.toUpperCase()));
put(
  'cve-enrichment',
  readRaw('cve-enrichment').filter((x) => shownVulnerabilityIds.has(x.cveId.toUpperCase())),
);

// the public records (CVE.org / NVD, OSV.dev) of the ids the demo shows: public text, so kept as recorded (no renames,
// see PUBLIC_RECORD_FIXTURES); only the found ones, and one that matches a leak pattern (a word of a private name
// that is also in a public text) is left out, as if not found, and listed
// the sources whose licence does not allow a copy in the demo: Chainguard (CC BY-NC-ND 4.0); their ids answer "not
// found", as an id OSV.dev does not have
const NOT_REPUBLISHED_PREFIXES = ['CGA-'];
const PUBLIC_RECORD_FIXTURES = new Set(['cve-details', 'advisory-details']);
for (const name of PUBLIC_RECORD_FIXTURES) {
  const left = [];
  const kept = Object.entries(readRaw(name)).filter(([id, value]) => {
    if (!value || value.status !== 'Ok' || !shownVulnerabilityIds.has(id.toUpperCase())) return false;
    if (NOT_REPUBLISHED_PREFIXES.some((prefix) => id.toUpperCase().startsWith(prefix))) return false;
    const text = JSON.stringify(value);
    const leaks = config.leakPatterns.some((pattern) => pattern.test(text));
    if (leaks) left.push(id);
    return !leaks;
  });
  // keyed in capitals: the server takes an id in any case (the routes ask so)
  putMap(name, Object.fromEntries(kept.map(([id, value]) => [id.toUpperCase(), value])));
  if (left.length) console.log(`${name}: ${left.length} left out (leak patterns): ${left.join(', ')}`);
}

// ---------------------------------------------------------------------------------------------------------------------
// the rest: as recorded (the generic passes below rename, map, prune)

passThrough(
  'auth_me',
  'app-versions',
  'app-versions_latest',
  'app-versions_current-version',
  'kubernetes-contexts',
  'watcher-status',
  'alerts',
  'severities',
  'cluster-compliance-reports',
  'cluster-compliance-reports_denormalized',
  'cluster-config-audit-reports',
  'cluster-config-audit-reports_denormalized',
  'cluster-infra-assessment-reports',
  'cluster-infra-assessment-reports_denormalized',
  'cluster-rbac-assessment-reports',
  'cluster-rbac-assessment-reports_denormalized',
  'cluster-sbom-reports',
  'cluster-sbom-reports_minimal',
  'cluster-vulnerability-reports',
  'cluster-vulnerability-reports_denormalized',
);

// ---------------------------------------------------------------------------------------------------------------------
// cluster reports: fewer of them, and lower failure counts

// the persistent volumes: the first ones by name
{
  const kept = new Set(
    fixtures
      .get('cluster-config-audit-reports')
      .map((x) => x.resourceName)
      .sort()
      .slice(0, CLUSTER_CONFIG_AUDIT_KEEP),
  );
  for (const name of ['cluster-config-audit-reports', 'cluster-config-audit-reports_denormalized']) {
    put(
      name,
      fixtures.get(name).filter((x) => kept.has(x.resourceName)),
    );
  }
}
// one of them with a finding (the recorded ones have none): Trivy's hostPath check, as if the volume were a hostPath one
{
  const [first] = fixtures.get('cluster-config-audit-reports');
  if (first) {
    const detail = {
      id: 'AVD-KSV-0121',
      matchKey: '1:AVD-KSV-0121',
      category: 'Kubernetes Security Check',
      checkId: 'AVD-KSV-0121',
      description:
        'HostPath present many security risks and as a security practice it is better to avoid critical host paths mounts.',
      remediation: "Do not set 'spec.volumes[*].hostPath.path' to any of the disallowed volumes.",
      severityId: 1,
      title: 'Kubernetes resource with disallowed volumes mounted',
      count: 1,
    };
    const report = { ...first, highCount: first.highCount + 1, details: [...first.details, detail] };
    put(
      'cluster-config-audit-reports',
      fixtures.get('cluster-config-audit-reports').map((x) => (x.uid === first.uid ? report : x)),
    );
    const { details, ...row } = report;
    put('cluster-config-audit-reports_denormalized', [
      ...fixtures.get('cluster-config-audit-reports_denormalized').filter((x) => x.uid !== first.uid),
      ...details.map(({ id: _id, matchKey: _key, ...d }) => ({ ...row, ...d })),
    ]);
  }
}
// the cluster roles: the standard ones
{
  const kept = new Set(CLUSTER_RBAC_KEEP);
  for (const name of ['cluster-rbac-assessment-reports', 'cluster-rbac-assessment-reports_denormalized']) {
    put(
      name,
      fixtures.get(name).filter((x) => kept.has(x.resourceName)),
    );
  }
  const missing = CLUSTER_RBAC_KEEP.filter(
    (x) => !fixtures.get('cluster-rbac-assessment-reports').some((report) => report.resourceName === x),
  );
  if (missing.length > 0) console.warn(`cluster roles to keep, not recorded: ${missing.join(', ')}`);
}
// compliance: the failing resources of a failing control, lower (a stable pseudo-random count, at most the square root
// of the real one); a control still fails or passes as recorded, so the pass and fail counts of the reports stay
{
  const lower = (report, control, count) => {
    if (!(count > 1)) return count;
    let hash = 0x811c9dc5;
    for (const char of `${report}|${control}`) hash = Math.imul(hash ^ char.charCodeAt(0), 0x01000193) >>> 0;
    return 1 + (hash % Math.ceil(Math.sqrt(count)));
  };
  const reports = fixtures.get('cluster-compliance-reports');
  put(
    'cluster-compliance-reports',
    reports.map((x) => ({
      ...x,
      details: x.details.map((d) => ({ ...d, totalFail: lower(x.name, d.id, d.totalFail) })),
    })),
  );
  put(
    'cluster-compliance-reports_denormalized',
    fixtures
      .get('cluster-compliance-reports_denormalized')
      .map((x) => ({ ...x, totalFail: lower(x.name, x.detailId, x.totalFail) })),
  );
  const nameByUid = new Map(reports.map((x) => [x.uid, x.name]));
  put(
    'home_compliance_worst-controls',
    mapValues(fixtures.get('home_compliance_worst-controls'), (dto) =>
      dto.items
        ? {
            ...dto,
            items: dto.items
              .map((x) => ({ ...x, totalFail: lower(nameByUid.get(dto.reportUid), x.controlId, x.totalFail) }))
              .sort((a, b) => b.totalFail - a.totalFail),
          }
        : dto,
    ),
  );
}

// the cluster SBOMs (Kubernetes itself, one per version seen): the two latest versions
{
  const version = (x) =>
    (x.imageTag ?? '')
      .split('.')
      .map((part) => part.padStart(6, '0'))
      .join('.');
  const kept = new Set(
    [...fixtures.get('cluster-sbom-reports')]
      .sort((a, b) => version(b).localeCompare(version(a)))
      .slice(0, 2)
      .map((x) => x.uid),
  );
  put(
    'cluster-sbom-reports_minimal',
    fixtures.get('cluster-sbom-reports_minimal').filter((x) => kept.has(x.uid)),
  );
  // only Kubernetes and its nodes (kubelet, container runtime, OS): the workloads Trivy lists with them (pkg:k8s/ other
  // than k8s.io) and their images (pkg:oci/) go, and what is no longer reachable from the root with them
  const isStandard = (x) =>
    !x.purl.startsWith('pkg:oci/') && !(x.purl.startsWith('pkg:k8s/') && !x.purl.startsWith('pkg:k8s/k8s.io'));
  const clean = (report) => {
    const byRef = new Map(report.details.filter(isStandard).map((x) => [x.bomRef, x]));
    const reachable = new Set();
    const visit = (ref) => {
      if (reachable.has(ref) || !byRef.has(ref)) return;
      reachable.add(ref);
      byRef.get(ref).dependsOn?.forEach(visit);
    };
    visit(report.rootNodeBomRef);
    return {
      ...report,
      details: report.details
        .filter((x) => reachable.has(x.bomRef))
        .map((x) => ({ ...x, dependsOn: x.dependsOn?.filter((ref) => reachable.has(ref)) ?? x.dependsOn })),
    };
  };
  put(
    'cluster-sbom-reports',
    fixtures
      .get('cluster-sbom-reports')
      .filter((x) => kept.has(x.uid))
      .map(clean),
  );
}
// the cluster vulnerability reports (Kubernetes itself): the versions of the kept cluster SBOMs
{
  const tags = new Set(fixtures.get('cluster-sbom-reports').map((x) => x.imageTag));
  put(
    'cluster-vulnerability-reports',
    fixtures.get('cluster-vulnerability-reports').filter((x) => tags.has(x.imageNameAndTag.split(':').pop())),
  );
  put(
    'cluster-vulnerability-reports_denormalized',
    fixtures.get('cluster-vulnerability-reports_denormalized').filter((x) => tags.has(x.imageTag)),
  );
}
// the infra assessments: the recorded cluster ones (nodes) had no findings and there were no namespaced ones (a managed
// control plane); made-up ones instead: two nodes failing CIS kubelet checks, and the control plane pods of a
// self-managed cluster in kube-system (titles and descriptions from the recorded CIS compliance report)
{
  const controls = new Map(
    fixtures
      .get('cluster-compliance-reports')
      .flatMap((x) => x.details)
      .flatMap((d) => d.checks.map((check) => [check.replace(/^AVD-/, '').replace('-', ''), d])),
  );
  const at = fixtures.get('cluster-compliance-reports')[0]?.updateTimestamp ?? new Date().toISOString();
  const REMEDIATION = {
    KCV0082: "Set 'readOnlyPort: 0' in the kubelet config file, or pass '--read-only-port=0', and restart the kubelet.",
    KCV0083: "Set 'protectKernelDefaults: true' in the kubelet config file, or pass '--protect-kernel-defaults=true'.",
    KCV0085: "Set 'streamingConnectionIdleTimeout' to a value other than 0 in the kubelet config file.",
    KCV0087: "Set 'eventRecordQPS' to an appropriate level (or 0) in the kubelet config file.",
    KCV0010: "Set '--enable-admission-plugins' to include 'EventRateLimit', with an '--admission-control-config-file'.",
    KCV0018: "Set '--profiling=false' in the kube-apiserver manifest.",
    KCV0019: "Set '--audit-log-path' to a file in the kube-apiserver manifest.",
    KCV0033: "Set '--terminated-pod-gc-threshold' to an appropriate value in the kube-controller-manager manifest.",
    KCV0034: "Set '--profiling=false' in the kube-controller-manager manifest.",
    KCV0039: "Set '--bind-address=127.0.0.1' in the kube-controller-manager manifest.",
    KCV0041: "Set '--bind-address=127.0.0.1' in the kube-scheduler manifest.",
    KCV0047: "Remove '--peer-auto-tls' from the etcd manifest, or set it to false.",
  };
  const assessment = (resource, checks) => {
    const details = checks.map((checkId) => {
      const control = controls.get(checkId);
      if (!control || !REMEDIATION[checkId]) throw new Error(`no CIS control or remediation for ${checkId}`);
      return {
        id: checkId,
        matchKey: `${control.severityId}:${checkId}`,
        category: 'Kubernetes Security Check',
        checkId,
        description: control.description,
        remediation: REMEDIATION[checkId],
        severityId: control.severityId,
        title: control.name,
        count: 1,
      };
    });
    const count = (id) => details.filter((x) => x.severityId === id).length;
    return {
      ...resource,
      criticalCount: count(0),
      highCount: count(1),
      mediumCount: count(2),
      lowCount: count(3),
      updateTimestamp: at,
      details,
    };
  };
  const denormalized = (reports) =>
    reports.flatMap(({ details, criticalCount, highCount, mediumCount, lowCount, ...report }) =>
      details.map(({ id, matchKey, ...detail }) => ({ ...report, ...detail })),
    );

  const nodes = [
    assessment(
      {
        uid: '0d6c3a52-7f1e-4c2b-9a41-5e8f2b7c1d01',
        resourceName: 'aks-systempool-00000000-vmss000000',
        resourceKind: 'Node',
      },
      ['KCV0082', 'KCV0083', 'KCV0087'],
    ),
    assessment(
      {
        uid: '0d6c3a52-7f1e-4c2b-9a41-5e8f2b7c1d02',
        resourceName: 'aks-userpool-00000000-vmss000000',
        resourceKind: 'Node',
      },
      ['KCV0083', 'KCV0085'],
    ),
  ];
  put('cluster-infra-assessment-reports', nodes);
  put('cluster-infra-assessment-reports_denormalized', denormalized(nodes));

  const pod = (uid, component, checks) =>
    assessment(
      { uid, resourceName: `${component}-control-plane`, resourceNamespace: 'kube-system', resourceKind: 'Pod' },
      checks,
    );
  const pods = [
    pod('0d6c3a52-7f1e-4c2b-9a41-5e8f2b7c1d11', 'kube-apiserver', ['KCV0010', 'KCV0018', 'KCV0019']),
    pod('0d6c3a52-7f1e-4c2b-9a41-5e8f2b7c1d12', 'kube-controller-manager', ['KCV0033', 'KCV0034', 'KCV0039']),
    pod('0d6c3a52-7f1e-4c2b-9a41-5e8f2b7c1d13', 'kube-scheduler', ['KCV0041']),
    pod('0d6c3a52-7f1e-4c2b-9a41-5e8f2b7c1d14', 'etcd', ['KCV0047']),
  ];
  put('infra-assessment-reports', pods);
  put('infra-assessment-reports_denormalized', denormalized(pods));
  put('infra-assessment-reports_active-namespaces', ['kube-system']);
}

// the overview of every id the demo shows (keyed in capitals, as the public records below): the images of the kept vulnerability reports (a cluster scoped one,
// Kubernetes itself, by the uid of its kept report) with their kept workloads; the packages that no kept image has go, and the findings' indexes follow.
// The severity is the one of the first package left (the most severe first)
{
  const keptClusterUids = new Set(fixtures.get('cluster-vulnerability-reports').map((x) => x.uid));
  const reportDigests = new Set(fixtures.get('vulnerability-reports_grouped-by-image').map((x) => x.digest));
  const isKeptImage = (image) => (image.digest ? reportDigests.has(image.digest) : keptClusterUids.has(image.key));
  const isKeptWorkload = (x) => !x.namespaceName || isKeptResource(x.namespaceName, x.name);
  const trimmed = (overview) => {
    const images = overview.images
      .filter(isKeptImage)
      .map((image) => ({ ...image, workloads: image.workloads.filter(isKeptWorkload) }));
    const used = [...new Set(images.flatMap((x) => x.findings.map((f) => f.packageIndex)))].sort((a, b) => a - b);
    const newIndex = new Map(used.map((old, index) => [old, index]));
    const packages = used.map((old) => overview.packages[old]);
    return {
      ...overview,
      severityId: packages[0]?.severityId ?? null,
      packages,
      images: images.map((image) => ({
        ...image,
        findings: image.findings.map((f) => ({ ...f, packageIndex: newIndex.get(f.packageIndex) })),
      })),
    };
  };
  putMap(
    'vulnerability-overview',
    Object.fromEntries(
      Object.entries(readRaw('vulnerability-overview'))
        .filter(([id, value]) => value && shownVulnerabilityIds.has(id.toUpperCase()))
        .map(([id, value]) => [id.toUpperCase(), trimmed(value)]),
    ),
  );
}

// scan on demand: on, with the scans of the kept images and their results; the demo refuses new scans (the routes)
{
  const scans = readRaw('scan-on-demand_scans').filter(
    (x) => SCAN_ON_DEMAND_KEEP_IMAGES.includes(x.image) && x.state === 'Completed' && x.imageDigest,
  );
  const results = readRaw('scan-on-demand_results');
  put('scan-on-demand_scans', scans);
  putMap(
    'scan-on-demand_results',
    Object.fromEntries(scans.filter((x) => results[x.imageDigest]).map((x) => [x.imageDigest, results[x.imageDigest]])),
  );
  put('backend-settings', {
    ...readRaw('backend-settings'),
    isScanOnDemandEnabled: true,
    scanOnDemandUnavailableReason: null,
    // the public records are recorded: on, whatever the recording says
    isCveDetailsEnabled: true,
    isAdvisoryDetailsEnabled: true,
  });
}
// the watchers' event counts: recorded for the whole cluster, so out of proportion with the demo's reports. Each is the
// demo's report count of its type times a stable factor (1.1 to 1.4: a watcher also sees updates), so it is in
// proportion without matching a count shown elsewhere
{
  const resources = (name) => fixtures.get(name).reduce((sum, x) => sum + (x.resources?.length ?? 1), 0);
  const items = (name) => fixtures.get(name).length;
  const reportsOf = {
    VulnerabilityReport: () => resources('vulnerability-reports_grouped-by-image'),
    ExposedSecretReport: () => resources('exposed-secret-reports_grouped-by-image'),
    SbomReport: () => items('sbom-reports_grouped-by-image_minimal'),
    ConfigAuditReport: () => items('config-audit-reports'),
    RbacAssessmentReport: () => items('rbac-assessment-reports'),
    ClusterVulnerabilityReport: () => items('cluster-vulnerability-reports'),
    ClusterConfigAuditReport: () => items('cluster-config-audit-reports'),
    ClusterInfraAssessmentReport: () => items('cluster-infra-assessment-reports'),
    ClusterSbomReport: () => items('cluster-sbom-reports'),
    ClusterRbacAssessmentReport: () => items('cluster-rbac-assessment-reports'),
    ClusterComplianceReport: () => items('cluster-compliance-reports'),
  };
  const factorOf = (kind) => {
    let hash = 0x811c9dc5;
    for (const char of kind) hash = Math.imul(hash ^ char.charCodeAt(0), 0x01000193) >>> 0;
    return 1.1 + (hash % 31) / 100;
  };
  // and every watcher healthy: a state of the recording moment (e.g. a watcher still on its first list) is not one of
  // the demo
  const healthy = { status: 'Green', mitigationMessage: 'All ok', lastException: '' };
  put(
    'watcher-status',
    fixtures.get('watcher-status').map((x) => {
      const reports = reportsOf[x.kubernetesObjectType]?.();
      return reports === undefined
        ? { ...x, ...healthy }
        : { ...x, ...healthy, eventsGauge: Math.max(1, Math.round(reports * factorOf(x.kubernetesObjectType))) };
    }),
  );
  // home's data health shows the same counts (its reports box, recorded for the whole cluster too); a kind without a
  // watcher (the made-up namespaced infra assessments) shows its own reports
  const gaugeOf = new Map(fixtures.get('watcher-status').map((x) => [x.kubernetesObjectType, x.eventsGauge]));
  const health = fixtures.get('home_data-health');
  const infra = fixtures.get('infra-assessment-reports');
  const times = infra.map((x) => x.updateTimestamp).sort();
  put('home_data-health', {
    ...health,
    watchersOk: health.watchersTotal,
    watcherIssues: [],
    reports: health.reports.map((x) =>
      gaugeOf.has(x.kind)
        ? { ...x, count: gaugeOf.get(x.kind) }
        : x.kind === 'InfraAssessmentReport' && infra.length > 0
          ? { ...x, count: infra.length, oldestScanAt: times[0], newestScanAt: times[times.length - 1] }
          : x,
    ),
  });
}
// the version the demo shows (about, data health): its own, not the recorded build's. The app reads it as 2.0 where it
// compares versions (VersionUtils.parseVersion stops at the '-'), e.g. for the table migrations
put('app-versions_current-version', { fileVersion: DEMO_VERSION, informationalVersion: DEMO_VERSION });
put('manifest', readRaw('manifest'));

// ---------------------------------------------------------------------------------------------------------------------
// generic passes, on every fixture: prune what is dropped by name, public registries, renames

// the public registry of a repository of the private one, by its first path segment (from the registry map)
const registryHostBySegment = (() => {
  const mappings = JSON.parse(fs.readFileSync(config.registryMappingsFile, 'utf8')).ImageUpdates.RepositoryMappings;
  const result = new Map();
  for (const { Source, Target } of Object.values(mappings)) {
    if (!Source.startsWith(`${config.privateRegistry}/`)) continue;
    const segment = Source.slice(config.privateRegistry.length + 1).split('/')[0];
    const host = Target.split('/')[0];
    result.set(segment, REGISTRY_HOST_ALIASES[host] ?? host);
  }
  // repositories the map does not cover (e.g. old images only the trimmed old reports still show)
  for (const [segment, host] of Object.entries(config.extraRegistryHosts ?? {})) result.set(segment, host);
  return result;
})();

const escapeRegex = (text) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const privateRegistryPath = new RegExp(`${escapeRegex(config.privateRegistry)}(/|%2F)([a-zA-Z0-9._-]+)`, 'g');
const renames = Object.entries(config.renames).sort(([a], [b]) => b.length - a.length);

function rewriteString(text) {
  let result = text.replace(/\baks-([a-z0-9]+)-\d{8}-vmss/g, 'aks-$1-00000000-vmss');
  result = result.replace(privateRegistryPath, (whole, separator, segment) => {
    const host = registryHostBySegment.get(segment);
    return host ? `${host}${separator}${segment}` : whole;
  });
  for (const [from, to] of renames) result = result.split(from).join(to);
  return result;
}

// registry + repository fields side by side: the registry follows the repository's first segment
const REGISTRY_PAIRS = [
  ['registry', 'nameAndTag'],
  ['registry', 'repository'],
  ['imageRegistry', 'imageNameAndTag'],
  ['imageRegistry', 'imageName'],
  ['lastImageRegistry', 'lastImageNameAndTag'],
  ['registry', 'name'], // the images of a vulnerability overview
];

// an item of a dropped namespace (a workload, a resource, a row): by its namespace field
const NAMESPACE_KEYS = ['namespaceName', 'resourceNamespace'];
// what the server writes for no namespace (cluster-scoped reports) or for all of them (the watchers: '')
const NO_NAMESPACE = ['__none__', 'N/A', ''];
const isShownNamespace = (ns) => isKeptNamespace(ns) || MADE_UP_NAMESPACES.includes(ns) || NO_NAMESPACE.includes(ns);
const isOfDroppedNamespace = (item) =>
  NAMESPACE_KEYS.some((key) => typeof item[key] === 'string' && !isShownNamespace(item[key]));
// the keys that index into a namespaceNames list: such a list must not change here (the sections above keep it whole)
const NAMESPACE_INDEX_KEYS = ['imageNamespaceIndexes', 'images', 'entries'];

function rewrite(value) {
  if (typeof value === 'string') return rewriteString(value);
  if (Array.isArray(value)) {
    return value
      .filter(
        (item) =>
          !(
            item &&
            typeof item === 'object' &&
            (hasDroppedNamePart(JSON.stringify(item)) || isOfDroppedNamespace(item))
          ),
      )
      .map(rewrite);
  }
  if (value && typeof value === 'object') {
    const result = {};
    for (const [key, item] of Object.entries(value)) result[key] = rewrite(item);
    // the namespaces of an item that also runs in a dropped one
    if (Array.isArray(value.namespaceNames)) {
      const kept = value.namespaceNames.filter((x) => typeof x !== 'string' || isShownNamespace(x));
      if (kept.length !== value.namespaceNames.length) {
        if (NAMESPACE_INDEX_KEYS.some((key) => key in value)) {
          throw new Error(
            `a namespaceNames list with indexes into it has a dropped namespace: ${JSON.stringify(value).slice(0, 200)}`,
          );
        }
        result.namespaceNames = kept.map(rewrite);
      }
    }
    for (const [registryKey, nameKey] of REGISTRY_PAIRS) {
      if (value[registryKey] === config.privateRegistry && typeof value[nameKey] === 'string') {
        const host = registryHostBySegment.get(value[nameKey].split('/')[0]);
        if (host) result[registryKey] = host;
      }
    }
    return result;
  }
  return value;
}

// ---------------------------------------------------------------------------------------------------------------------
// write, check, measure

fs.rmSync(FIXTURES_DIR, { recursive: true, force: true });
const leaks = [];
let total = 0;
const sizes = [];
// a map in parts: '<name>/index.json' = { shards }, '<name>/<n>.json' = the keys of part n
const files = [];
for (const [name, value] of fixtures) {
  const rewritten = PUBLIC_RECORD_FIXTURES.has(name) ? value : rewrite(value);
  if (!shardedMaps.has(name)) {
    files.push([name, rewritten]);
    continue;
  }
  const shards = Math.max(1, Math.ceil(JSON.stringify(rewritten).length / SHARD_TARGET_BYTES));
  const parts = Array.from({ length: shards }, () => ({}));
  // an entry keyed by a dropped name (e.g. a package of a dropped app) goes with it
  for (const [key, item] of Object.entries(rewritten)) {
    if (!hasDroppedNamePart(key)) parts[shardOf(key, shards)][key] = item;
  }
  files.push([`${name}/index`, { shards }]);
  parts.forEach((part, i) => files.push([`${name}/${i}`, part]));
}
// the namespaces a fixture shows: its namespace fields and lists, and a namespace list itself
const NAMESPACE_LIST_FIELDS = ['namespaceNames', 'namespaces'];
function namespacesIn(name, value) {
  const found = new Set();
  const visit = (x) => {
    if (Array.isArray(x)) return x.forEach(visit);
    if (!x || typeof x !== 'object') return;
    for (const [key, item] of Object.entries(x)) {
      if (NAMESPACE_KEYS.includes(key) && typeof item === 'string') found.add(item);
      else if (NAMESPACE_LIST_FIELDS.includes(key) && Array.isArray(item))
        item.filter((ns) => typeof ns === 'string').forEach((ns) => found.add(ns));
      else visit(item);
    }
  };
  if (name.endsWith('namespaces') && Array.isArray(value))
    value.filter((x) => typeof x === 'string').forEach((x) => found.add(x));
  visit(value);
  return found;
}
// the namespaces left out: the dropped ones and every recorded one not kept
const leftOutNamespaces = distinctSorted([
  ...config.droppedNamespaces,
  ...fs
    .readdirSync(RAW_DIR)
    .filter((x) => x.endsWith('_active-namespaces.json'))
    .flatMap((x) => JSON.parse(fs.readFileSync(path.join(RAW_DIR, x), 'utf8'))),
]).filter((ns) => !isShownNamespace(ns));
for (const [name, value] of files) {
  const text = JSON.stringify(value);
  // the dropped namespaces (their names may say whose the cluster is): nowhere, as text
  for (const ns of config.droppedNamespaces) {
    const at = text.indexOf(JSON.stringify(ns));
    if (at >= 0) leaks.push(`${name}: dropped namespace ${ns}: ${text.slice(Math.max(0, at - 80), at + 40)}`);
  }
  // the other namespaces left out (generic names, also package or role names): not as a namespace
  for (const ns of namespacesIn(name, value)) {
    if (leftOutNamespaces.includes(ns)) leaks.push(`${name}: namespace ${ns} is left out`);
  }
  for (const pattern of config.leakPatterns) {
    const match = pattern.exec(text);
    if (match) leaks.push(`${name}: ${text.slice(Math.max(0, match.index - 60), match.index + 60)}`);
  }
  const file = path.join(FIXTURES_DIR, `${name}.json`);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, text);
  total += text.length;
  sizes.push([name, text.length]);
}

// a folder (SBOM images, a map in parts) on one line
const kb = (size) => String(Math.round(size / 1024)).padStart(8);
const grouped = new Map();
for (const [name, size] of sizes) {
  const group = name.includes('/') ? `${name.split('/')[0]}/*` : name;
  const [groupSize, count] = grouped.get(group) ?? [0, 0];
  grouped.set(group, [groupSize + size, count + 1]);
}
for (const [group, [size, count]] of grouped) {
  console.log(`${kb(size)} KB  ${group}${count > 1 ? ` (${count} files)` : ''}`);
}
console.log(`${String(Math.round(total / 1024)).padStart(8)} KB  total, ${files.length} files`);

if (leaks.length) {
  fs.rmSync(FIXTURES_DIR, { recursive: true, force: true });
  console.error(`\nLEAK CHECK FAILED (${leaks.length}); the fixtures were removed:`);
  leaks.slice(0, 40).forEach((x) => console.error(`  ${x}`));
  process.exit(1);
}
console.log('leak check: clean');
