# Configuration

All settings are Helm values. The complete, commented list is [values.yaml](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/deploy/helm/trivy-operator-dashboard/values.yaml); this page explains the ones you are most likely to touch. Each value is passed to the backend as an environment variable (`Section:Key` becomes `SECTION__KEY`).

> **Extra settings.** Anything the chart does not expose can be set with `extraEnvValues`:
> ```yaml
> extraEnvValues:
> - name: SECTION__KEY
>   value: "value"
> ```
> The backend's `appsettings.json` has the same keys, but it is meant for development, not for production configuration.

## Kubernetes

| Value | Description |
|---|---|
| `kubernetes.useDefaultContext` | `true` (default): use only the default context and run the watchers (cache active). `false`: all contexts, no watchers, slower requests |
| `kubernetes.namespaceList` | Comma-separated namespaces to read. Setting it disables the namespaces watcher (so `watch` on namespaces is not needed) |
| `kubernetes.excludedNamespaceList` | Comma-separated namespaces to ignore |
| `kubernetes.kubeConfigSecretName`, `kubeConfigFileName`, `kubeConfigPath` | A custom kubeconfig (experimental, see [Installation](Installation#a-custom-kubeconfig-experimental)) |

### Which reports are active

`enabledTrivyReports.*` turns each Trivy report kind on or off in the backend (for example `vulnerabilityReport`, `clusterConfigAuditReport`). A kind disabled in the backend is also shown as inactive in **Settings → Trivy Reports States**. There, each user can also hide report sections for their own browser (for example if you never use Config Audit).

### Watchers

The `watchers` section tunes how reports are read and retried:

| Value | Description |
|---|---|
| `watchTimeoutInSeconds` | timeout of one watch request |
| `maxConcurrentInitialLists` | how many initial lists run at the same time |
| `resourceListPageSize`, `resourceListPageSizes` | page size of the initial list; a per-report-type map for big objects (default `SbomReport: 20`) |
| `retryBaseDelaySeconds`, `retryMaxDelaySeconds`, `permanentFailureRetrySeconds` | retry delays after a failure |
| `redAfterConsecutiveFailures`, `redAfterSeconds` | when a watcher turns red on the **Watcher Status** page |
| `filterWatchersWithNoActivity` | hide the watchers with no activity |

## History

History keeps snapshots of every vulnerability report, so you can see how CVEs change over time. It needs Redis or Valkey.

| Value | Description |
|---|---|
| `history.enabled` | turns history on (default `true`) |
| `history.retention.runIntervalInMinutes` | how often the retention job runs |
| `history.retention.keepDays` | days of history to keep (minimum 1) |
| `history.retention.keepLast` | snapshots always kept per image, whatever their age (minimum 2) |
| `history.retention.deleteStaleImagesAfterDays` | an image without a vulnerability report ("stale") loses its whole history when last seen longer ago than this. Clamped to 0..`keepDays`. `0` deletes at once, which can also hit an active image while Trivy Operator rescans it |
| `history.distributedCache.connectionString` | Redis/Valkey connection string |
| `history.distributedCache.sidecar.*` | deploy Valkey as a sidecar (image, PVC, security context) |

**The sidecar is the recommended setup.** In typical environments it adds under 10 MB of memory, and about 1000 snapshots take roughly 15 MB. CVE payloads are Brotli-compressed, and growth is bounded by `keepDays` and `keepLast`.

- The bundled Valkey is reachable only from inside the pod, runs as non-root with all capabilities dropped, and has a read-only root filesystem.
- With the sidecar a **PVC is required** for persistence. Block storage is recommended; NFS-like file systems were not validated. About 50 IOPS is enough for most installations.
- Tested with Redis 7.2, Valkey 7.2 and Valkey 9. Redis, TLS connections and Redis/Valkey clusters are supported but less tested than standalone Valkey. An existing instance can be reused instead of the sidecar.
- With `history.enabled: false`, the chart sets neither the connection string nor the sidecar, which also affects [Scan On Demand](Scan-On-Demand), because it stores its results in the same Redis/Valkey.

A retention service removes old snapshots per image digest within a namespace. Snapshots newer than `keepDays` are always kept; older ones go, except that at least `keepLast` snapshots remain so a comparison is always possible.

<details>
<summary>Redis/Valkey ACL needed by the dashboard</summary>

| Purpose | Commands | Key patterns |
|---|---|---|
| Read/write snapshots | `HGET`, `HSET` | `vr:{*}:*:*` |
| Read/write unprocessed snapshots | `HGET`, `HSET` | `vr-unprocessed:{*}:*:*` |
| Manage the namespace set | `SMEMBERS`, `SADD`, `SREM` | `vr:namespaces` |
| TTL | `EXPIRE` | all of the above |
| Scanning | `SCAN` | all of the above |

```
ACL SETUSER yourappuser on >yourpassword \
  +HGET +HSET \
  +SMEMBERS +SADD +SREM \
  +SCAN +EXPIRE \
  ~vr:{*}:*:* \
  ~vr-unprocessed:{*}:*:* \
  ~vr:namespaces \
  -@admin -@dangerous -@scripting -@slow -@pubsub -@connection
```

This matrix covers history only; scan on demand stores its own keys, so an ACL that restricts keys would need those too (not covered here).
</details>

### How snapshots are made

Every Trivy scan is compared with the previous snapshot of the same image digest in the same namespace. The comparison key is **severity + CVE + resource name + installed version**.

- If the key set changed, a new snapshot is created, and the CVE deltas (added and removed, by severity) are computed against the one before it.
- If only the extended fields changed (fixed version, score), the existing snapshot is updated.
- If nothing changed, only the "last seen" time moves.

Duplicate entries for the same key (an observed Trivy Operator behaviour) are collapsed before the comparison, so displayed severity totals can occasionally differ slightly from the raw scan.

### Alerting on new CVEs

Every new snapshot increments `trivyoperatordashboard_history_cve_changes_count_cves_total` (labels include `change_type`, `severity`, `namespace_name`). A Prometheus rule that fires when a high or critical CVE is added:

```yaml
groups:
- name: trivy-operator-dashboard-alerts
  rules:
  - alert: TrivyNewHighOrCriticalCVEs
    expr: |
      trivyoperatordashboard_history_cve_changes_count_cves_total{
        change_type="added",
        severity=~"high|critical"
      } > 0
    for: 0m
    labels:
      severity: warning
    annotations:
      summary: "New high/critical CVEs detected"
      description: "A new high or critical CVE was added in namespace {{ $labels.namespace_name }} (severity={{ $labels.severity }})."
```

## Public address, CORS and forwarded headers

These apply with authentication on or off.

| Value | Description |
|---|---|
| `publicBaseUrl` | The address the browser uses, for example `https://trivy.example.com` or `https://example.com/my-path`. Empty: taken from the `X-Forwarded-Proto/-Host/-Prefix` headers. Recommended with authentication |
| `cors.allowedOrigins` | Origins allowed to call the API from another origin. Empty (usual case): same origin only |
| `forwardedHeaders.knownNetworks` | CIDRs allowed to set `X-Forwarded-*` (your ingress controller), for example `10.244.0.0/16` |
| `forwardedHeaders.knownProxies` | the same, as IP addresses |

> **Set the known networks.** With both lists empty, anyone who can reach the pod directly (from inside the cluster, past the ingress) can fake the client IP, scheme, host and path prefix. With authentication on, set `knownNetworks` to the ingress controller's pod CIDR.

## Authentication

See [Authentication OIDC](Authentication-OIDC). Off by default.

## Scan on demand

See [Scan On Demand](Scan-On-Demand). Off by default.

## Image updates

See [Image Updates](Image-Updates). On by default.

## CVE details and enrichment

| Value | Description |
|---|---|
| `cveDetails.enabled` | the CVE details dialog |
| `cveDetails.provider` | `CveOrg` (default) or `Nvd` |
| `cveDetails.allowAnyCve` | also allow looking up CVEs that are not in your reports |
| `cveDetails.nvd.apiKey` / `existingSecret` | optional NVD API key; prefer an existing secret |
| `cveEnrichment.enabled` | enrich CVEs with exploitation and prediction data |
| `cveEnrichment.kev.*` | CISA Known Exploited Vulnerabilities (a CVE being exploited in the wild) |
| `cveEnrichment.epss.*` | FIRST EPSS (the estimated probability of exploitation) |
| `cveEnrichment.euvd.*` | ENISA EU vulnerability database |

Each source has its own `enabled`, intervals, cache lifetimes and timeout.

## End of life

`endOfLife.*` fetches the support status of the products behind your images (operating systems, runtimes) from [endoflife.date](https://endoflife.date). Switch it off with `endOfLife.enabled: false`.

## Version check

`gitHub.serverCheckForUpdates` makes the backend poll GitHub for a newer release (every `gitHub.checkForUpdatesIntervalInMinutes`), shown on the **About** page.

## Outbound calls

By default the pod calls these public services:

| Service | Used by |
|---|---|
| `api.github.com` | version check |
| `endoflife.date` | end of life |
| `www.cisa.gov` | CVE enrichment (KEV) |
| `api.first.org` | CVE enrichment (EPSS) |
| `euvdservices.enisa.europa.eu` | CVE enrichment (EUVD) |
| `cveawg.mitre.org` | CVE details (or `services.nvd.nist.gov` with the NVD provider) |
| the container registries of your images | [Image Updates](Image-Updates) |

For an **air-gapped cluster**, switch off `gitHub.serverCheckForUpdates`, `endOfLife.enabled`, `cveEnrichment.enabled`, `cveDetails.enabled` and `imageUpdates.enabled`.

## Everything else

| Value | Description |
|---|---|
| `replicaCount` | keep `1`: the application is single-instance (cache, sessions and scan processing are per pod) |
| `digestLifetimes.*` | retention of the digest bookkeeping (`retentionInDays`, `retentionRunIntervalInMinutes`) |
| `queues.capacity` | capacity of the internal queues |
| `inMemoryCache.expireInMinutes` | expiry of the in-memory cache |
| `fileExport.tempFolder` | temp folder for exported files (empty: default) |
| `service`, `ingress`, `resources`, `nodeSelector`, `tolerations`, `affinity`, probes | standard chart settings |
| `serviceAccount.*`, `clusterRbac.create` | the service account, and whether the chart creates the read-only `ClusterRole` |
| `podSecurityContext`, `securityContext` | defaults: non-root user 1000, read-only root filesystem, all capabilities dropped |
