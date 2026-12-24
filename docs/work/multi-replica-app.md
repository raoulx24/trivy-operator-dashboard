# Running the app with more than one replica

Status: **not supported**. The app is designed and documented as a single instance. This page gathers, from the docs and the code, what would happen with `replicaCount > 1`, and which metrics would be duplicated. Written 2026-12-10 on `release/2.0.0`. Nothing here was run on a cluster: items marked *inferred* are reasoned from the code; items marked *verified* were read in the code or the chart.

## 1. What the docs say today

| Where | Statement |
|---|---|
| `docs/wiki/Home.md:39` | single-instance application: keep `replicaCount: 1` |
| `docs/wiki/Configuration.md:187` | keep `1`: cache, sessions and scan processing are per pod |
| `docs/wiki/Authentication-OIDC.md:26,99` | more than one replica is not supported (needs a shared key ring and session store) |
| `docs/work/oidc-authentication.md:38-39` | multi-instance needs a shared key ring, a shared session store, and SignalR sticky sessions or a backplane |
| `docs/work/scan-on-demand.md:36`, `docs/wiki/Scan-On-Demand.md:37` | a single replica: two would process the same scans |
| `docs/install-doc.md:170` | sign-in cookie keys in an `emptyDir`, sessions in memory: single instance |
| `docs/work/feature-multi-context-notes.md:63` | reconciliation in-process on a timer; the dashboard stays one app |
| `docs/initial-product-specs/existing-system-map.md:64-72,397,655` | `Recreate` with one replica; no lock around migrations; "single replica everywhere, by design" |
| `docs/initial-product-specs/upgrading.md:45` | no lock around migrations; `Recreate` keeps old and new pods apart |
| `docs/initial-product-specs/grading.md:68,133` | single instance is a conscious trade-off, and load-bearing everywhere |
| `deploy/helm/.../templates/deployment.yaml:12-13,457-459` | `strategy: Recreate`; the key ring `emptyDir` comment says multi-instance would need a shared store |
| `docs/initial-product-specs/architecture.md:469` | single instance is assumed by sessions, the scan runner, the migrator and all in-memory state |

Code comments say the same: `OnDemandScanRunnerHostedService.cs:26` ("single replica only"), `AuthenticationServiceRegistrationExtensions` (in-memory sessions), the migration runner (no lock).

Note: `replicaCount` is a plain Helm value (`values.yaml:255`, `deployment.yaml:8`). Nothing stops a user from setting it to 2: there is no `fail`, no schema check, no PodDisruptionBudget or anti-affinity.

## 2. What would happen, by area

### 2.1 Chart and storage (verified)

- **The Valkey sidecar is per pod.** It binds to `127.0.0.1` inside the pod (`deployment.yaml:438-446`). Each replica would talk to its *own* Valkey, so history, fixed-version history, digest lifetimes, scan state and scan results are split per replica. A browser is load-balanced between replicas, so it would see different history on each request.
- **The PVC is one claim, `ReadWriteOnce`** (`pvc-dc.yaml`, `values.yaml:69`), mounted by the deployment. With `Recreate` and one claim, a second replica on another node stays `Pending` (or `ContainerCreating`) on the volume; on the same node it would mount the *same* RDB directory in a second Valkey process, and both would write `/data/dump.rdb` (*inferred*: corruption or lost writes, not a supported setup).
- **A shared external Redis/Valkey** (`history.distributedCache.sidecar.enabled: false`, own connection string) removes the split. It does not remove the other problems below.
- **`Recreate` strategy** means that even with replicas, every upgrade takes all of them down at once.
- **Liveness is per pod** (`/healthz/live`, watcher events); readiness is a stub that is always healthy (`WatchersReadinessHealthCheck.cs:11`). A new replica would receive traffic before its watchers have listed, so it would answer with empty or partial data for the first minutes (*inferred*; true today for the single pod too, but there is no other replica to hide it).

### 2.2 In-memory report data (verified design, *inferred* effects)

- Every replica runs its own watchers and re-lists every report CR from the Kubernetes API. API-server load and **memory** are multiplied by N. The memory budget is already tight (~500 MB, SBOMs are large; see the project's memory notes).
- Replicas are eventually equal, but never in lockstep: two requests a second apart can return different data (watch lag, different start times, different Flush moments after a 410).
- The Home page, image overview, image updates results, CVE enrichment caches, end-of-life caches, the GitHub release cache, alerts and the job status are all in memory per replica. Alerts and the Watcher Status / jobs page show only the state of the replica that answered.
- **Watcher recreate** (`POST /api/watcher-status/recreate`) acts on one replica only.
- Each replica **downloads every enrichment feed** (KEV, EPSS, EUVD, CVE.org or NVD, endoflife.date, GitHub) and calls the registries for image updates: egress and rate-limit usage times N. Registries and NVD rate limits can then trip earlier (*inferred*).

### 2.3 History, digest lifetimes, fixed versions (Redis)

Each replica processes every VulnerabilityReport event and writes to Redis (if the Redis is shared).

- Delicate writes use optimistic transactions (`CreateTransaction` + `AddCondition`) in the history store, the fixed-version store, the digest lifetimes store and the scan store, so some races are handled. There is **no Lua and no distributed lock** (`existing-system-map.md:384`). Most other writes are plain or batched.
- *Inferred*: two replicas working on the same digest at the same moment do the same work twice; a lost optimistic transaction is retried or swallowed depending on the store; a new snapshot is upserted directly (not under a condition), so two replicas with slightly different views of a CR could create different snapshot sequences. Not tested.
- **Housekeeping and retention jobs run N times**: history retention (hourly, `Parallel.ForEachAsync` over digests), fixed-version housekeeping, digest lifetimes retention, details housekeeping (this one is in memory, so it is not shared work). The Redis ones are idempotent deletes, but they are N times the `SCAN MATCH` load (`GetSnapshotIndexesAsync` already scans the whole keyspace per event).
- **Migrations:** `PersistenceMigrationRunner` has no lock. Two pods starting together would both see the migration "not Finished" and both run it. The 2.0 `VulnerabilityReportsHistoryV2Migration` re-keys snapshots and then **deletes the old keys**: concurrent runs can lose data (*inferred*). `Recreate` is what protects against this today; a `RollingUpdate` or a scale-up during a first start with new migrations would not.
- **History metric / refresher spin** (existing risk 1 in `existing-system-map.md`): with several replicas a Redis outage stalls the VulnerabilityReport pipeline of every replica at the same time.

### 2.4 Scan on Demand (verified in code)

The state (scans, results) is in Redis, but the runner and its helpers are per pod:

- **Two runners process the same Pending/Running scans.** `OnDemandScanRunnerHostedService` has no claim or lease on a scan (the comment says so). Both would try to create the pod: the second gets a `409 Conflict`, which `ScanPodClient.cs:60-64` treats as "already exists" and carries on (so no duplicate pod, by luck of the same scan id → same pod name). Both then poll the pod, both read the reports, both try to save the result and delete the pod. The save is a transaction that replaces the whole result of the digest, so the last writer wins; the second delete is a `NotFound` (*inferred* that it is handled).
- **`MaxConcurrentScans` is not enforced globally.** Each runner counts the running scans it sees in the (shared) store, but both can start scans in the same tick: the limit can be overshot (*inferred*).
- **Cancel is lost half the time.** `OnDemandScanCancellations` is an in-memory `ConcurrentDictionary` (`OnDemandScanCancellations.cs`). A cancel request goes to the replica that served the HTTP call; only that replica's runner will `TryTake` it. If the other replica is the one that owns the pod in its loop, the cancel is ignored until the scan ends or times out.
- **Wake-up is per pod.** `OnDemandScanWakeUp` is an in-process semaphore, so a submit wakes only the local runner; the other waits for its next poll (`PollIntervalSeconds`, 5 s).
- **The `collected` dictionary** (reports collected so far, and the grace period start) is in the runner's memory. Each runner has its own grace timer, so the "first report starts the grace period" rule is evaluated twice, at slightly different times.
- **SignalR notifications** (`ScanOnDemandHubNotifier`, `Clients.All`) go only to the clients connected to the replica that made the change. Without a backplane (none is configured: no `AddStackExchangeRedis` in the code), a user connected to replica B does not see updates made by replica A until the page is refreshed.
- **The startup cleanup** (delete scan pods whose scan is not running, at startup and every 10 minutes) of one replica can delete a pod that the other replica just created for a scan that its own view calls "not running" (*inferred*, the race window is small but real).
- **Startup checks and availability** are decided per pod: one replica could have Scan on Demand available and the other not (for example a permission or template problem), so the menu entry would flicker between requests.

### 2.5 Authentication (OIDC)

- **Sessions are in memory** (`InMemoryTicketStore`) and **the cookie keys are in a per-pod `emptyDir`**. A cookie made by replica A cannot be decrypted by replica B (different key ring). Result: with a round-robin Service, a signed-in user gets a `401` on roughly every other call, the page redirects to the identity provider, and the user can loop between sign-ins. This is the first thing that would visibly break.
- Fixing it needs both a shared Data Protection key ring (Redis or a shared volume) *and* a shared session store, or ingress session affinity (stickiness) as a stopgap. Sticky sessions only help while the pod lives: a restart still signs users out, as today.
- **`/signin-oidc` state:** the OIDC correlation and nonce cookies are protected by the same key ring, so the callback must land on a replica that can decrypt them. Without shared keys, even the sign-in itself fails when the callback goes to another replica than the one that started it (*inferred*).
- **SignalR** (`/alerts-hub`, `/scan-on-demand-hub`): the WebSocket negotiation and the fallback transports need sticky sessions; the notifications are not shared between replicas (see 2.4). `CloseOnAuthenticationExpiration` relies on the cookie of the replica that holds the connection.
- With authentication **off** (the default), the cookie/session problems do not exist, but everything else in this page still applies.

### 2.6 Multi-context and file-repository modes

- Multi-context mode keeps reports in an `ExpiringCache` per pod, filled on request, with a sliding expiry (`InMemoryCache:ExpireInMinutes`). Replicas simply have separate caches. The effect is a cache miss rate that grows with N and N times the API-server list calls; there is no correctness problem (these modes have no History, Home or Scan on Demand).
- File-repository mode reads files from a PVC; several replicas need a `ReadWriteMany` volume (*not verified* that the app does anything that conflicts; it only reads).

### 2.7 Frontend

- The browser keeps table layouts and settings in `localStorage`, so it is not affected.
- Nothing in the SPA is aware of the replicas. A deployment of a new version with a changed API while replicas of two versions run (only possible with `RollingUpdate`) could serve old JS and a new API; `Recreate` prevents it.

## 3. Metrics: what would be duplicated

All instruments are in the meter `trivyoperatordashboard.metrics` (application name lowercased, dots removed; `ObservabilityServiceRegistrationExtensions.cs`). Each replica creates and exports its own copy. The table says what each means with N replicas.

| Instrument (as named in code) | Type | What one replica counts | With N replicas |
|---|---|---|---|
| `trivyoperatordashboard.watcher.processed_messages.count` | counter | Pipeline events processed by this replica, per `resource_kind`, `resource_level`, `context_name`, `namespace_name`, `watch_event_type`, `failure_category`, `status_code` (`EventPipelineMetricsProcessor.cs:46-73`) | **Duplicated**: each replica watches the whole cluster, so every event is counted N times. `sum()` over the series is N× the real events; `max()` or one replica's series is the real value. A rate used for "is the watcher alive" still works per replica. |
| `trivyoperatordashboard.history.cve_changes.count` (exported as `trivyoperatordashboard_history_cve_changes_count_cves_total`, exporter name not verified live) | counter | CVEs added/dropped in snapshots **this replica** wrote (`VulnerabilityReportsHistoryMetrics.RecordCveDeltas`; labels `resource_kind`, `registry`, `repository`, `tag`, `severity`, `change_type`) | **Duplicated or split.** If both replicas write the same snapshot change, both increment: the documented alert (`increase(...[..]) > 0` for high/critical `added`) fires once per replica, so **alert rules sum duplicate**. If a Redis write is skipped by a lost optimistic transaction, the count can also be lower on one replica. With separate Valkey sidecars (2.1), each replica builds its *own* history and the counters are independent and not comparable. |
| `trivyoperatordashboard.cache.size` | observable gauge (`items`) | Size of each in-memory cache of this pod (`Cache.cs:17-22`; tags `value_kind`, `value_type`) | **Not duplicated, but N series** (one per pod). Sums mean "total memory held", not "total items in the system". Useful per pod: it is the memory-growth indicator. Use `max by (value_kind)` for a size. |
| Watcher events gauge | observable gauge | Shown in Watcher Status (per watcher) | One value per replica (and watcher status is per replica); not summed. Not seen in `/metrics` as far as the code shows (*not verified*). |
| ASP.NET Core instrumentation (`http.server.request.duration` etc.) | histogram, counters | Requests handled by this pod | **Correctly additive**: the load balancer splits requests, so the sum is the total. Same for HTTP client metrics. |
| .NET runtime instrumentation (GC, thread pool, ...) | gauges, counters | This process | **Per-process**; do not sum (except for fleet totals such as allocated bytes). |
| Traces (OTLP), console exporter | — | Spans of this pod | Spans of one request are in one pod; background work spans are duplicated per replica. |

### How the duplication shows up in the backends

- **Prometheus scrape through the Service:** the chart adds `prometheus.io/*` annotations on the **Service** (`service.yaml:5-9`) and exposes the metrics port on it. A scrape of a Service load-balances across pods, so successive scrapes hit different replicas: counters appear to jump up and down (each replica has its own total) and `rate()` shows resets. With more than one replica the scrape must be **per pod** (PodMonitor, or `kubernetes_sd_configs` with `role: pod` / `endpoints`), so each series carries a `pod` or `instance` label.
- **OTLP:** the .NET SDK sets `service.name` from the code; whether it adds a unique `service.instance.id` per process (default resource builder) was *not verified at runtime*. If the collector drops it, the replicas' series are merged into one series and counters would be written by two sources (wrong, not just doubled). Check the received labels.
- **OTLP and the Prometheus port together** are already documented as a duplication (`docs/wiki/Installation.md:187`, `docs/install-doc.md:332-334`): with both enabled in a backend that receives both, every series is there twice. With replicas this multiplies: 2 sources × N replicas.
- **Aggregation advice for alerts and dashboards** (when it is allowed): for counters use `sum(increase(...))` divided by the number of replicas only if all replicas see all events (true for the processed-messages counter, *not* guaranteed for the history counter); prefer `max by (...)` of the per-replica `increase()` for "did this happen". Do not alert with `sum()` thresholds that were set for one replica.

### Other metrics-related points

- Logs and metrics identify nothing by replica except the machine name enricher in the logs (Serilog `WithMachineName`, which is the pod name); metric labels carry no pod name unless the backend adds it.
- The history counter's known coverage gap (risk 2 in `existing-system-map.md`: only re-computed or moved snapshots are counted) is independent of the replica count.

## 4. What it would take to support more than one replica

Not decided, not planned (the memory budget makes it unattractive, see 2.2). The list is what the code above implies, ordered by how early things break:

1. **Shared Redis/Valkey** (no sidecar, one instance outside the pods) for history, digest lifetimes, fixed versions and scans.
2. **Shared Data Protection key ring and session store** (Redis), or sticky sessions plus accepting sign-outs on restart; SignalR sticky sessions or a Redis backplane.
3. **A lock or lease** for: migrations, the scan runner (one active runner, or a claim per scan in Redis), and the cross-replica **cancel** and **wake-up** (Redis pub/sub or a flag on the scan record instead of in-memory structures).
4. **A leader for the shared periodic jobs** (retention, housekeeping on Redis data, enrichment fetches): otherwise they run N times.
5. **Per-pod scraping and a `pod` label** on the metrics, plus alert rules written for N replicas; or export metrics from a single elected replica.
6. **Real readiness** (watchers listed) so a new replica does not serve empty data; a `RollingUpdate` strategy only after the migration lock exists.
7. Accept that **memory and API-server list load scale with N** (each replica holds the full data set): scaling out gives availability, not capacity.

Until then: keep `replicaCount: 1`; consider making the chart refuse `replicaCount > 1` (a `fail` in a template), since nothing prevents it today. Not done here.

## 5. Open points / not verified

- Whether `service.instance.id` is present in the exported OTLP resource, and the exact exported Prometheus names (`existing-system-map`/`operations.md` already flag the second).
- Whether a second `DeletePod` and a second `SaveResult` in the Scan on Demand race are handled without error logs.
- Whether `max_concurrent` scan checks read the live store count or a local count.
- Behaviour of two Valkey processes on the same RWO volume (not something to test).
- Nothing in this page was run against two replicas; every "inferred" is a hypothesis to check before anyone relies on it.
