# Operations

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25
- **Status:** describes what exists; it authorizes no work. Evidence, risks, and open questions are in
  [existing-system-map.md](existing-system-map.md). The short paths are explained in [README.md](README.md).

This is what the code does, not a runbook. For users there is `docs/wiki/Troubleshooting.md`.

---

## 1. Where to look

| Signal | Where | What it tells you |
|--------|-------|-------------------|
| Watcher status | **System → Watcher Status**; `GET /api/watcher-status` | One row per watcher: state, advice, last error, last event, number of objects. A green watcher that never saw an object is left out (`Application/Kubernetes/Queries/WatcherStates/Services/WatcherStatusService.cs:23-34`) |
| Alerts | The bell and the Alerts page | Raised only by a red watcher (§2) |
| Data health | **Home → Data health**, in the default mode only | How old each report kind is, whether KEV, EPSS, EUVD, and the end-of-life data were fetched, and the last result of the background jobs (`Application/Home/Queries/Services/HomeService.cs:95`) |
| Features | `GET /api/backend-settings` | Which features are on, and why Scan on Demand is not (`scanOnDemandUnavailableReason`) |
| Liveness | `GET /healthz/live`, no sign-in | Fails when a green watcher was silent for 780 s |
| Readiness | `GET /healthz/ready`, no sign-in | Nothing: it always answers healthy |
| Metrics | `/metrics`, or pushed with OTLP | §3 |
| Logs | The console of the pod | §4 |
| Browser log | **System → Log Messages** | Errors of this browser only; they are never sent to the server |

End of life and EPSS do not appear among the jobs, because they do not report to the job registry. Data health shows
their last fetch and the number of errors instead (`HomeService.cs:1707-1721`).

## 2. Watchers

### States

```mermaid
stateDiagram-v2
    state "Yellow: Throttled" as T
    state "Yellow: Listing" as L
    state "Green" as G
    state "Yellow: Recovering" as R
    state "Red: Failed" as X
    [*] --> T: two other initial lists are running
    [*] --> L: first object listed
    [*] --> X: Forbidden or NotFound
    T --> L: first object listed
    L --> G: list complete
    G --> R: failure
    L --> R: failure
    R --> X: 5 failures in a row,<br/>or failing for 300 s
    G --> X: Forbidden or NotFound
    R --> G: next event or bookmark
    X --> G: next event or bookmark
    R --> L: a new list starts
    X --> L: a new list starts
```

Evidence: `Infrastructure/Kubernetes/WatcherStates/Services/WatcherStateEventProcessor.cs:26-74`;
`Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSession.cs:104-274`.

- **Before its first event** a watcher has no row at all. An empty kind goes straight to green.
- **Recovery needs an event.** A watch that opens again sends nothing by itself (nine processors handle a
  `WatcherConnected` event, and nothing publishes it), so the watcher stays yellow or red until the next change or
  bookmark. Kubernetes usually sends a bookmark about once a minute. *Inferred.*
- **Data is kept** on every failure except 410 Gone, so the pages go on showing the last known reports.

### Failures

| Category | When | Next try | Red? |
|----------|------|----------|------|
| Gone | 410 | At once, with a new list; later with backoff | Never |
| Throttled | 429 | Backoff | Never |
| ServerTransient, Transport, Unauthorized, Unknown | 408 and 5xx; broken connection or timeout; 401; the rest | Backoff | After 5 failures in a row, or 300 s |
| Forbidden, NotFound | 403, 404 | After 300 s | At once |

Backoff doubles from 1 to 60 seconds, half of it random; a `Retry-After` of the server is the minimum. Evidence:
`Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/Failures/WatchRetryPolicy.cs:10-59`;
`WatchFailureClassifier.cs:18-52`; the numbers are the defaults of
`Application/Kubernetes/WatcherState/Options/WatchersOptions.cs:14-23`.

**A list that fails after its first page escapes these rules.** Each page resets the counter, so the watcher restarts
the list for ever, stays yellow, and raises no alert (map, risk 6; reproduced). *What you see:* the number of objects
grows, drops to nothing, and grows again.

### Self-repair and alerts

- **Recreation.** Once a minute, a green watcher that was silent for 720 seconds is recreated
  (`Infrastructure/Kubernetes/WatcherStates/HostedServices/WatcherStateCacheTimedHostedService.cs:19,38,86-135`). Yellow
  and red ones retry by themselves. `POST /api/watcher-status/recreate`, or the button on the page, does it by hand.
- **Alert.** A watcher that turns red raises one alert, "Watcher Failed", removed at its next sign of life
  (`Infrastructure/Kubernetes/WatcherStates/Refresher/WatcherStateAlertRefresh.cs:22-98`). An open page keeps the alert
  anyway (map, risk 20): reload it before you trust the bell.

## 3. Metrics and traces

Off in the chart. To turn them on, set `openTelemetry.enabled` **and** `prometheusExporterPort`; without the port the
app does not start (map, risk 1). In Production, `/metrics` answers on that port only, without sign-in
(`Composition/Observability/ObservabilityEndpointExtensions.cs:14-24`).

### The app's own metrics

All names start with `trivyoperatordashboard.`. In Prometheus, dots become underscores, and a counter gets its unit and
`_total`: `trivyoperatordashboard_history_cve_changes_count_cves_total`. A counter exists only after its first change.

| Metric | Type, unit | Labels | Evidence |
|--------|------------|--------|----------|
| `watcher.processed_messages.count` | counter, events | `resource_kind`, `resource_level` (`cluster_scoped` or `namespaced`: the watcher, not the object), `context_name`, `namespace_name`, `watch_event_type`; on errors also `failure_category` and `status_code` | `Application/Kubernetes/EventPipeline/EventProcessors/EventPipelineMetricsProcessor.cs:46-73` |
| `history.cve_changes.count` | counter, cves | `resource_kind`, `registry`, `repository`, `tag`, `severity` (lower case), `change_type` (`added` or `dropped`) | `Application/History/VulnerabilityReportsHistory/Metrics/VulnerabilityReportsHistoryMetrics.cs:16-59` |
| `history.new_pairs.count`, `history.new_fixes.count` | counters, pairs | `resource_kind`, `severity` | `Application/History/FixedVersionHistory/Metrics/FixedVersionHistoryMetrics.cs:19-45` |
| `image_updates.rebuilds.count` | counter, tags | `registry` | `Application/ImageUpdates/Metrics/ImageUpdatesMetrics.cs:18-32` |
| `image_updates.newer_tags.count` | counter, tags | `registry`, `kind` (`patch`, `minor`, `major`) | `ImageUpdatesMetrics.cs:24-40` |
| `end_of_life.base_os.images` | gauge, images | `context_name`, `state` | `Application/EndOfLife/Metrics/EndOfLifeMetrics.cs:35-84` |
| `cache.size` | gauge, items | `value_kind`, `value_type`, and `key_name` for the report stores | `Infrastructure/Caching/ConcurrentCache/Cache.cs:17-22,120-132`; `ResourceDictionaryCache.cs:13-28` |

`history.cve_changes.count` leaves out the first snapshot of a digest, so the CVEs of a new image are not in it. The
usual ASP.NET Core and .NET runtime metrics come with them
(`Composition/Observability/ObservabilityServiceRegistrationExtensions.cs:136-144`).

### Limits and traps

- **`cache.size` shows one report store, not all.** Every report kind has the same labels, because the type name of its
  entries is always ``CacheEntry`2`` (`ResourceDictionaryCache.cs:21`). *Reproduced with OpenTelemetry 1.21.0:* stores
  with 200, 600, and 700 reports give a single series with the value 700. The wiki advises this metric for a growing pod
  (`docs/wiki/Observability.md:77`); it cannot show which kind grows.
- **A metric keeps 2,000 series; the rest lose their labels.** The cap is a default of OpenTelemetry, and the app does
  not change it. *Reproduced (1.21.0):* 2,400 label sets give 2,000 series, and one more without labels that holds the
  other 400 changes. `history.cve_changes.count` has up to ten label sets per image tag. *Failure (inferred):* on a
  cluster with many hundreds of images, a pod that runs for months stops labelling the changes of new tags, and the
  alert in `docs/tips-and-tricks.md:98-120` no longer sees them. `watcher.processed_messages.count` can get there with
  about 80 namespaces.
- **The histogram bounds are wrong by a factor of 1000.** 200, 500, 1000, and 5000 are meant as milliseconds, but the
  durations are recorded in seconds, so every request falls into the first bucket
  (`Composition/Observability/ObservabilityServiceRegistrationExtensions.cs:51-53,108-115`; reproduced).
- **OTLP over HTTP** sends traces and metrics to the same address, without `/v1/traces` and `/v1/metrics`
  ([configuration.md](configuration.md) §4).

### Traces

Incoming requests (without health and metrics calls) and outgoing HTTP calls, sent with OTLP or to the console
(`Composition/Observability/ObservabilityServiceRegistrationExtensions.cs:56-104`). The app has no spans of its own, so
Redis calls and the report pipeline do not show.

## 4. Logs

- **Where:** plain text on the console. A file sink is prepared but disabled, and the chart cannot give it the writable
  volume it needs (`Composition/serilog.config.json:10-27`).
- **Level:** Information; `Microsoft` and `System` at Warning (lines 3-9). The chart value `logging.level` sets the
  first one only.
- **Requests:** one line each, written at the end, with the user when signed in. Successful health checks are left out
  (lines 60-67), and `/metrics` is logged at Verbose (`Composition/Api/ApiApplicationPipelineExtensions.cs:51-68`).

| Look for | Meaning | Evidence |
|----------|---------|----------|
| `Watcher … failed - … - retry in …` | A watcher failure; Warning, and Error once red | `KubernetesWatchSession.cs:308-339` |
| `Skipped malformed object` | A report that cannot be read; Warning once per version of the object, then Debug | `KubernetesWatchSession.cs:287-306` |
| `Failed to store snapshot … Retrying in …` | Redis refuses or is away; the vulnerability pipeline waits (map, risk 7) | `Application/History/VulnerabilityReportsHistory/KubernetesEventProcessors/VulnerabilityReportsHistoryRefresher.cs:351-366` |
| `An error occurred while processing the event` | A processor failed; the event is not repeated | `Application/Shared/EventPipeline/EventDispatchers/EventDispatcher.cs:90-110` |
| `Event Dispatcher for … stopped unexpectedly` | Critical: this report kind is dead until the pod restarts | `EventDispatcher.cs:48-58` |
| `Audit: signed in`, `signed out`, `session expired` | The sign-in trail | `Infrastructure/Authentication/SessionCookieEvents.cs:18-31`; `InMemoryTicketStore.cs:160-162` |
| `Cross-origin request rejected` | A 403 from the same-origin check | `Infrastructure/WebSecurity/SameOriginRequestMiddleware.cs:45-51` |
| `Scan on demand is turned off` | A startup check failed; the reason follows | `Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:183-187` |

## 5. What stops the app at startup

The app stops on purpose rather than run with a setting it cannot trust. In a pod this shows as a crash loop; the last
lines of the log name the reason.

| Condition | Evidence |
|-----------|----------|
| Redis does not answer for 60 seconds, with history or Scan on Demand on | `Composition/DistributedCache/DistributedCacheStartupChecks.cs:13-97` |
| A Redis retry delay that is not a duration | `Composition/DistributedCache/DistributedCacheServiceRegistrationExtensions.cs:59-91` |
| `PublicBaseUrl` that is not an http(s) address, or not https in Production | `Infrastructure/WebSecurity/PublicAddress.cs:12-34` |
| A wrong network or address in `ForwardedHeaders` | `Composition/Api/ApiServiceRegistrationExtensions.cs:90-101` |
| Sign-in on, with a missing authority, client id, or secret, or bad session times (all reported together) | `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:86-120` |
| An unknown sign-in preset | `Infrastructure/Authentication/OidcPresetResolver.cs:56-59` |
| The folder for the sign-in keys cannot be created | `AuthenticationServiceRegistrationExtensions.cs:139-141` |
| An unknown `CveDetails:Provider` | `Composition/CveDetails/CveDetailsServiceRegistrationExtensions.cs:150-152` |
| A Redis migration fails, for example because the Redis user may not run a command ([kubernetes.md](kubernetes.md) §6); it runs again at the next start | `Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:33-80` |
| OpenTelemetry on without a Prometheus port (a defect, map risk 1) | `Composition/Observability/ObservabilityEndpointExtensions.cs:11-22` |
| The Kubernetes API does not answer in time, with Scan on Demand on (a defect, below) | `ScanOnDemandStartupChecks.cs:72-80` |

**Scan on Demand is meant to be the exception:** a failed check switches the feature off with a reason, "never the app"
(line 25 of the same file). That holds for an answer such as 403 or 404. A timeout does not count: it arrives as an
`OperationCanceledException`, which line 77 lets through. *Failure (inferred):* the API server is unreachable while the
pod starts, and the app stops instead of starting without scans.

## 6. What restarts a running pod

- **Liveness.** A green watcher without an event for 780 seconds
  (`Api/Kubernetes/HealthChecks/WatchersLivenessHealthCheck.cs:15-38`). On a quiet cluster the bookmarks prevent it.
  The usual cause is a blocked pipeline: Redis is away, the history writer repeats one report for ever, and nothing
  behind it is processed (map, risk 7). Yellow and red watchers never cause a restart.
- **Memory.** The reports live in memory, and the peak is during the initial lists. Lower the page size of the SBOM
  reports, or switch off kinds you do not use (`docs/wiki/Sizing.md:28-39`).
- **The startup probe,** when the migrations need more than 300 seconds ([kubernetes.md](kubernetes.md) §5).

After any restart, everybody signs in again, all reports are listed again, and all feeds are downloaded again.

## 7. Troubleshooting, from the code

| Symptom | Likely cause | Where to look |
|---------|--------------|---------------|
| Pod Pending | The storage class `managed-csi-premium` exists only on AKS | [kubernetes.md](kubernetes.md) §6 |
| Crash loop at startup | One of the conditions in §5 | The last log lines |
| A report kind is missing | Switched off in `EnabledTrivyReports`, or hidden in the browser's Settings; in file repository mode, map risk 4 | `/api/backend-settings` |
| The 1.9 switches have no effect | `kubernetes.trivyUse…` was replaced by `enabledTrivyReports` | [upgrading.md](upgrading.md) §3 |
| All kinds red, `Forbidden` | Missing rights. With `serviceAccount.name` set, the chart binds them to the wrong account (map, risk 5) | Watcher Status; the ClusterRoleBinding |
| The wrong cluster is shown | A kubeconfig given through the chart is not found (map, risk 2) | Log: "does not exist. Falling back." |
| A kind fills up, empties, and fills up again | The initial list starts over (§2) | Log: "failed - Gone (410) in InitialList", or "failed - Unknown" |
| New vulnerability reports do not arrive, the others do | The history writer is waiting for Redis | Log: "Failed to store snapshot" |
| The bell shows an alert, but all watchers are green | The page never removes alerts (map, risk 20) | Reload the page |
| A table shows the reports of another cluster | A late answer overwrote a newer one (map, risk 21) | Refresh the table |
| Sign-in fails for everybody after a secret was rotated | The pod still has the old secret | Restart the pod ([kubernetes.md](kubernetes.md) §5) |
| "Signing in again did not work" | The session cookie is not kept: no HTTPS in the browser, or a wrong `PublicBaseUrl` | `core/services/session-redirect.service.ts:16-40` |
| 403 on a POST | The same-origin check: `PublicBaseUrl` or the forwarded headers do not match the browser's address | Log: "Cross-origin request rejected" |
| Home is empty | Not in the default mode, or no reports yet | [architecture.md](architecture.md) §3; Watcher Status |
| Exploit, EPSS, or end-of-life data is missing | No way out of the cluster; the next try follows after 15 minutes by default | Data health |

## 8. What is missing

- A readiness check that waits for the reports, and any signal that the first lists are complete.
- A metric for the state of the watchers, for a stalled queue, or for failing background jobs. The nearest one is
  `watcher.processed_messages.count` with a `failure_category`.
- A log line for a watcher that recovered: only the failures are logged.
- A backup of the history ([kubernetes.md](kubernetes.md) §6).
