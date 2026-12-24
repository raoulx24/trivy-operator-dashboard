# Existing system map: trivy-operator-dashboard

- **Commit:** d69abcc070be3e1a0b2a193f57d6730e97614e34 (branch `release/2.0.0`)
- **Date:** 2026-11-29
- **Persona:** systems-architect (`cogov-a-sdlc/.agents/agents/systems-architect.md`)
- **Process:** `cogov-a-sdlc/.agents/commands/cmd-map-existing-code.md`
- **Not read, or only sampled:**
  - Frontend:
    - `features/dashboard` (16k lines) and `shared/ui` (17k lines), only their structure and one report page;
    - `features/history-reports`, `features/scan-on-demand`, and `features/settings` in detail.
  - Backend query and service logic:
    - the Home query logic (`HomeService.cs`, 1515 lines; `HomeSearchService.cs`; `HomeTimelineService.cs`), only signatures and the data-health method;
    - `Application/Trivy/Queries/*` (mappers and query services, apart from SBOM export);
    - the Alerts internals.
  - Infrastructure internals:
    - `VulnerabilityReportsHistoryV2Migration.cs` (861 lines) and most of `DistributedCacheVulnerabilityReportsHistoryStore.cs`;
    - the internals of `DistributedCacheFixedVersionHistoryStore.cs`;
    - the KEV, EPSS, and EUVD clients and their hosted services; the CVE.org and NVD clients; the end-of-life matching (`EolCycleMatcher`);
    - the file repository readers; the multi-context provider (`Infrastructure/Kubernetes/Providers`);
    - the watcher-state hosted service and refresher;
    - the CRD schema models (`Infrastructure/Trivy/Schema`).
  - Configuration and tooling: the CI workflow details past what is cited; `build/dockerfile.tranzit.node-build`; `tools/`; `media/`; `docs/work/notes.md`, `snippets.md`, and `todo-doc.md` past their first lines.

Companion documents in this folder go deeper on single topics; see [README.md](README.md).

This map says what exists. It authorizes no work (`cogov-a-sdlc/docs/initial-product-specs/README.md`). Paths in
backend sections are relative to `src/backend/TrivyOperator.Dashboard/` unless they start with `src/`, `deploy/`,
`docs/`, `build/`, or `.github/`.

---

## Purpose

A read-mostly web dashboard over the security reports that Aqua Security's Trivy Operator writes as Kubernetes custom
resources. It covers all twelve report kinds (`appsettings.json:46-59`), with browse, filter, export, compare, and
dashboard views (`README.md:20-34`). On `release/2.0.0` it adds:

- vulnerability report history: snapshots and CVE deltas over time (`docs/main-doc.md:56-160`);
- a "home" overview: new and fixed vulnerabilities, known-exploited CVEs, EPSS, end of life, and where-is search
  (`Api/Home/Controllers/HomeController.cs:13-441`);
- CVE enrichment from KEV, EPSS, and EUVD, CVE details from CVE.org or NVD, and OS end of life from endoflife.date;
- Scan on Demand of images not running in the cluster (`docs/work/scan-on-demand.md:3`);
- optional OIDC sign-in (`docs/work/oidc-authentication.md:3`).

The README still says authentication, history, and on-demand scans are out of scope (`README.md:63-66`). The only
written behaviour spec found is the history "Business Rules Specification" (`docs/main-doc.md:87-160`). Several
mismatches between that spec and the code are listed under Risks.

Known constraint, stated by the owner: memory is the binding constraint, at 320-500 MB for one cluster
(`docs/work/feature-multi-context-notes.md:61`).

---

## Components and boundaries

### Deployable units

| Unit                 | What                                                         | Evidence |
|----------------------|--------------------------------------------------------------|----------|
| Dashboard container  | One ASP.NET Core process: the API, two SignalR hubs, background workers, and the built Angular SPA in `wwwroot` | `build/dockerfile:29-33`; `Composition/Api/ApiEndpointExtensions.cs:10-20` |
| Valkey sidecar (optional) | `valkey-server --bind 127.0.0.1 --save 60 100`, RDB on a PVC | `deploy/helm/trivy-operator-dashboard/templates/deployment.yaml:235-248` |
| Scan pods (runtime)  | Pods created by the dashboard in the scan namespace; Trivy Operator scans them | `Infrastructure/ScanOnDemand/Kubernetes/ScanPodClient.cs:39-57` |

The deployment strategy is `Recreate` with one replica (`templates/deployment.yaml:13`, `values.yaml:128`). Several
components say outright that they need a single instance:

| Component | Evidence |
|-----------|----------|
| In-memory sessions | `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:60-61` |
| Scan runner | `Application/ScanOnDemand/HostedServices/OnDemandScanRunnerHostedService.cs:26` |
| Data-protection keys (emptyDir) | `templates/deployment.yaml:256-258` |
| All in-memory report stores | — |

### Backend layering

The backend is one project, `TrivyOperator.Dashboard.csproj`. The layers are folders, so nothing in the build enforces
them. About 45k lines in total:

| Layer | Files | Lines |
|-------|-------|-------|
| `Api` | 61 | 2.7k |
| `Application` | 297 | 17.5k |
| `Domain` | 178 | 5.1k |
| `Infrastructure` | 290 | 15.7k |
| `Composition` | 47 | 4.4k |

`Domain/DDD.md` only links to Microsoft's DDD guidance.

- **Domain:** immutable records for reports, value objects (`Digest`, `Uid`, `ContextName`, `NamespaceName`, `CveId`,
  ...), and store abstractions (`Domain/Shared/Stores/Abstractions/IResourceStore.cs:3-16`). Key modelling choices:
  - **Image-centric reports.** `VulnerabilityReport`, `SbomReport`, and `ExposedSecretReport` are keyed by image
    digest, not by the CR's uid (`Domain/Trivy/Entities/VulnerabilityReport.cs:22`). Many CRs (workload × container ×
    namespace) fold into one domain report with a list of `Occurrences`, merged with `MergeFrom`/`IsOtherNewer`
    (lines 37-59). The other kinds are keyed by `Uid`.
  - **Slim/detail split.** The vulnerability and security-assessment kinds have `*Slim` twins. The shared payload
    (vulnerability definitions, package vulnerabilities, checks) lives once, in detail stores
    (`Domain/Shared/Details/*`).
- **Application:** the event-pipeline contracts and processors, query services that produce the API DTOs, background
  (hosted) services, and the history, home, scan-on-demand, enrichment, and end-of-life logic.
- **Infrastructure:**
  - Kubernetes list/watch sessions and their failure classification;
  - in-memory caches with a codec;
  - Redis stores and the migrator;
  - HTTP clients: GitHub, endoflife.date, CVE.org, NVD, KEV, EPSS, EUVD;
  - authentication, and the web security middleware.
- **Composition:** the composition root. Every feature has a `*CompositionResolver` that turns configuration into a
  mode, then registers real or `*Null*` implementations (for example
  `Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:151-188`).

### Operating modes

Modes are resolved once at startup and are mutually exclusive:

| Mode | Selected by | Reports come from | Features available | Evidence |
|------|-------------|-------------------|--------------------|----------|
| Default context (default) | `Kubernetes:UseDefaultContext=true` | Watchers → event pipeline → in-memory stores | Everything: Home, History, Scan on Demand, watcher state | `Composition/Kubernetes/KubernetesCompositionResolver.cs:14-16`; `TrivyReportServiceRegistrationExtensions.cs:193-251` |
| Multi-context | `UseDefaultContext=false` | Listed on request for the context in the `X-Kubernetes-Context` header, cached with a sliding expiry (`InMemoryCache:ExpireInMinutes`, 10) | No Home, History, Scan on Demand, or watcher state | `TrivyReportServiceRegistrationExtensions.cs:253-289`; `Infrastructure/Kubernetes/Contexts/HttpHeaderKubernetesContextResolver.cs:11`; `docs/work/feature-multi-context-notes.md:35-45` |
| File repository | `FileRepository:BasePath` set | Report JSON files on disk (Trivy Operator's `alternateReportStorage`) | Same as multi-context; only the kinds with a `*CrSubpath` | `TrivyReportServiceRegistrationExtensions.cs:291-327`; `Composition/Trivy/TrivyReportCompositionResolver.cs:18-29` |

Each report kind can also be turned off (`EnabledTrivyReports:<Kind>`). A disabled kind registers null services and a
`NullResourceRepository` (`TrivyReportServiceRegistrationExtensions.cs:177-183`).

### Default-context data flow (the core of the system)

```text
K8s API --list(paged)/watch--> KubernetesWatchSession (per type x scope)
   -> KubernetesEventPublisher: namespace policy guard, materialize CR -> domain report
   -> bounded Channel (Queues:Capacity=100, FullMode=Wait)            [backpressure into the watcher]
   -> EventDispatcher: one event at a time; all processors of the type via Task.WhenAll
        -> DetailsCollector (details stores)     -> SlimProjectionProcessor -> ResourceStoreUpdater (slim store)
        -> EventPipelineMetricsProcessor        -> WatcherStateEventProcessor (alerts, /watcher-status)
        -> VR only: VulnerabilityReportsHistoryRefresher (Redis) -> history queue -> metrics processor
        -> VR/CVR: FixedVersionHistoryCollector (Redis), EolSubjectCollector, CVE subjects
   -> Query services <- HydratingResourceProvider (slim + details) <- controllers <- Angular
```

Evidence:

| Step | Evidence |
|------|----------|
| Watch session | `Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSession.cs:17-196` |
| Publisher | `Infrastructure/Kubernetes/EventPipeline/Services/EventPublishers/KubernetesEventPublisher.cs:23-92` |
| Queue | `Infrastructure/BackgroundQueues/BackgroundQueue.cs:14-24`; `appsettings.json:63-65` |
| Dispatcher | `Application/Shared/EventPipeline/EventDispatchers/EventDispatcher.cs:34-96` |
| Store updater | `Application/Kubernetes/EventPipeline/EventProcessors/ResourceStoreUpdater.cs:16-100` |
| Details | `Application/Shared/Details/KubernetesEventProcessors/DetailsCollector.cs:6-12`, `SlimProjectionProcessor.cs:5-28` |
| Hydration | `Application/Shared/Details/Providers/HydratingResourceProvider.cs:4-61` |
| History processors | `Composition/History/HistoryServiceRegistrationExtensions.cs:94-128` |

Watch-session semantics:

- Stored data is cleared ("Flushed") only on 410 Gone or on stop. Any other failure keeps the data and the
  resourceVersion, and the watch resumes after a delay (`KubernetesWatchSession.cs:17-21,178-186,98`).
- A paged initial list that fails midway retries the same page when the failure is retryable in place (throttled,
  server-transient, transport, unauthorized). Otherwise the partial state is flushed before the next list (lines
  113-119, 235-272, 359-363).
- Watch timeouts are jittered, `WatchTimeoutInSeconds` to 1.1× that (line 411). Initial lists share a throttle
  (`MaxConcurrentInitialLists: 2`, `appsettings.json:69`).
- Namespaced kinds use one cluster-wide watcher per type, or one per type and namespace when `NamespaceList` is set
  (`Application/Kubernetes/EventPipeline/EventPipelineStarters/NamespacedWatchersStarter.cs:1-50`). Exclusions use a
  `metadata.namespace!=` field selector (`Application/Kubernetes/Namespaces/NamespacePolicy.cs:26-29`). The policy is
  fixed at startup (line 14).

### In-memory storage model

- **Two-level dictionaries:** `ContextName → (Key → CacheEntry)`
  (`Infrastructure/Caching/InMemory/TrivyReports/InMemoryEntityCache.cs:37-41`).
- **Entry encoding:** a `CacheEntry` holds the report summary plus `EncodedDetails`, the heavy part encoded with
  Brotli+MemoryPack (`Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:119`,
  `Infrastructure/Caching/CacheEntityCodec/Codecs/BrotliMemoryPackCacheEntityCodec.cs`).
- **Decode cost:** `GetResources` decodes every entry; `GetResourceSummaries` returns only the summaries
  (`InMemoryEntityCache.cs:111-201`).
- **Concurrency:** writes are lock-free compare-and-swap loops (`TryUpdate`). Image reports merge occurrences on
  upsert and drop one occurrence (by CR uid) on delete; the whole report goes when its last occurrence is removed
  (`InMemoryTrivyReportCache.cs:20-75`, `InMemoryImageReportCache.cs:53-134`).
- **Detail stores:** these are touched on every report event, at most once per `TouchRefreshInSeconds`. A
  housekeeping service removes details that no stored report references and that were not touched within
  `GraceInHours` (`Application/Shared/Details/Options/DetailsOptions.cs:3-15`,
  `Application/Shared/Details/Services/DetailsHousekeepingHostedService.cs:7-143`,
  `Infrastructure/Caching/InMemory/Details/InMemoryDetailRepository.cs`).
- **Ambient context:** the store reads the Kubernetes context from an ambient resolver, not from the event
  (`InMemoryEntityCache.cs:28`). The owner's notes say this blocks running the pipeline per context
  (`docs/work/feature-multi-context-notes.md:47-57`).

### Background (hosted) services

| Service | What it does | Evidence |
|---------|--------------|----------|
| Event pipelines | Watchers and dispatchers | `EventPipelineHostedService` (`Composition/Kubernetes/KubernetesServiceRegistrationExtensions.cs:156`) |
| Watcher state | Detects stale or red watchers and recreates them | `Infrastructure/Kubernetes/WatcherStates/HostedServices/WatcherStateCacheTimedHostedService.cs` |
| Details housekeeping | Per detail family | see above |
| History retention | Hourly by default; `Parallel.ForEachAsync` over digests, degree of parallelism 4 | `Application/History/VulnerabilityReportsHistory/Retention/VulnerabilityReportsHistoryRetentionTimedHostedService.cs:80-127` |
| Fixed-version housekeeping | — | `HistoryServiceRegistrationExtensions.cs:122-128` |
| Scan runner | — | `OnDemandScanRunnerHostedService.cs:17-26` |
| CVE enrichment | KEV, EPSS, and EUVD fetchers plus housekeeping | `Composition/CveEnrichment/CveEnrichmentServiceRegistrationExtensions.cs:59-96` |
| End of life | Fetcher | `Composition/EndOfLife/EndOfLifeServiceRegistrationExtensions.cs:60-75` |
| GitHub releases | Cache refresh | `Composition/GitHub/ReleasesServiceRegistrationExtensions.cs:45-57` |
| Redis connection | Connection provider | `Composition/DistributedCache/DistributedCacheServiceRegistrationExtensions.cs:41-42` |

Job status is reported through `IJobStatusRegistry`, for example
`DetailsHousekeepingHostedService.cs:40-44,93,138`.

### Frontend

About 47k lines in `src/frontend/src/app`:

| Folder | Lines |
|--------|-------|
| `core` | 2k |
| `features/dashboard` | 16k |
| `features/trivy-reports` | 4.8k |
| `shared/ui` | 17k |

- **App setup:** standalone Angular 22 components, signals, and lazy routes (`src/frontend/src/app/app.routes.ts:1-57`).
  Three HTTP interceptors: error logging, the context header, and session expiry
  (`src/frontend/src/app/app.config.ts:29-31`).
- **Data loading:** report pages extend a base component that loads the whole dataset of a kind
  (`dataDtosLoader = () => ...getClusterVulnerabilityReportDtos()`,
  `features/trivy-reports/vulnerability/cluster-vulnerability-reports/cluster-vulnerability-reports.component.ts:44`).
  Filtering and sorting happen in the browser, with Optimus UI tables and virtual scroll in flex mode
  (`shared/ui/trivy-table/trivy-table.component.html:23-24`). Inferred: payload size grows linearly with cluster size;
  there is no server-side paging.
- **Local state:** user settings and table layouts live in `localStorage` (about 60 call sites), with a versioned
  client-side migration (`core/migration/migration.service.ts`). The selected Kubernetes context is also kept there
  (`core/state/kubernetes-context-state.service.ts:13,46-91`).
- **Session expiry:** a 401 from the backend triggers a one-shot redirect to `auth/login?returnUrl=~/…`, with a
  30-second loop guard in `sessionStorage` (`core/services/session-redirect.service.ts:1-70`). The backend accepts
  only local return URLs (`Api/Authentication/Controllers/AuthenticationController.cs:26`).
- **SignalR:** connections go through `core/signalr/resilient-hub-connection.ts` (not read in detail).
- **API client:** generated by ng-openapi-gen from `backend-api.yaml` into git-ignored `src/api`
  (`src/frontend/build/preBuild.js:6-26`, `src/frontend/.gitignore:43-44`). The base URL is `./`
  (`src/frontend/src/environments/environment.prod.ts:3`). The dev proxy forwards `/api`, `/auth`, OIDC callbacks,
  `/swagger`, and the hubs to `localhost:5032` (`src/frontend/proxy.conf.js:9-27`).

---

## Interfaces (APIs, events, CLIs, files)

### HTTP API

- **Report kinds:** one controller per kind under `/api/<kind>-reports`. Common routes: list, `{uid}`, and
  `denormalized` (flattened rows for tables). The image kinds add `grouped-by-image[/minimal|/{digest}]`, and the
  namespaced kinds add `active-namespaces` (for example `Api/Trivy/Controllers/VulnerabilityReportsController.cs:9-81`).
- **SBOMs:** CycloneDX and SPDX per digest, plus `POST export`, a zip built in a temp file with `DeleteOnClose`
  (`Api/Trivy/Controllers/SbomReportController.cs:32-90`,
  `Application/Trivy/Queries/Trivy/Services/SbomReports/SbomReportService.cs:102-190`).
- **Home:** about 40 aggregate GETs (`Api/Home/Controllers/HomeController.cs:22-441`), backed by a 30-second
  `ActiveVulnerabilityTableCache` that builds one table at a time (`Application/Home/Services/ActiveVulnerabilityTableCache.cs:5-41`).
  Home exists only in default-context mode (`Composition/Home/HomeServiceRegistrationExtensions.cs:24-31`).
- **History:**
  - `GET /api/vulnerability-reports-history` and `denormalized`;
  - `POST snapshots` (a read, sent as POST);
  - `cve-deltas[/{digest}]`;
  - `POST reprocess-snapshots`.

  Evidence: `Api/History/Controllers/VulnerabilityReportsHistoryController.cs:15-95`.
- **Scan on Demand:**
  - `POST/GET scans`, `GET/DELETE scans/{id}`, and `POST scans/{id}/cancel`;
  - `GET results/{digest}`, its SBOM in CycloneDX or SPDX, and `DELETE results/{digest}`.

  Evidence: `Api/ScanOnDemand/Controllers/ScanOnDemandController.cs:14-183`.
- **Operations:**

  | Route | Evidence |
  |-------|----------|
  | `POST end-of-life/rebuild` | `Api/EndOfLife/Controllers/EndOfLifeController.cs:35` |
  | `POST cve-enrichment/rebuild` | `Api/CveEnrichment/Controllers/CveEnrichmentController.cs:28` |
  | `GET watcher-status`, `POST watcher-status/recreate` | `Api/Kubernetes/Controllers/WatcherStatusController.cs:12-17` |
  | `GET backend-settings` (feature flags; includes `scanOnDemandUnavailableReason`) | `docs/work/scan-on-demand.md:38` |
  | `GET app-versions` | — |
  | `GET kubernetes-contexts`, `GET kubernetes-namespaces` | — |
- **CVE details:** `GET /api/cve-details/{cveId}`. It returns 400 for an invalid id, and 404 when the CVE is not in
  the reports, unless `AllowAnyCve`, which is `true` in `appsettings.json:181`
  (`Api/CveDetails/Controllers/CveDetailsController.cs:10-58`).
- **Auth:** `GET /auth/login`, `GET /auth/logout`, and `GET /api/auth/me`
  (`Api/Authentication/Controllers/AuthenticationController.cs:15-53`).
- **Errors:** responses are ProblemDetails (`Composition/Api/ApiServiceRegistrationExtensions.cs:55`). Content
  negotiation can return XML (`lines 195-200`).

### Real-time

| Hub | Messages | Evidence |
|-----|----------|----------|
| `/alerts-hub` | `ReceiveAddedAlert` and removal, broadcast to `Clients.All`; replays current alerts on connect | `Api/Alerts/Hubs/AlertsHub.cs:3-16`; `Application/Alerts/Queries/Services/AlertPublisher.cs:20,35` |
| `/scan-on-demand-hub` | `ScansChanged`, broadcast | `Api/ScanOnDemand/Hubs/ScanOnDemandHubNotifier.cs:16` |

Both hubs close when the session expires (`Composition/Api/ApiEndpointExtensions.cs:14-18`).

### Operational endpoints

- **Health:** `/healthz/live` fails if any green watcher has had no event for (`WatchTimeoutInSeconds` × 1.1 + 120)
  seconds, which is 780 by default (`Api/Kubernetes/HealthChecks/WatchersLivenessHealthCheck.cs:16-24`).
  `/healthz/ready` always answers healthy (`WatchersReadinessHealthCheck.cs:11`, `// TODO: Add logic`).
- **Metrics:** Prometheus `/metrics`, answered only on port 8901 in production
  (`Composition/Observability/ObservabilityEndpointExtensions.cs:11-23`). Metrics include the cache sizes
  (`Infrastructure/Caching/ConcurrentCache/Cache.cs:16-22`), the pipeline and watcher event counters, and
  `history.cve_changes.count` (`Infrastructure/Metrics/MetricsClient.cs:25`). OTLP export is optional.
- **Swagger:** outside production only.

### Kubernetes

| Interaction | Scope | Evidence |
|-------------|-------|----------|
| list/watch | `aquasecurity.github.io/*` and namespaces | `deploy/helm/trivy-operator-dashboard/templates/clusterrole.yaml:6-12` |
| create/get/list/delete pods | Scan namespace only, checked at startup with `SelfSubjectAccessReview`; a failed check turns Scan on Demand off and the app keeps running | `Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:25,113-155` |

### Files

| File | Purpose | Evidence |
|------|---------|----------|
| kubeconfig | Optional, mounted with `subPath` | `templates/deployment.yaml` volumeMounts |
| File-repository report folders | Report input in file-repository mode | `appsettings.json:80-94` |
| End-of-life mappings | Defaults plus an optional override, reloaded on change | `endoflife.config.json`; `Composition/Configuration/TrivyDashboardConfigurationReader.cs:31-41` |
| Scan pod template | Optional (`ScanOnDemand:PodTemplateFile`) | `appsettings.json:118` |
| Serilog configuration | Console sink; the file sink is present but disabled | `serilog.config.json:10-26` |

### Outbound HTTP

Every source except OTLP is on by default:

| Source | Evidence |
|--------|----------|
| GitHub API (update checks) | `appsettings.json:133-136` |
| endoflife.date | `appsettings.json:140` |
| CISA KEV | `appsettings.json:153` |
| FIRST EPSS | `appsettings.json:161` |
| ENISA EUVD | `appsettings.json:170` |
| CVE.org or NVD | `appsettings.json:180-188` |
| OTLP exporter | `appsettings.json:192-205` |

Typed `HttpClient`s with timeouts are used throughout (for example `CveEnrichmentServiceRegistrationExtensions.cs:75-95`).
No Polly or resilience policy is attached anywhere, although `Microsoft.Extensions.Http.Polly` is referenced
(`TrivyOperator.Dashboard.csproj:23`; no `Polly` usage in any `.cs` file). Retries come from each hosted service's
`ErrorTtlInMinutes` instead.

---

## Data stores and schemas

### In memory (default context): the primary store for live data

The live data lives in the slim report dictionaries, the detail stores, the CVE-subject set, enrichment caches
(`ICache<CveId, CveInfo>`), end-of-life caches, the GitHub release cache, watcher state, alerts, job status, and
sessions. None of it survives a restart, and after a restart every watcher re-lists from the API server. Inferred: the
startup cost scales with the total size of all CRs, and SBOMs are paged at 20 for that reason
(`appsettings.json:71-73`; the owner reports SBOMs average about 200 KB, `docs/work/feature-multi-context-notes.md:44`).

### Redis/Valkey: History, fixed-version history, Scan on Demand, migrations

**Client:** StackExchange.Redis. One connection is shared through `DistributedCacheConnectionProvider`, and
`DistributedCacheExecutor` retries only connection and timeout errors (`DistributedCacheExecutor.cs:32`). The default
is 5 retries with decorrelated jitter, from 50 ms to 1 s (`appsettings.json:104-108`).

**Startup:** when History or Scan on Demand is on, startup blocks for up to about 60 seconds until Redis answers a
ping, then fails (`Composition/DistributedCache/DistributedCacheStartupChecks.cs:8-88`).

**Key layout:**

| Keys | Type and content | Evidence |
|------|------------------|----------|
| `vr:{<digest>}:<cvesHash>` | Hash: metadata, `firstSeenAt`, `lastSeenAt`, `cvesDeltas`, the encoded vulnerabilities, `codec` | `Infrastructure/History/Stores/DistributedCacheKeyExtensions.cs:17-19`; `DistributedCacheVulnerabilityReportsHistoryStore.cs:33-34,537-567` |
| `vr:digests` (set), `vr:digests:firstSeenAt` (hash) | Digest index | `DistributedCacheKeyExtensions.cs:36-43` |
| `fv:{<vulnId,package>}`, `fv:changes` (sorted set), `fv:startedAt` | Fixed-version history | `DistributedCacheFixedVersionHistoryStore.cs:29-38` |
| `sod:*` | Scans and results, with TTLs (default `ResultTtlHours` 168) and per-type header and body fields | `Infrastructure/ScanOnDemand/Stores/ScanOnDemandKeys.cs:12`; `DistributedCacheOnDemandScanStore.cs:33-42,122-175` |
| `persistence:migrations` | Migration history | `Infrastructure/History/Migrations/Migrator/PersistenceMigrationHistoryStore.cs:13` |

**Snapshot identity:** a snapshot is keyed by `(Digest, CvesHash)`
(`Domain/History/VulnerabilityReportsHistory/ValueObjects/SnapshotKey.cs:5`). The namespace is not part of the key;
namespaces are a merged set in the metadata (`VulnerabilityReportsHistoryRefresher.cs:260-267`).

**Hashes:**

- `CvesHash` is SHA-256 over the sorted `CVE id|severity` pairs
  (`Domain/History/VulnerabilityReportsHistory/Hashes/VulnerabilityHashExtensions.cs:11-27`).
- `VulnerabilitiesHash` is SHA-256 over fixed version, package name, CVE `Modified` date, and score, ordered by id,
  package, installed version, and target (lines 29-60).

**Consistency:**

- Optimistic WATCH-style transactions (`CreateTransaction` with `AddCondition`) guard codec upgrades, delta updates,
  `firstSeenAt` lowering, and housekeeping deletes (`DistributedCacheVulnerabilityReportsHistoryStore.cs:221-259,425-429`;
  `DistributedCacheFixedVersionHistoryStore.cs:299-307`).
- Most other writes are plain or batched.
- There is no Lua and no distributed lock.

**Lookups:** per-digest lookups use `SCAN MATCH vr:{<digest>}:*` over the whole keyspace, with page size 1000
(`DistributedCacheVulnerabilityReportsHistoryStore.cs:285-298`, `Infrastructure/Caching/Distributed/DistributedCachePrimitives.cs:239-275`).

**Codecs:** JSON or MemoryPack, each optionally Brotli. Each entry records the codec that wrote it, and there is a
default-codec upgrade path (`EnsureDefaultCodecAsync`, `DistributedCacheVulnerabilityReportsHistoryStore.cs:172`).

**Migrations:**

- A custom runner runs before the app serves (`Program.cs:73`). Migrations are ordered by `Order`, and ties run in
  random order (`Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:123`).
- Status is recorded as Started, Finished, or Error; a failure stops startup (lines 71-97).
- There is no lock, which assumes a single instance.
- There is one migration so far, `VulnerabilityReportsHistoryV2Migration` (`Composition/History/HistoryMigrationExtensions.cs:15`).

**Retention:** keep everything newer than `KeepDays`. If fewer than `KeepLast` are newer, keep the most recent older
ones up to `KeepLast`. If all snapshots are older, delete all of them
(`Domain/History/VulnerabilityReportsHistory/Services/VulnerabilityReportsHistoryRetentionService.cs:23-81`).
Defaults are 28 days and 2 snapshots (`appsettings.json:97-101`); Helm sets 14 days (`values.yaml:49`).

**Persistence of the sidecar:** Valkey RDB, `--save 60 100`, on a 10Gi PVC (`templates/deployment.yaml:243-245`,
`values.yaml:62-65`). The owner reports about 16 MB for 40 days of history (`docs/work/feature-multi-context-notes.md:62`).

### Browser

`localStorage` holds settings, table layouts, and the selected context; `sessionStorage` holds the login loop guard
(see Frontend).

---

## Dependencies and runtimes

**.NET:** SDK 10.0.100, `latestMinor` (`src/backend/global.json`), targeting `net10.0`
(`TrivyOperator.Dashboard.csproj:3`).

| Package | Version | Status | Evidence |
|---------|---------|--------|----------|
| KubernetesClient | 19.0.2 | used | `csproj:16` |
| MemoryPack | 1.21.4 | used | `csproj:17-21` |
| OpenIdConnect | 10.0.14 | used | `csproj:22` |
| Microsoft.Extensions.Http.Polly | 10.0.14 | **unused** | `csproj:23` |
| OpenTelemetry Console exporter | — | used when configured | `ObservabilityServiceRegistrationExtensions.cs:67,127` |
| OpenTelemetry OTLP exporter | — | used | `ObservabilityServiceRegistrationExtensions.cs:72,113` |
| OpenTelemetry Prometheus exporter | 1.14.0-beta.1 | used; prerelease | `csproj:26` |
| Serilog packages | — | used | `csproj:31-40` |
| StackExchange.Redis | 3.4.29 | used | `csproj:41` |
| Swashbuckle | 10.3.1 | non-production only | `csproj:42` |

**Frontend:** Angular 22.3, Optimus UI 2.2 (a fork of PrimeNG 21), `@openng/optimus-ui-themes`, Tailwind 4, Cytoscape with fcose,
`@microsoft/signalr` 10, ngx-markdown, and rxjs 7.8. Tooling is TypeScript 6.0, ESLint 9, Prettier, Karma, and
Jasmine (`src/frontend/package.json:23-78`). `preBuild.js` imports `@apidevtools/json-schema-ref-parser`, which is a
transitive dependency only (`src/frontend/build/preBuild.js:1`, `package-lock.json:13976`).

**Images:** build on `node:26` and `dotnet/sdk:10.0`; run on `dotnet/aspnet:10.0-noble-chiseled` (`build/dockerfile:2,20,29`).
The sidecar is `valkey/valkey:7.2` (`values.yaml:59-61`).

**External services:** see the outbound HTTP table under Interfaces. The README says it was tested with Kubernetes
1.30-1.32 and Trivy Operator 0.23-0.27 (`README.md:91-96`).

---

## Build, test, and deploy

- **Build:** a three-stage Dockerfile. `npm install` and the Angular production build with gzip and brotli
  pre-compression, then `dotnet publish` with the version arguments, then the chiseled runtime (`build/dockerfile:1-33`).
  NuGet lock files are enabled (`csproj:10`) but git-ignored (`src/backend/.gitignore:242`), so the image build
  restores without a lock.
  - **Edit (2026-12-25):** the image build now uses `npm ci`, and adds an SBOM of the shipped npm packages
    (`frontend.cdx.json`, next to the app, not served) for trivy. NuGet lock files are now disabled and no longer shipped
    in the image; trivy reads the NuGet packages from `TrivyOperator.Dashboard.deps.json`.
- **CI** (`.github/workflows/docker-publish.yml`):
  - manual dispatch only; the push trigger is commented out (lines 3-7);
  - GitVersion sets the versions;
  - an amd64/arm64 matrix pushes by digest to GHCR;
  - the manifests are merged, then signed with cosign by tag (lines 291-298).

  The Helm chart publishes through a separate manual workflow (`.github/workflows/helm-publish.yml:3-4`). No job runs
  tests, lint, or a build check.
- **Tests:** none tracked. There is no `*.spec.ts` and no .NET test project; `TrivyOperator.Dashboard.sln` holds one
  project. `npm test` and `npm run lint` exist (`src/frontend/package.json:10,19`).
- **Helm chart** (`deploy/helm/trivy-operator-dashboard/`):
  - chart and app version 1.9.0 (`Chart.yaml:7-9`);
  - partly updated for 2.0: OIDC settings, an existing-secret option, fail-fast template checks, and the
    data-protection emptyDir (`templates/deployment.yaml:131-179`);
  - no Scan on Demand values or RBAC;
  - report on/off switches under the old key names (see Risks);
  - probes: startup and readiness on `/healthz/ready`, liveness on `/healthz/live` (`values.yaml:195-211`).
- **Static manifest** (`deploy/static/trivy-operator-dashboard.yaml`, 302 lines): 1.9-level, with no authentication
  environment variables.

---

## Security-relevant areas (authentication, authorization, secrets, network exposure)

### Authentication (off by default)

Evidence for this subsection is `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs` unless
noted.

- **Flow:** OIDC authorization code with PKCE (lines 162-223). Production uses `form_post`, so the code stays out of
  the ingress logs (lines 202-210). There are presets for Generic, Entra ID, ADFS, and Keycloak
  (`docs/work/oidc-authentication.md:84`).
- **Sessions:** cookie plus a server-side ticket store. The cookie carries only a random 256-bit key
  (`Infrastructure/Authentication/InMemoryTicketStore.cs:12-21`). There is an idle timeout (default 60 minutes) and an
  absolute timeout (default 12 hours). No access or refresh tokens are kept (line 198).
- **Fail-closed configuration:** if authentication is on but misconfigured, the host refuses to start (lines 91-115).
- **Cookie:** `__Host-tod-auth`, HttpOnly, SameSite=Lax, Secure in production (lines 140-160).
- **Data-protection keys:** on the filesystem when `KeysPath` is set; Helm uses an emptyDir, so a new pod means a new
  key ring and users sign in again (`templates/deployment.yaml:256-261`).

### Authorization

When authentication is on, the fallback policy is "authenticated user" (lines 81-84), and there are no roles. The
owner's notes state "every signed-in user sees and can do everything" (`docs/work/oidc-authentication.md:468`).
When authentication is off (the default), every endpoint is anonymous, including:

- Scan on Demand, which creates pods and pulls any image;
- the rebuild, recreate, and reprocess endpoints;
- the CVE-details lookup, which proxies any CVE id to CVE.org or NVD because `AllowAnyCve` is true by default.

`requestedBy` on scans is always empty (`docs/work/oidc-authentication.md:474`).

### Web protections (on with or without authentication)

- **CORS:** allow-list only, empty by default (`Composition/Api/ApiServiceRegistrationExtensions.cs:131-154`).
- **Same-origin middleware:** blocks cross-origin POST, PUT, PATCH, and DELETE, and WebSocket upgrades
  (`Infrastructure/WebSecurity/SameOriginRequestMiddleware.cs:1-70`). Requests with no Origin and no Sec-Fetch-Site
  header (curl, scripts) pass. With authentication off, any non-browser client inside the network can therefore call
  every state-changing endpoint.
- **Security headers:** nosniff, `X-Frame-Options: DENY`, `frame-ancestors 'none'`, and `no-referrer`
  (`SecurityHeadersMiddleware.cs:17-20`). There is no full CSP; it is planned "later"
  (`docs/work/oidc-authentication.md:479`).
- **Forwarded headers:** trusted from anybody unless `KnownNetworks`/`KnownProxies` is set; only a warning is logged
  when authentication is on (`ApiServiceRegistrationExtensions.cs:96-101`).

### Multi-context

The `X-Kubernetes-Context` header picks any context in the mounted kubeconfig, and nothing checks whether the user may
use it (`HttpHeaderKubernetesContextResolver.cs:11`).

### Scan on Demand isolation

Evidence is `Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs` unless noted.

- **Init container:** `pause` never exits, so the target image never runs. The settings always control the init
  container, and a custom `InitContainerCommand` that exits would let the image run (lines 7-11, 58-70).
- **Pod settings:**
  - `automountServiceAccountToken: false`;
  - `ActiveDeadlineSeconds` as a safety net;
  - by default: non-root, the RuntimeDefault seccomp profile, a read-only root, dropped capabilities, and tiny
    resource limits (lines 41-42, 86-130).
- **Validation:** the registry allow-list and deny-list are empty by default (`appsettings.json:120-121`), so any
  registry is accepted. The image reference is parsed and normalized (max 1024 characters, digest and tag regexes;
  `Domain/ScanOnDemand/ValueObjects/ImageReference.cs`). The deny-list wins (`Application/ScanOnDemand/Services/ScanRequestValidator.cs:36-79`).
- **Namespace isolation:** the scan namespace is reserved, so it never reaches the main pipeline
  (`ScanOnDemandStartupChecks.cs:31-34`).
- **Limits:** a cap on queued scans (default 20), checked without atomicity (`OnDemandScanService.cs:40-49`). A cap
  on concurrent scans (default 3).

### Secrets

- **OIDC client secret:** from a chart Secret or an `existingSecret` (`templates/secret.yaml:8-10`,
  `templates/deployment.yaml:147-151`).
- **Redis connection string:** in a Secret (`templates/secret.yaml:7`). The static manifest's Secret holds the base64
  of the placeholder `localhost:6379,…` (`deploy/static/trivy-operator-dashboard.yaml:21`), not a credential.
- **NVD API key:** set by configuration (`appsettings.json:188`), empty in the repo.
- No real credentials are in the files read.

### Network exposure

- **Ports:** Kestrel listens on all interfaces, 8900 for the app and 8901 for unauthenticated metrics
  (`TrivyOperatorDashboardHostConfiguration.cs:23-39`). The Ingress is enabled by default (`values.yaml:170`).
- **Sidecar:** Valkey binds to loopback only (`templates/deployment.yaml:240`), so `ssl=False` and no password are
  confined to the pod.
- **External Redis:** an external Redis would carry the same defaults (`appsettings.json:103`).

### Kubernetes RBAC

The chart grants read-only access to Trivy CRDs and namespaces (`templates/clusterrole.yaml:6-12`). The pod RBAC for
Scan on Demand must be added by hand (`docs/work/scan-on-demand.md:29-36`).

### Supply chain

- Actions pinned by tag, not by SHA: `gittools/actions@v3.0.3` and `@v3.0.0`, `sigstore/cosign-installer@v3.5.0`
  (`docker-publish.yml:39,45,292`), and `actions/checkout@v3` and `azure/setup-helm@v3` (`helm-publish.yml:12,15`).
- Floating image tags: `node:26` and `valkey:7.2`.
- `npm install` rather than `npm ci` (`build/dockerfile:5`).
  - **Edit (2026-12-25):** resolved, the image build now uses `npm ci`.
- No lock file for the NuGet restore.

---

## Risks and debt observed

Ordered by expected impact. "Inferred" items are reasoned from the code and were not run; please verify.

### Correctness: the history subsystem

1. **The history refresher can spin forever.** `VulnerabilityReportsHistoryRefresher.HandleUpsertAsync` loops
   `do { … } while (shouldRetry)`, and `catch (Exception)` sets `shouldRetry = true` with no delay and no cap
   (`Application/History/VulnerabilityReportsHistory/KubernetesEventProcessors/VulnerabilityReportsHistoryRefresher.cs:104,292-303`).
   The catch also swallows `OperationCanceledException`. The dispatcher awaits every processor of an event before it
   dequeues the next (`EventDispatcher.cs:59-62`), and the queue blocks writers when full (`BackgroundQueue.cs:19`).
   Inferred: a persistent failure stalls the whole VulnerabilityReport pipeline, including the in-memory store, while
   logging an error per iteration. Such failures include Redis down past the executor's 5 retries, a deterministic
   bug, or shutdown. The watcher then blocks on a full channel. The log call also passes its arguments in the wrong
   order (lines 294-297).
2. **The history metric misses the common case.** Only snapshots in `forceRewrite` are published to the metrics
   processor (`VulnerabilityReportsHistoryRefresher.cs:305-308`). That dictionary holds only re-computed neighbours and
   moved snapshots; a new snapshot is upserted directly (lines 113-117, 166-168). The spec says the metric "is
   incremented whenever a new snapshot is created" (`docs/main-doc.md:109`). Inferred: the normal case,
   `A-B-C → A-B-C-D` (`docs/main-doc.md:99`), and the first snapshot of a digest never reach
   `history.cve_changes.count`.
3. **Unchanged rescans never refresh `lastSeenAt`.** When the latest snapshot has the same `CvesHash` and
   `VulnerabilitiesHash`, the refresher writes nothing (`VulnerabilityReportsHistoryRefresher.cs:122-125`).
   `lastSeenAt` is written only by upsert or rewrite (`DistributedCacheVulnerabilityReportsHistoryStore.cs:566-567,611-613`).
   The spec says "if no fields change, only `LastSeenAt` is updated" (`docs/main-doc.md:91`). Retention Rule 1 then
   deletes every snapshot older than `KeepDays` when none is newer (`VulnerabilityReportsHistoryRetentionService.cs:43-50`).
   Inferred: a running image whose scan results don't change loses its whole history after `KeepDays`, and its
   "Last Moment" column shows the first-seen time.
4. **The history keys differ from the spec.** The spec's compound key is severity, CVE, resource name, installed
   version, and target (`docs/main-doc.md:89-91`). `CvesHash` uses only CVE id and severity
   (`VulnerabilityHashExtensions.cs:11-27`). `VulnerabilitiesHash` leaves out installed version and target (lines
   44-52); they only affect its sort order. Inferred: a package upgrade that keeps the same CVE and severity changes
   neither hash and is invisible to history. Also, `CvesHash` sorts by id only, so duplicate ids with different
   severities depend on input order.
5. **History scope differs from the spec, deliberately.** The spec says comparisons and retention are "per namespace
   and image digest" (`docs/main-doc.md:105,142`). The code keys snapshots and retention by digest only, and
   namespaces are a merged set (`SnapshotKey.cs:5`, `VulnerabilityReportsHistoryRefresher.cs:260-267`,
   `VulnerabilityReportsHistoryRetentionService.cs:13-17`). The change was intended: `VulnerabilityReportsHistoryV2Migration`
   converts the 1.9 per-namespace layout to per-digest keys and deletes the old ones
   (`Infrastructure/History/Migrations/VulnerabilityReportsHistoryV2Migration.cs:44-155`). The doc is stale here, not
   the code.
6. **The `KeepLast` spec is internally inconsistent.** It is "fixed at 2" (`docs/main-doc.md:144`), but it is
   configurable in code and in Helm, and Rule 1 ignores it when all snapshots are older than the retention period.

### Correctness: in-memory stores

7. **Image reports can keep a stale occurrence when a CR's digest changes.** `InMemoryTrivyReportCache.Upsert` merges
   into the entry for the new digest. Delete removes by `(digest, uid)` (`InMemoryTrivyReportCache.cs:20-75`,
   `InMemoryImageReportCache.cs:53-79`), and nothing removes that uid from the previous digest's entry. Inferred: if
   a `Modified` event changes a CR's image digest (possible for StatefulSet or DaemonSet reports that are rescanned in
   place), the old digest keeps a phantom occurrence until a flush or restart. Not verified on a cluster.
8. **Processor ordering is implicit.** `DetailsCollector` must run before the slim-store processor
   (`DetailsCollector.cs:12`), but the dispatcher starts all processors together (`EventDispatcher.cs:59-62`). It works
   only because the in-memory processors complete synchronously. Inferred: an asynchronous store (for example the
   proposed Redis-backed `IResourceStore`, `docs/work/feature-multi-context-notes.md:74-75`) would break the ordering.
9. **Stores take their context from the ambient resolver, not from the event** (`InMemoryEntityCache.cs:28`). The
   owner has already identified this as blocking multi-context watching (`docs/work/feature-multi-context-notes.md:49-54`).

### Operability

10. **The readiness probe is a stub** (`WatchersReadinessHealthCheck.cs:11`). The pod is "ready" before any watcher
    has listed, so the startup probe gates nothing. Not certain, please verify: whether a quiet cluster can trip the
    liveness rule, a green watcher with no events for 780 s (`WatchersLivenessHealthCheck.cs:16-24`), and restart the
    pod in a loop.
11. **Deploy manifests disagree with the backend:**
    - Helm and the static manifest set `KUBERNETES__TRIVYUSE<KIND>REPORT` (`values.yaml:13-23`,
      `templates/deployment.yaml:50-70`, `deploy/static/trivy-operator-dashboard.yaml:140+`). The backend reads
      `EnabledTrivyReports:<Kind>` (`Composition/Configuration/TrivyDashboardConfigurationReader.cs:67`), and no
      backend file contains `TrivyUse`. The cause is a rename in 2.0: 1.9.0 read `Kubernetes:TrivyUse<Kind>Report`
      (`git show v1.9.0:src/TrivyOperator.Dashboard/appsettings.json`, lines 15-25), and the chart was not updated.
      Inferred: the chart's report switches have no effect.
    - Helm has no switch for ClusterConfigAuditReport.
    - The chart has no Scan on Demand values and no pod RBAC.
    - The chart is at 1.9.0 while the code is 2.0 (`Constants.cs:5`).
    - The static manifest has no authentication.
    - The sidecar PVC's default storage class `managed-csi-premium` (`values.yaml:63`) exists only on AKS. Inferred:
      a default install with History on (the default) stays Pending elsewhere.
12. **Bare runs fail by default.** `appsettings.json` points History at `192.168.85.3:6379` with History on
    (`appsettings.json:96,103`). Inferred: a bare run without overrides fails startup after about 60 seconds.
13. **No automated tests and no CI quality gate.** The subtle logic has no regression protection: watch-session
    recovery, compare-and-swap merges, the snapshot timeline, retention, the migrator, the auth and session store, and
    the scan lifecycle. The project rules require tests and lint before a PR (`.claude/CLAUDE.md`).
14. **Single replica everywhere**, by design (see Components). There is no HA, and `Recreate` means downtime on every
    upgrade. Every restart re-lists all CRs and re-downloads every enrichment feed.

### Performance

15. **History lookups scan the whole keyspace.** Every VulnerabilityReport event calls `GetSnapshotIndexesAsync`,
    which runs `SCAN MATCH` over the entire Redis keyspace (`DistributedCacheVulnerabilityReportsHistoryStore.cs:285-298`).
    Inferred: the cost per event grows with the total number of keys, not the snapshots of that digest. The
    `{digest}` hash tags suggest Redis Cluster in mind, but a plain `SCAN` covers one node only.
16. **Home data health decodes everything.** `GetDataHealth` calls `GetResources` (decode and hydrate every report)
    just to read `LastSeenAt` for vulnerability, cluster vulnerability, exposed secret, and compliance reports
    (`Application/Home/Queries/Services/HomeService.cs:74-80`). `GetResourceSummaries` is used for SBOMs on lines
    83-85.
17. **Full datasets go to the browser.** There is no server-side paging; tables load whole kinds through the
    `denormalized` endpoints.

### Security posture (also listed above)

18. Everything is anonymous by default. There is no role model when authentication is on. Any caller can pick any
    multi-context context. Scan on Demand accepts any registry by default.

### Debt and documentation drift

19. **Smaller items:**
    - `Microsoft.Extensions.Http.Polly` is referenced but unused (`csproj:23`).
    - A stale TODO (`Composition/History/HistoryServiceRegistrationExtensions.cs:77-82`).
    - A playground route `test1` ships to production (`src/frontend/src/app/app.routes.ts:40-41`).
    - Large files: `TrivyReportServiceRegistrationExtensions.cs` (1282 lines), `HomeService.cs` (1515),
      `VulnerabilityReportsHistoryV2Migration.cs` (861).
    - `EventDispatcher.IsQueueProcessingStarted` tests only `IsCanceled`, so a faulted processor loop counts as
      started and is never restarted (`EventDispatcher.cs:14`).
    - `KubernetesWatchSession.Start` never disposes the linked token source (lines 70-76).
    - The cosign step signs by tag (`docker-publish.yml:296-297`).
    - Two simultaneous scan submits can both pass the queue check (`OnDemandScanService.cs:40`).
20. **Docs drift:**
    - The README scope (`README.md:63-66`).
    - `docs/tips-and-tricks.md:7`: "Until on-demand scanning is available in the application…".
    - `RELEASE_NOTES.md` stops at 1.9.
    - The history spec mismatches in items 2-6.
    - `docs/install-doc.md:11-14` describes a namespace watcher that starts and stops per-namespace watchers. The 2.0
      namespace policy is fixed at startup (`Application/Kubernetes/Namespaces/NamespacePolicy.cs:14`).
    - `docs/main-doc.md:109` speaks of "removed" CVEs; the metric label is `change_type="dropped"`
      (`Infrastructure/Metrics/MetricsClient.cs:83`).
    - `docs/work/scan-on-demand.md:176-177` says the Redis fallback is `localhost:6379`; the shipped `appsettings.json`
      makes it `192.168.85.3:6379`.
    - `Infrastructure/History/Migrations/Migrator/mini-doc.md` uses type and method names that no longer exist
      (`RedisPersistenceMigrationHistory`, `RunAsync`).
    - Code defaults differ from `appsettings.json` for several keys ([configuration.md](configuration.md) §3).

---

## Decisions already embedded

| Decision | Evidence | Expensive to reverse? |
|----------|----------|-----------------------|
| One deployable: an ASP.NET Core process serves the API, the hubs, the workers, and the SPA | `build/dockerfile:29-33`; `Composition/Api/ApiEndpointExtensions.cs` | Medium |
| Single instance (in-memory stores, sessions, scan runner, migrator, `Recreate`) | `AuthenticationServiceRegistrationExtensions.cs:60-61`; `OnDemandScanRunnerHostedService.cs:26`; `templates/deployment.yaml:13` | High |
| Layering by folder in one project; a configuration-driven composition root with null implementations | `TrivyOperator.Dashboard.csproj`; `Composition/*/*CompositionResolver.cs` | High |
| Mutually exclusive operating modes (default context, multi-context, file repository), with features gated per mode | `KubernetesCompositionResolver.cs:9-16`; `HistoryCompositionResolver.cs:8-21`; `HomeServiceRegistrationExtensions.cs:24` | High |
| Watches feed in-memory stores as the source of live data (no database), with flush only on 410 or stop | `KubernetesWatchSession.cs:17-21`; `ResourceStoreUpdater.cs:31-33` | High |
| A per-type event pipeline: bounded channel, a sequential dispatcher, fan-out processors | `BackgroundQueue.cs:14-24`; `EventDispatcher.cs:34-96` | High |
| Image-centric domain: vulnerability, SBOM, and exposed-secret reports keyed by digest, merging occurrences | `Domain/Trivy/Entities/VulnerabilityReport.cs:22,37-59`; `InMemoryImageReportCache.cs` | High |
| Slim reports, shared detail stores, and grace-based housekeeping, to save memory | `TrivyReportServiceRegistrationExtensions.cs:203-210`; `DetailsOptions.cs`; `DetailsHousekeepingHostedService.cs` | High |
| Brotli+MemoryPack encoding of cached entries | `TrivyReportServiceRegistrationExtensions.cs:119` | Medium |
| Redis/Valkey as the only persistent store, with hand-made key layouts, optimistic transactions, SCAN lookups, and a codec per entry | `DistributedCacheKeyExtensions.cs`; `DistributedCacheVulnerabilityReportsHistoryStore.cs` | High (stored data) |
| History as a timeline of snapshots per digest, identified by `CvesHash` and positioned by `lastSeenAt`, with neighbour delta recomputation | `VulnerabilityReportsHistoryRefresher.cs`; `SnapshotTimeline.cs`; `docs/main-doc.md:87-104` | High |
| A custom persistence migrator run at startup | `PersistenceMigrationRunner.cs`; `Program.cs:73` | Medium |
| Multi-context selected per request by an HTTP header, loaded on request with a sliding expiry | `HttpHeaderKubernetesContextResolver.cs:11`; `TrivyReportServiceRegistrationExtensions.cs:253-289` | Medium |
| Scan on Demand as pods with a never-ending init container, scanned by Trivy Operator; state in Redis; a polling runner | `ScanPodSpecBuilder.cs:7-11`; `OnDemandScanRunnerHostedService.cs:17-26` | Medium |
| BFF-style OIDC: code+PKCE, server-side sessions, no tokens in the browser, optional and off by default; OpenIddict and Redis sessions rejected | `AuthenticationServiceRegistrationExtensions.cs:26-85`; `docs/work/oidc-authentication.md:475-478` | Medium |
| Cross-site protection by same-origin middleware plus a CORS allow-list, rather than anti-forgery tokens | `SameOriginRequestMiddleware.cs:1-70`; `ApiServiceRegistrationExtensions.cs:131-154` | Low |
| External enrichment fetched in-process on timers and cached in memory | `CveEnrichmentServiceRegistrationExtensions.cs:59-96`; `EndOfLifeServiceRegistrationExtensions.cs:60-75` | Low |
| A frontend client generated from OpenAPI, with the spec committed and fetched by hand from Swagger | `src/frontend/build/preBuild.js`; `src/frontend/package.json:12` | Low |
| Angular, Optimus UI, and Tailwind; datasets filtered in the browser; settings in localStorage with client-side migrations | `src/frontend/package.json:23-45`; `core/migration/migration.service.ts` | High |
| Serilog to the console; OpenTelemetry; a Prometheus pull endpoint on a separate port | `serilog.config.json:10-26`; `TrivyOperatorDashboardHostConfiguration.cs:28-39` | Low |
| A multi-arch image on GHCR, signed with cosign; Helm and a static manifest; manual-only CI | `.github/workflows/docker-publish.yml`; `deploy/` | Medium |

No ADRs exist in this repository yet (`docs/adrs/` absent).

---

## Open questions

1. **Spec authority:** is `docs/main-doc.md:87-160` the binding spec for history? If yes, risks 2-4 and 6 are bugs; risk 5 is a deliberate 2.0 change, so the doc needs updating there. If not,
   which of the code or the spec is right on the compound key, the per-namespace scope, the `lastSeenAt` refresh, and
   `KeepLast`?
2. **History refresher:** is the unbounded retry intentional, for example to keep the timeline consistent at any
   cost? Should a persistent failure stall the report pipeline, or skip and record the event?
3. **History metric:** does `history.cve_changes.count` currently increase on new snapshots on a real cluster?
   Risk 2 says it does not.
4. **Phantom occurrences (risk 7):** does Trivy Operator ever change the image digest of an existing CR? Has a
   phantom occurrence been observed?
5. **Deploy manifests:** is the `KUBERNETES__TRIVYUSE*` mismatch known? Will the 2.0 chart add Scan on Demand,
   authentication in the static manifest, a neutral storage class, and backward compatibility with the 1.9 values?
6. **Readiness:** should readiness wait for the initial lists of the watchers? What should liveness do on a quiet
   cluster?
7. **Authorization:** what is the target model (roles from `ICurrentUser`, `docs/work/oidc-authentication.md:468`)?
   Until then, should state-changing endpoints and Scan on Demand require authentication or a flag?
8. **Multi-context:** the owner's notes leave five questions open (`docs/work/feature-multi-context-notes.md:79-85`).
   Does the planned per-context pipeline also have to fix risks 8 and 9 first?
9. **Scale targets:** how many images, CRs, and namespaces must one instance handle, and at what memory budget
   (320-500 MB today)? This decides whether risks 15-17 matter now.
10. **Tests:** is the lack of tests and CI gates accepted? Which subsystem should get regression tests first?
11. **Defaults:** should `appsettings.json` ship with History on, a private Redis IP, `AllowAnyCve=true`, and every
    external feed on?
12. Not certain, please verify: backup of the Valkey PVC, and Redis authentication for external Redis in real
    deployments.
