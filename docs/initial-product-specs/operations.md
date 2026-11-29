# Operations

- **Commit:** d69abcc070be3e1a0b2a193f57d6730e97614e34 (branch `release/2.0.0`)
- **Date:** 2026-11-29
- **Status:** describes the operational surface as it exists: health, metrics, logs, jobs, and failure behaviour.
  This is input data, not a runbook. Paths are relative to `src/backend/TrivyOperator.Dashboard/` unless noted.

---

## 1. Signals at a glance

| Signal | Where | Notes |
|--------|-------|-------|
| Liveness | `GET /healthz/live` (anonymous) | Fails when a green watcher has had no event for (`Watchers:WatchTimeoutInSeconds` × 1.1 + 120) s (`Api/Kubernetes/HealthChecks/WatchersLivenessHealthCheck.cs:16-24`) |
| Readiness | `GET /healthz/ready` (anonymous) | Always healthy; `// TODO: Add logic` (`WatchersReadinessHealthCheck.cs:11`) |
| Watcher status | UI **System → Watcher Status**; `GET /api/watcher-status`; `POST /api/watcher-status/recreate` | Per watcher (type × scope × context): status, reason, event counts, last event (`Api/Kubernetes/Controllers/WatcherStatusController.cs:12-17`) |
| Alerts | Notification bell / Alerts page; SignalR `/alerts-hub` | Raised by the watcher-state processors and other emitters (`Application/Alerts/*`) |
| Background jobs | Shown with the watcher status (job registry) | Housekeeping, retention, enrichment, end of life, releases: Started, Succeeded, Failed, or Skipped with a message (`Application/Shared/Jobs/*`) |
| Feature availability | `GET /api/backend-settings` | Effective feature flags, including `scanOnDemandUnavailableReason` (`docs/work/scan-on-demand.md:38`) |
| Metrics | `/metrics` (Prometheus; port 8901 in Production) or OTLP | See §3 |
| Logs | Container stdout (Serilog) | See §4 |
| Browser log | UI **System → Log Messages** | The client's in-memory log sink (`src/frontend/src/app/core/logging/sinks/memory.sink.ts`) |

## 2. Watcher states

```mermaid
stateDiagram-v2
    [*] --> Yellow_Throttled: session started,<br/>waiting for an initial-list slot
    Yellow_Throttled --> Yellow_Listing: slot acquired
    Yellow_Listing --> Green: initial list done (Initialized)
    Green --> Yellow_Recovering: failure (retried with backoff)
    Yellow_Recovering --> Green: event received / page listed
    Yellow_Recovering --> Red_Failed: RedAfterConsecutiveFailures (5)<br/>or RedAfterSeconds (300) reached
    Red_Failed --> Green: recovers
    Green --> Yellow_Listing: 410 Gone -> Flushed, re-list
```

Evidence: `Application/Kubernetes/WatcherState/Models/WatcherStateInfo.cs:14-33`;
`Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSession.cs`;
`Application/Kubernetes/WatcherState/Options/WatchersOptions.cs`. The diagram combines these; the processor's exact
transition rules were not read (`Infrastructure/Kubernetes/WatcherStates/Services/WatcherStateEventProcessor.cs`).

**Failure categories** (`Application/Kubernetes/Models/WatchFailure.cs:4-21`), each recorded with the phase it
happened in (`InitialList`, `WatchOpen`, or `WatchStream`):

| Category | Handling |
|----------|----------|
| Gone (410) | Flush and re-list |
| Throttled, ServerTransient, Transport, Unauthorized | Exponential backoff with jitter (1-60 s, at least `Retry-After`) |
| Forbidden, NotFound | Fixed `PermanentFailureRetrySeconds` (300) |
| Unknown | — |

**Stored data on failure.** Any failure other than 410 keeps the stored data and the resourceVersion, so the UI keeps
showing the last known state while a watcher is Yellow or Red (`KubernetesWatchSession.cs:17-21`).

**Recreation.** `WatcherStateCacheTimedHostedService` recreates stale watchers, and the recreate endpoint forces it
(`Infrastructure/Kubernetes/WatcherStates/HostedServices/WatcherStateCacheTimedHostedService.cs`; not read in detail).

## 3. Metrics

Meter `TrivyOperator.Dashboard.metrics` (`Infrastructure/Metrics/MetricsClient.cs:13-31`;
`Composition/Observability/ObservabilityServiceRegistrationExtensions.cs:32,48`):

| Instrument | Type | Tags | Meaning | Evidence |
|------------|------|------|---------|----------|
| `TrivyOperator.Dashboard.watcher.processed_messages.count` | counter (events) | `resource_kind`, `resource_level` (cluster_scoped or namespaced), `context_name`, ... | Pipeline events processed per report type | `Application/Kubernetes/EventPipeline/EventProcessors/EventPipelineMetricsProcessor.cs:53-62` |
| `TrivyOperator.Dashboard.history.cve_changes.count` | counter (CVEs) | `resource_kind`, `namespace_name`, `severity`, `change_type` (`added` or `dropped`) | CVE deltas of history snapshots | `MetricsClient.cs:24-25,60-85` |
| `TrivyOperator.Dashboard.cache.size` | observable gauge (items) | `value_kind`, `value_type` | Size of each in-memory cache | `Infrastructure/Caching/ConcurrentCache/Cache.cs:16-22` |
| Watcher events gauge | observable gauge | per watcher | Shown in Watcher Status | `Infrastructure/Kubernetes/WatcherStates/Internals/WatcherEventsGauge.cs` |
| ASP.NET Core, HTTP client, runtime | OpenTelemetry instrumentation | standard | Request duration (histogram bounds 200/500/1000/5000 ms), GC, thread pool | `ObservabilityServiceRegistrationExtensions.cs:42-46` |

Points to know when using these:

- **Exported name of the history metric.** The docs use `trivyoperatordashboard_history_cve_changes_count_cves_total`
  (`RELEASE_NOTES.md:9`; `docs/tips-and-tricks.md:108`). The exact Prometheus name depends on the exporter's
  sanitizing of `TrivyOperator.Dashboard.history.cve_changes.count`. Not certain, please verify against a live
  `/metrics`.
- **Label value for removed CVEs.** It is `change_type="dropped"` in code (`MetricsClient.cs:83`), not "removed" as
  `docs/main-doc.md:109` says.
- **Coverage gap.** The history counter is fed only for re-computed or moved snapshots (map, risk 2).
- **Port exposure.** Without `openTelemetry.prometheusExporterPort` in Helm, the Service exposes no metrics port
  ([kubernetes.md](kubernetes.md) §9).

## 4. Logs

- **Sink:** Serilog to the console, with template
  `{Timestamp} [{Level:u3}] ({SourceContext}) {Message:lj} {Properties:j}`. Enrichers add the machine name, thread id,
  and log context. Destructuring is limited to depth 4, strings of 1024 characters, and collections of 10 items
  (`serilog.config.json:1-60`).
- **Levels:** Default Information; Microsoft and System at Warning. Helm `logging.level` sets the default.
- **Request log:** one line per request, written at the end of it. `/metrics` requests are logged at Verbose. With
  authentication on, `AuthenticatedUser` is added to the request line and to every log line written inside the
  request (`Composition/Api/ApiApplicationPipelineExtensions.cs:44-62`;
  `Composition/Authentication/AuthenticationPipelineExtensions.cs:20-35`).
- **Audit-type lines:**
  - session sign-in, expiry, and sign-out (`Infrastructure/Authentication/InMemoryTicketStore.cs:12-21`;
    `SessionCookieEvents`);
  - rejected cross-origin requests (`Infrastructure/WebSecurity/SameOriginRequestMiddleware.cs:44-49`);
  - startup composition decisions ("Adding ... services", "... disabled", the public base URL, CORS origins) through
    `CompositionLogger`.
- **Noise controls:**
  - a malformed CR is logged once as a warning per uid and resourceVersion, then at debug
    (`KubernetesWatchSession.cs:285-304`);
  - a watcher failure is logged at Warning until the watcher turns Red, then at Error (lines 307-327).
- **Known noise:** while Redis is down, `VulnerabilityReportsHistoryRefresher` logs an error on every retry, with no
  delay between retries (map, risk 1).

## 5. Startup failures (fail-fast conditions)

| Condition | Message (abridged) | Evidence |
|-----------|--------------------|----------|
| Redis unreachable for about 60 s while History or Scan on Demand is on | "Distributed Cache server is not reachable after retries." | `Composition/DistributedCache/DistributedCacheStartupChecks.cs:88` |
| Redis retry durations invalid | "... is not a duration (e.g. 50ms, 1s or 00:00:00.050)." | `Composition/DistributedCache/DistributedCacheServiceRegistrationExtensions.cs:80-81` |
| Authentication on, misconfigured | "Authentication is enabled but misconfigured: ..." (all failures together) | `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:91-115` |
| `PublicBaseUrl` invalid, or not HTTPS in Production | — | `Composition/Configuration/TrivyDashboardConfigurationReader.cs:116-118` |
| `ForwardedHeaders:KnownNetworks` / `KnownProxies` invalid | "... is not a CIDR" / "... is not an IP address" | `Composition/Api/ApiServiceRegistrationExtensions.cs:84-94` |
| A persistence migration fails | "Persistence migration {Name} failed." (status Error stored) | `Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:71-97` |
| Data-protection `KeysPath` cannot be created | (exception) | `AuthenticationServiceRegistrationExtensions.cs:135-137` |

Scan on Demand is the exception: failed checks turn the feature off and record the reason, and the app runs
(`Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:25`).

## 6. Troubleshooting map (from the code)

| Symptom | Likely cause in code | Where to look |
|---------|----------------------|---------------|
| Pod not ready / crash-looping at start | Redis unreachable, a failed migration, or bad authentication or URL settings (§5) | Container log, first lines |
| Pod Pending | Sidecar PVC storage class `managed-csi-premium` missing | `kubectl describe pvc <release>-dc-data` ([kubernetes.md](kubernetes.md) §6) |
| A report kind missing from the menu | `EnabledTrivyReports:<Kind>` off; the kind lacks a subpath in file-repository mode; or hidden by the user in Settings | `/api/backend-settings`; [configuration.md](configuration.md) §3 |
| Helm `trivyUse*: false` has no effect | Renamed keys in 2.0 | [upgrading.md](upgrading.md) §3.1 |
| Watcher Red, `Forbidden` | Missing RBAC on that CRD or namespace | Watcher Status; ClusterRole |
| Data stale but watcher Green | A processor failure is dropped per event (`EventDispatcher.cs:57-85`), or the VR pipeline is stalled by the history retry loop | Error logs for "An error occurred while processing the event" / "Failed to store snapshot" |
| Pod restarted by liveness on a quiet cluster | Liveness window of 780 s vs watcher events (not verified) | `WatchersLivenessHealthCheck.cs:16-24` |
| Everyone signed out after a deploy | emptyDir key ring and in-memory sessions | Expected ([upgrading.md](upgrading.md) §3.4) |
| Sign-in loop / "Signing in again did not work" toast | 401 right after sign-in: a cookie not stored (HTTPS or `PublicBaseUrl` mismatch, `__Host-` needs HTTPS), or untrusted forwarded headers | `src/frontend/src/app/core/services/session-redirect.service.ts:25-37`; `docs/work/oidc-authentication.md` |
| 403 on POST from a tool or browser | Same-origin middleware: an Origin header not matching `PublicBaseUrl` or the request host, and not in `Cors:AllowedOrigins` | Log "Cross-origin request rejected" |
| Scan on Demand menu entry absent | Feature off or unavailable (namespace, template, or permissions) | `scanOnDemandUnavailableReason` |
| Enrichment, EPSS, or end-of-life columns empty | Egress blocked; per-feed `ErrorTtlInMinutes` backoff | Job status; logs per client |
| Home page empty | Not default-context mode | `Composition/Home/HomeServiceRegistrationExtensions.cs:24-31` |
| Memory growth | Large SBOMs or VRs (cache size gauge); detail housekeeping grace | `cache.size` metric; `Details:*` options |
