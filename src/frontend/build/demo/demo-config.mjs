import fs from 'node:fs';

// what the demo data keeps, drops and renames; read by record.mjs and sanitize.mjs
// the names that identify the recorded cluster (registry, cluster, people, internal apps) are NOT here: this file is
// public. They are in a local, git-ignored file (PRIVATE_CONFIG_FILE, see loadPrivateConfig).

export const BACKEND_URL = process.env.DEMO_BACKEND_URL ?? 'http://localhost:5032/';

// raw = the backend's answers as they are (internal names): git-ignored (/tmp), never published
export const RAW_DIR = 'tmp/demo/raw';
export const FIXTURES_DIR = 'src/demo/fixtures';

// the fixture name of an api path: 'api/app-versions/latest' -> 'app-versions_latest' (as the demo router reads it)
export const fixtureNameOf = (apiPath) => apiPath.replace(/^api\//, '').replace(/\//g, '_');
// a digest as a file name ('sha256:ab..' -> 'sha256_ab..'), the same as the demo handlers build it
export const digestFileName = (digest) => digest.replace(/[^a-zA-Z0-9._-]/g, '_');

// a map fixture split in files ('<name>/index.json' = { shards }, '<name>/<n>.json' = part of the map) so the demo
// loads only the part of the key it is asked for; about this many bytes a part
export const SHARD_TARGET_BYTES = 256 * 1024;
// the part of a key: FNV-1a over the UTF-16 code units, the same as src/demo/data/demo-fixture-store.ts
export function shardOf(key, shards) {
  let hash = 0x811c9dc5;
  for (let i = 0; i < key.length; i++) {
    hash ^= key.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193) >>> 0;
  }
  return hash % shards;
}

// the keys of the home detail maps (the demo home handlers build them the same way)
export const homeKey = (...parts) => parts.join('|');

export const PRIVATE_CONFIG_FILE = process.env.DEMO_PRIVATE_CONFIG ?? 'tmp/demo/private-config.json';

// Trivy writes Docker Hub this way; registry maps usually say docker.io
export const REGISTRY_HOST_ALIASES = { 'docker.io': 'index.docker.io' };

// the namespaces the demo shows: every other one is left out. kube-system has only made-up records (the infra
// assessments of a self-managed control plane), added by the sanitizer
export const KEPT_NAMESPACES = ['trivy', 'test'];
export const MADE_UP_NAMESPACES = ['kube-system'];
export const isKeptNamespaceName = (ns, droppedNamespaces) =>
  KEPT_NAMESPACES.includes(ns) && !droppedNamespaces.includes(ns);

// in these namespaces only the resources whose name starts with one of the prefixes stay (well-known apps), and the
// images they run (none at the moment)
export const NAMESPACE_KEEP_PREFIXES = {};

// apps left out by name, for what they are (the ones left out for what their names say are in the private config):
// the elasticsearch exporter (monitoring) has no ELK to watch without it; netcounter is a stale service (of an old .NET
// monitoring sidecar)
export const DROPPED_NAME_PARTS = ['elasticsearch-exporter', 'elasticsearch_exporter', 'netcounter'];

// namespaces the home page is not recorded for (none): a namespace that keeps only some of its apps (above) is counted
// whole in the server's home answers, and the sanitizer then keeps only what its kept apps' images still show
export const HOME_SKIPPED_NAMESPACES = [];

// old reports (one per old ReplicaSet / Job): at most this many per workload, at least one active, picked at random
// (with this seed, so every run picks the same); a workload with no active report is dropped
export const MAX_REPORTS_PER_WORKLOAD = 3;
// SBOMs (grouped by image): at most this many digests per repository, the active ones first
export const MAX_DIGESTS_PER_REPOSITORY = 3;
export const RANDOM_SEED = 20261211;
// vulnerability history: the latest snapshots of an image (a snapshot is a whole report); its timeline keeps the same
export const HISTORY_SNAPSHOTS_PER_IMAGE = 5;

// the kinds a vulnerability report exists for: only these are trimmed / dropped by the "active" rule
export const WORKLOAD_KINDS = ['ReplicaSet', 'StatefulSet', 'DaemonSet', 'Job', 'CronJob', 'Pod', 'Deployment'];

// exposed secrets: every match is replaced by this, except on the images below (a public false positive, kept on purpose)
export const SECRET_PLACEHOLDER = '<secret redacted in the demo>';
export const SECRET_KEEP_IMAGES = ['azure-powershell'];

// the version the demo shows as its own
export const DEMO_VERSION = '2.0.0-beta.1-demo';

// scan on demand: the recorded scans (and their results) of these images stay; new scans are not available in the demo
export const SCAN_ON_DEMAND_KEEP_IMAGES = ['docker.io/valkey/valkey:latest'];

/**
 * The local part (JSON):
 * {
 *   "registryMappingsFile": "path of the image updates registry map (RepositoryMappings: Source -> Target)",
 *   "privateRegistry": "host of the private registry, rewritten to the public ones",
 *   "extraRegistryHosts": { "first path segment": "public host" },   // repositories the map does not cover
 *   "droppedNamespaces": ["..."],
 *   "renames": { "text": "replacement" },          // plain text, every string, longest first
 *   "droppedNameParts": ["..."],                    // a report / node whose name contains one is dropped
 *   "leakPatterns": ["regex", "..."]               // the run fails if a fixture still matches one (case-insensitive)
 * }
 */
export function loadPrivateConfig() {
  if (!fs.existsSync(PRIVATE_CONFIG_FILE)) {
    throw new Error(
      `missing ${PRIVATE_CONFIG_FILE} (the local, git-ignored part of the demo config; see demo-config.mjs)`,
    );
  }
  const config = JSON.parse(fs.readFileSync(PRIVATE_CONFIG_FILE, 'utf8'));
  return {
    ...config,
    droppedNamespaces: config.droppedNamespaces,
    droppedNameParts: [...config.droppedNameParts, ...DROPPED_NAME_PARTS],
    leakPatterns: config.leakPatterns.map((x) => new RegExp(x, 'i')),
  };
}

// cluster reports, trimmed to a readable demo: the persistent volumes (one report each, named by their claim's uid)
export const CLUSTER_CONFIG_AUDIT_KEEP = 10;
// the cluster roles the demo keeps (cluster RBAC assessments): only those Kubernetes itself comes with; nothing from charts
// or apps. A role not in the cluster any more is simply not there
export const CLUSTER_RBAC_KEEP = [
  'cluster-admin',
  'admin',
  'edit',
  'view',
  'system:node',
  'system:kube-scheduler',
  'system:kube-controller-manager',
  'system:controller:deployment-controller',
  'system:controller:job-controller',
  'system:controller:horizontal-pod-autoscaler',
  'system:aggregate-to-edit',
];

// the vulnerability history of an image is per namespace (its timeline, counts and status in the namespaces asked):
// the list is recorded for every choice of the kept namespaces (up to this many namespaces), keyed by them, sorted
export const HISTORY_NAMESPACE_CHOICES_MAX = 6;
export const namespacesKey = (namespaces) => [...namespaces].sort().join(',');
