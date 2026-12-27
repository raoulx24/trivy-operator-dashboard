# Configuration Reference

> **TL;DR** Everything is a **Helm value**; the chart turns each one into an environment variable for the pod. This page lists **every value of the chart** with its default, grouped by what it does, and says which ones you will really touch (a short list at the top). What the chart does not expose can be set through `extraEnvValues`. Defaults below are the ones of the 2.0 chart; where the application's own default is different, the page says so.

## The ones you will touch

| You want to... | Set |
|---|---|
| Open it with a real address | `ingress.hosts`, `ingress.tls`, `publicBaseUrl` |
| Protect it | `authentication.*`, `forwardedHeaders.knownNetworks` ([Authentication](Authentication)) |
| See fewer namespaces | `kubernetes.namespaceList` or `excludedNamespaceList` |
| Keep history on a good disk | `history.distributedCache.sidecar.pvc.storageClassName`, `size` |
| Use less memory | `watchers.resourceListPageSizes`, `enabledTrivyReports.*`, `resources` |
| Scan an image on demand | `scanOnDemand.enabled` and its namespace ([Scan On Demand](Scan-On-Demand)) |
| Run without internet | the switches under [Outbound calls](#outbound-calls-and-the-switches) ([Air-Gapped Clusters](Air-Gapped-Clusters)) |

## How values reach the application

- Each value becomes an environment variable, **upper case, with `__` for every level**: `watchers.redAfterSeconds` is `WATCHERS__REDAFTERSECONDS`. The backend reads them as its configuration (`Section:Key`).
- **`extraEnvValues`** adds your own variables, for settings the chart has no value for:

```yaml
extraEnvValues:
- name: ENDOFLIFE__PRODUCTMAPPINGS__WOLFI
  value: ""
```

- The application's `appsettings.json` has the same keys with its own defaults. It is meant for development; in production, use values.
- A value that is **empty** usually means "the application default" or "off", as each table says.
- Time units are in the name: `InMinutes`, `InSeconds`, `InHours`, `InDays`.

## Logging

| Value | Default | What it does |
|---|---|---|
| `logging.level` | `Information` | `Debug`, `Information`, `Warning`, `Error`. Raise to `Debug` temporarily when troubleshooting |

## Kubernetes access

| Value | Default | What it does |
|---|---|---|
| `kubernetes.useDefaultContext` | `true` | `true`: the default context only, with watchers and the in-memory cache. `false`: all contexts, **no watchers**, reports read on request, slower |
| `kubernetes.namespaceList` | empty | Comma-separated namespaces to watch; empty means all. One watcher per report kind **and namespace** |
| `kubernetes.excludedNamespaceList` | empty | Namespaces to ignore, filtered on the server. Wins over the list above |
| `kubernetes.kubeConfigSecretName`, `kubeConfigFileName`, `kubeConfigPath` | empty | A custom kubeconfig (experimental, see [Installation](Installation#a-kubeconfig-instead-of-the-service-account)) |

See [Watchers and Cache](Watchers-and-Cache#which-namespaces) for how the lists combine.

### Which reports are active

`enabledTrivyReports.*`, all `true`: `clusterComplianceReport`, `clusterConfigAuditReport`, `clusterInfraAssessmentReport`, `clusterRbacAssessmentReport`, `clusterSbomReport`, `clusterVulnerabilityReport`, `configAuditReport`, `exposedSecretReport`, `infraAssessmentReport`, `rbacAssessmentReport`, `sbomReport`, `vulnerabilityReport`.

A kind set to `false` gets **no watcher and no menu entries**, and its memory is saved. It also shows as inactive in **Settings → Trivy Reports States**, where each user can hide further sections for their own browser. These values replace the `kubernetes.trivyUse*Report` values of 1.9, which 2.0 ignores (see [Upgrading](Upgrading)).

### Reading reports from files (experimental)

`fileRepository.*`: instead of the API, read the reports Trivy Operator stores on its PVC.

| Value | Default | What it does |
|---|---|---|
| `fileRepository.enabled` | `false` | Turn it on |
| `fileRepository.pvcName` | `trivy-operator-pvc` | The PVC of Trivy Operator |
| `fileRepository.basePath` | `/var/lib/trivy-operator` | Where the PVC is mounted in the dashboard pod |
| `fileRepository.<kind>CrSubpath` | see the values file | The subfolder of each report kind; an **empty** one is not read |

As the values file says: set `affinity` so the pod lands next to the PVC, and run as the user Trivy uses (10000 at the time). **As of 2026-01-18 only the kinds with a non-empty subpath work** (issue 7). The chart turns it on only when `enabled`, `pvcName` and `basePath` are all set.

## Watchers

| Value | Default | What it does |
|---|---|---|
| `watchers.watchTimeoutInSeconds` | **`600`** | How long one watch request lasts before it is reopened. **The application's own default is 300**; the chart sets 600. It also sets the watchdog and liveness limits ([Watchers and Cache](Watchers-and-Cache#the-watchdog-and-the-probes)) |
| `watchers.filterWatchersWithNoActivity` | `true` | Hide green watchers that never had an event |
| `watchers.maxConcurrentInitialLists` | `2` | How many first lists run at the same time |
| `watchers.resourceListPageSize` | `100` | Objects per page of the first list |
| `watchers.resourceListPageSizes` | `SbomReport: 20` | Page size per report kind, for the big ones. Lower it to lower the start-up memory peak |
| `watchers.retryBaseDelaySeconds`, `retryMaxDelaySeconds` | `1`, `60` | The backoff after a failure (exponential, with jitter) |
| `watchers.permanentFailureRetrySeconds` | `300` | The fixed retry for 403 and 404 |
| `watchers.redAfterConsecutiveFailures`, `redAfterSeconds` | `5`, `300` | When a failing watcher turns red (first one reached) |

## History

Needs Redis or Valkey. With `history.enabled: false` the chart sets **neither the connection string nor the sidecar**, which also removes [Scan On Demand](Scan-On-Demand), because it keeps its results there.

| Value | Default | What it does |
|---|---|---|
| `history.enabled` | `true` | History on or off |
| `history.retention.runIntervalInMinutes` | `360` | How often the retention job runs (minimum 1) |
| `history.retention.keepDays` | `14` | Days of history kept (minimum 1, a lower value stops the app at startup). Also the window of the history widgets |
| `history.retention.keepLast` | `2` | Snapshots always kept per image, whatever their age (minimum 2, a lower value stops the app at startup) |
| `history.retention.deleteStaleImagesAfterDays` | `3` | An image with no vulnerability report loses all its history after this (0 to `keepDays`). `0` deletes at once, which can hit an active image while Trivy Operator rescans it |
| `history.distributedCache.connectionString` | `localhost:6379,ssl=False,abortConnect=False` | The Redis/Valkey connection. Stored in the chart's secret |
| `history.distributedCache.retryOptions.maxRetries`, `initialDelay`, `maxDelay` | `5`, `50ms`, `1s` | Retries of a failed Redis call |
| `history.distributedCache.sidecar.enabled` | `true` | Run Valkey as a sidecar of the pod |
| `...sidecar.image.name`, `tag` | `valkey/valkey`, `7.2` | Its image |
| `...sidecar.pvc.storageClassName` | **`managed-csi-premium`** | **An Azure class.** On any other cluster the PVC stays pending: set your own |
| `...sidecar.pvc.accessModes`, `size` | `ReadWriteOnce`, `10Gi` | Its volume |
| `...sidecar.securityContext` | non-root 1000, read-only root, no capabilities | Its hardening |

The sidecar is the recommended setup: it listens only inside the pod, adds under 10 MB of memory, and about 1000 snapshots take roughly 15 MB. A PVC is required for persistence; block storage is recommended (NFS-like systems were not validated), about 50 IOPS is enough. Tested with Redis 7.2, Valkey 7.2 and Valkey 9; TLS and clusters are supported but less tested. See [History](History) and [History Internals](History-Internals).

<details>
<summary>Redis/Valkey ACL (candidate for 2.0)</summary>

The 1.9 ACL (`vr:{*}:*:*`, `vr-unprocessed:{*}:*:*`, `vr:namespaces`) is **not** the 2.0 layout. Derived from the code of the stores, the 2.0 dashboard uses these keys:

| Keys | Used by |
|---|---|
| `vr:{<digest>}:<hash>` (hashes), `vr:digests` (set), `vr:digests:firstSeenAt` | History |
| `fv:{<cve|package>}` (hashes), `fv:changes` (sorted set), `fv:startedAt` | Fix tracking (Home widgets) |
| `dl:digests` | Digest lifetimes (the builds of a tag) |
| `sod:scan:*`, `sod:scans`, `sod:result:{<digest>}`, `sod:result:{<digest>}:scans` | Scan On Demand |
| `persistence:migrations` | The migration marker |

and these commands: `GET`, `SET`, `DEL`, `EXISTS`, `EXPIRE`, `TTL`, `HGET`, `HSET`, `HGETALL`, `HDEL`, `HEXISTS`, `SADD`, `SREM`, `SMEMBERS`, `SISMEMBER`, `ZADD`, `ZREM`, `ZRANGEBYSCORE`, `SCAN`, `PING`, and `MULTI`/`EXEC`/`WATCH` for the transactions. The client library also sends its own handshake commands when it connects.

```
ACL SETUSER yourappuser on >yourpassword \
  ~vr:* ~fv:* ~dl:* ~sod:* ~persistence:migrations \
  +get +set +del +exists +expire +ttl +pttl \
  +hget +hset +hgetall +hdel +hexists \
  +sadd +srem +smembers +sismember \
  +zadd +zrem +zrangebyscore \
  +scan +ping +multi +exec +watch +unwatch +discard \
  +echo +info +client +select
```

**This is a starting point, not a tested ACL.** It was derived from the code and **not run** against a restricted user. Start the dashboard with it against a test Valkey and watch for `NOPERM` in the Valkey log and in the dashboard log; add what is missing. A pre-2.0 data set also has `vr:namespaces` and `vr-unprocessed:*`, which only the one-time migration reads. The sidecar (reachable only from inside the pod) needs none of this.
</details>

### Digest lifetimes

| Value | Default | What it does |
|---|---|---|
| `digestLifetimes.retentionInDays` | `60` | How long the first-seen / last-seen record of a digest is kept. Feeds *Rebuilds*, *Oldest running images* and the "Running N days" tag |
| `digestLifetimes.retentionRunIntervalInMinutes` | `60` | How often the cleanup runs |

## Public address, CORS and forwarded headers

| Value | Default | What it does |
|---|---|---|
| `publicBaseUrl` | empty | The address the browser uses, e.g. `https://trivy.example.com` or `https://example.com/my-path`. Empty: taken from the `X-Forwarded-Proto/-Host/-Prefix` headers. **Recommended with authentication** |
| `cors.allowedOrigins` | empty | Origins allowed to call the API from another origin, comma separated. Empty: same origin only (the usual case) |
| `forwardedHeaders.knownNetworks` | empty | CIDRs allowed to set `X-Forwarded-*` (your ingress controller), e.g. `10.244.0.0/16` |
| `forwardedHeaders.knownProxies` | empty | The same, as IP addresses |

> **Set the known networks.** With both lists empty, anybody who reaches the pod directly can fake the client IP, scheme, host and path prefix. See [Security Model](Security-Model).

## Authentication

Off by default. The behaviour is in [Authentication](Authentication) and [OIDC and Sessions](OIDC-and-Sessions).

| Value | Default | What it does |
|---|---|---|
| `authentication.enabled` | `false` | Sign-in with OIDC |
| `authentication.oidc.preset` | `Generic` | `Generic`, `Entra`, `Adfs`, `Keycloak`: the claim defaults |
| `authentication.oidc.authority` | empty | **Required** when enabled, e.g. `https://login.microsoftonline.com/<tenant>/v2.0` |
| `authentication.oidc.clientId` | empty | **Required** when enabled |
| `authentication.oidc.clientSecret` | empty | Stored in the chart's secret; ignored when `existingSecret` is set |
| `authentication.oidc.existingSecret`, `existingSecretKey` | empty, `client-secret` | **Recommended:** an existing secret holding the client secret |
| `authentication.oidc.scopes` | `openid profile email` | Space separated |
| `authentication.oidc.nameClaimType`, `roleClaimType`, `groupsClaimType` | empty | Empty: from the preset |
| `authentication.oidc.getClaimsFromUserInfoEndpoint` | empty | `""`, `"true"`, `"false"`; empty: from the preset |
| `authentication.oidc.requireHttpsMetadata` | `true` | Require HTTPS for the provider's metadata. Turn off only for a local test server |
| `authentication.session.idleTimeoutMinutes` | `60` | Sliding idle timeout |
| `authentication.session.absoluteTimeoutHours` | `12` | Hard limit from sign-in. The idle timeout must not exceed it, or the start fails |

Register `<public base url>/signin-oidc` and `<public base url>/signout-callback-oidc` at the provider.

## Scan On Demand

Off by default. See [Scan On Demand](Scan-On-Demand) and [Internals](Scan-On-Demand-Internals). The chart **does not create the namespace**.

| Value | Default | What it does |
|---|---|---|
| `scanOnDemand.enabled` | `false` | The feature |
| `scanOnDemand.namespaceName` | `trivy-scans` | The reserved namespace of the scan pods (excluded from the main watchers) |
| `scanOnDemand.serviceAccountName` | empty | Empty: the namespace's default service account |
| `scanOnDemand.imagePullSecretName` | empty | A pull secret that **exists in the namespace** |
| `scanOnDemand.initContainerImage`, `initContainerCommand` | `registry.k8s.io/pause:3.10`, `[]` | The never-ending init container. Empty command for pause; e.g. `["tail","-f","/dev/null"]` for alpine |
| `scanOnDemand.allowedReportTypes` | `VulnerabilityReport,ExposedSecretReport,SbomReport` | Report kinds a scan may wait for |
| `scanOnDemand.registryAllowList`, `registryDenyList` | empty | Registry hosts a user may scan; empty allow list: all. Deny wins |
| `scanOnDemand.scanTimeoutSeconds` | `900` | A scan that takes longer fails |
| `scanOnDemand.reportsGracePeriodSeconds` | `30` | How long to wait for the other report kinds after the first |
| `scanOnDemand.resultTtlHours` | `168` | How long a result is kept |
| `scanOnDemand.maxConcurrentScans`, `maxQueuedScans` | `3`, `20` | Parallel scans, and the queue behind them |
| `scanOnDemand.pollIntervalSeconds` | `5` | How often the runner looks at its scans |
| `scanOnDemand.rbac.create` | `true` | A Role and RoleBinding in that namespace: pods create, get, list, delete |

## Image Updates

On by default. See [Image Updates](Image-Updates) and [Internals](Image-Updates-Internals).

| Value | Default | What it does |
|---|---|---|
| `imageUpdates.enabled` | `true` | The feature |
| `imageUpdates.processingIntervalInSeconds` | `60` | How often the job wakes up |
| `imageUpdates.tagDigestTtlInMinutes` | `360` | How long the digest of a tag is trusted |
| `imageUpdates.floatingTagDigestTtlInMinutes` | `60` | The same for floating tags (`latest`, `3`), which move |
| `imageUpdates.tagListTtlInMinutes` | `1440` | How long a repository's tag list is kept |
| `imageUpdates.errorTtlInMinutes` | `30` | When a failed check is tried again |
| `imageUpdates.requestTimeoutInSeconds` | `30` | Per registry request |
| `imageUpdates.maxConcurrentRequests`, `maxConcurrentRequestsPerRegistry` | `4`, `2` | Parallel requests overall and per registry |
| `imageUpdates.maxTagsPerRepository` | `10000` | A repository with more tags is cut off here |
| `imageUpdates.maxRequestsPerTick` | `200` | Requests started per wake-up |
| `imageUpdates.subjectGraceInMinutes` | `120` | How long an image that is no longer running stays a subject |
| `imageUpdates.registryAllowList`, `registryDenyList` | empty | Registry hosts to check, exact or with a leading wildcard (`*.azurecr.io`), applied to the **source** registry; empty allow list: all. Deny wins |
| `imageUpdates.registriesPath` | `/opt/tod/registries` | Where the mappings configmap (`mappings.json`) is mounted |
| `imageUpdates.credentialsPath` | `/opt/tod/creds` | Where the credentials secret is mounted; every file is read as a `.dockerconfigjson` |
| `imageUpdates.credentialsSecretName` | `regcred` | An existing docker-config secret. Empty: not mounted. The pod starts without it |
| `imageUpdates.registryMappings` | `{}` | Source registry → target (`host[/path prefix]`), e.g. `docker.io: harbor.local/v2/dockerhub-proxy` |
| `imageUpdates.repositoryMappings` | `{}` | `name -> { Source, Target }`, added to or overriding the built-in ones |

## CVE enrichment, CVE details and end of life

All on by default; the behaviour is in [CVE Enrichment and End of Life](CVE-Enrichment-and-End-of-Life).

| Value | Default |
|---|---|
| `cveEnrichment.enabled` | `true` |
| `cveEnrichment.housekeepingIntervalInSeconds` | `300` |
| `cveEnrichment.kev.enabled` | `true` |
| `cveEnrichment.kev.url` | `https://www.cisa.gov/sites/default/files/feeds/known_exploited_vulnerabilities.json` |
| `cveEnrichment.kev.processingIntervalInSeconds`, `refreshIntervalInMinutes`, `errorTtlInMinutes`, `requestTimeoutInSeconds` | `60`, `360`, `15`, `60` |
| `cveEnrichment.epss.enabled` | `true` |
| `cveEnrichment.epss.baseUrl` | `https://api.first.org/data/v1` |
| `cveEnrichment.epss.processingIntervalInSeconds`, `entryTtlInMinutes`, `batchSize`, `errorTtlInMinutes`, `requestTimeoutInSeconds` | `60`, `1440`, `100`, `15`, `30` |
| `cveEnrichment.euvd.enabled` | `true` |
| `cveEnrichment.euvd.baseUrl` | `https://euvdservices.enisa.europa.eu/api` |
| `cveEnrichment.euvd.processingIntervalInSeconds`, `refreshIntervalInMinutes`, `pageSize`, `errorTtlInMinutes`, `requestTimeoutInSeconds` | `60`, `360`, `100`, `15`, `30` |
| `cveDetails.enabled` | `true` |
| `cveDetails.provider` | `CveOrg` (or `Nvd`) |
| `cveDetails.allowAnyCve` | `true` (the application's own default is `false`) |
| `cveDetails.cveOrg.baseUrl`, `requestTimeoutInSeconds` | `https://cveawg.mitre.org/api/cve`, `30` |
| `cveDetails.nvd.baseUrl`, `requestTimeoutInSeconds` | `https://services.nvd.nist.gov/rest/json/cves/2.0`, `30` |
| `cveDetails.nvd.apiKey`, `existingSecret`, `existingSecretKey` | empty, empty, `api-key` (prefer the existing secret) |
| `advisoryDetails.enabled` | `true` |
| `advisoryDetails.allowAnyId` | `false` |
| `advisoryDetails.osv.baseUrl`, `requestTimeoutInSeconds` | `https://api.osv.dev/v1/vulns`, `30` |
| `endOfLife.enabled` | `true` |
| `endOfLife.baseUrl` | `https://endoflife.date/api/v1` |
| `endOfLife.processingIntervalInSeconds`, `productTtlInMinutes`, `notFoundTtlInMinutes`, `errorTtlInMinutes`, `requestTimeoutInSeconds` | `60`, `1440`, `1440`, `15`, `30` |

## Outbound calls and the switches

| Service | Used by | Switch off with |
|---|---|---|
| `api.github.com` | The version check on the About page | `gitHub.serverCheckForUpdates: false` (interval: `gitHub.checkForUpdatesIntervalInMinutes`, default `360`, also used for a value under 1) |
| `endoflife.date` | End of life | `endOfLife.enabled` |
| `www.cisa.gov`, `api.first.org`, `euvdservices.enisa.europa.eu` | CVE enrichment | `cveEnrichment.enabled` (or each source) |
| `cveawg.mitre.org` or `services.nvd.nist.gov` | CVE details | `cveDetails.enabled` |
| `api.osv.dev` | Advisory details (ids that are not CVEs) | `advisoryDetails.enabled` |
| The registries of your images | Image updates | `imageUpdates.enabled` |

For an **air-gapped cluster** switch off all six; or point the `baseUrl`s at an internal mirror. See [Air-Gapped Clusters](Air-Gapped-Clusters).

## Observability

| Value | Default | What it does |
|---|---|---|
| `openTelemetry.enabled` | `false` | Metrics and traces on or off |
| `openTelemetry.otelEndpoint` | empty | An OTLP endpoint |
| `openTelemetry.otelProtocol` | `grpc` | The OTLP protocol |
| `openTelemetry.consoleEnabled` | `false` | Also print to the console |
| `openTelemetry.aspNetCoreInstrumentationEnabled`, `runtimeInstrumentationEnabled` | `true`, `true` | The built-in instrumentations |
| `openTelemetry.prometheusExporterPort` | empty (`8901` suggested) | A Prometheus scrape port. When set, the Service also publishes it and gets the `prometheus.io/*` annotations. **Not behind sign-in** |

See [Observability](Observability).

## Small internals

| Value | Default | What it does |
|---|---|---|
| `queues.capacity` | `100` | The size of each kind's event queue; when full, the watcher waits (back pressure) |
| `inMemoryCache.expireInMinutes` | `10` | **Looks ineffective**: the application reads only per-slice values (`INMEMORYCACHE__NAMESPACES__EXPIREINMINUTES`, ...). See [Watchers and Cache](Watchers-and-Cache#the-other-caches) |
| `fileExport.tempFolder` | empty | The temp folder of exported files. Empty: the system's |

## The pod and the chart

| Value | Default | What it does |
|---|---|---|
| `replicaCount` | `1` | **Keep 1.** Cache, sessions, alerts and scan processing are per pod |
| `image.repository`, `tag`, `pullPolicy` | `ghcr.io/raoulx24/trivy-operator-dashboard`, `"1.9.0"`, `Always` | The image. **The tag in the 2.0 branch is still 1.9.0**: set it explicitly |
| `imagePullSecrets`, `nameOverride`, `fullnameOverride` | empty | Standard |
| `serviceAccount.create`, `annotations`, `name` | `true`, `{}`, empty | The service account |
| `clusterRbac.create` | `true` | The read-only ClusterRole and binding ([Security Model](Security-Model#what-it-can-touch-in-the-cluster)) |
| `podAnnotations`, `podLabels` | none, two `app.kubernetes.io/*` labels | Standard |
| `podSecurityContext` | `fsGroup: 1000` | |
| `securityContext` | non-root 1000, read-only root, all capabilities dropped | |
| `service.type`, `service.port` | `ClusterIP`, `8900` | |
| `ingress.enabled` | **`true`** | **On by default**, host `chart-example.local`, class `nginx`. Set your host and TLS, or turn it off |
| `ingress.className`, `annotations`, `labels`, `hosts`, `tls` | `nginx`, `{}`, `{}`, one example host, `[]` | Standard |
| `resources` | `{}` | None by default. The values file *advises* requests 100m / 384Mi and limits 1000m / 384Mi; see [Sizing](Sizing) before you take them |
| `startupProbe`, `livenessProbe`, `readinessProbe` | `/healthz/ready` every 10 s (30 failures), `/healthz/live` every 30 s, `/healthz/ready` every 30 s | See [Watchers and Cache](Watchers-and-Cache#the-watchdog-and-the-probes) |
| `nodeSelector`, `tolerations`, `affinity` | empty | Standard |

## Settings the chart does not expose

Set these through `extraEnvValues` (the standard .NET environment binding: `__` is the section separator).

| Environment variable | What it does |
|---|---|
| `ENDOFLIFE__PRODUCTMAPPINGS__<FAMILY>` | Map an OS family to an endoflife.date product; an empty value disables a default mapping |
| `ENDOFLIFE__PRODUCTMAPPINGSFILE` | A JSON file of mappings, merged over the shipped ones |
| `INMEMORYCACHE__NAMESPACES__EXPIREINMINUTES` and the other slices | The idle and max age of the on-request caches |
| `DETAILS__GRACEINHOURS`, `HOUSEKEEPINGINTERVALINSECONDS`, `FIXEDVERSIONHISTORYGRACEINHOURS`, `TOUCHREFRESHINSECONDS` | The housekeeping of the shared details |

## See also

- [Installation](Installation), [Upgrading](Upgrading)
- [Security Model](Security-Model), [Troubleshooting](Troubleshooting)
- The full commented file: [values.yaml](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/deploy/helm/trivy-operator-dashboard/values.yaml)

*Compared with the 2.0 chart: every value of `values.yaml` and its environment variable in `deployment.yaml` (all values are used by a template), and the application defaults where they differ. Rendered with helm 3.17.4 (default values, and with history off, Scan On Demand on, authentication on, the file repository on and the ingress off): lint passes, no template errors. Not installed on a cluster.*
