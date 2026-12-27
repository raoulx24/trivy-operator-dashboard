# Existing system map: trivy-operator-dashboard

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25. Replaces the map of 2026-11-29 (commit `d69abcc0`); 77 commits and 1577 changed files lie in
  between.
- **Stance:** independent review. Every claim of the previous map was checked again against the code, and corrected
  where it failed. "Inferred" marks reasoning that was not run.
- **Not read, or only sampled:**
  - Backend:
    - the bodies of `HomeService.cs` (1898 lines), `HomeSearchService.cs`, and `HomeTimelineService.cs`, apart from the
      data-health method;
    - `Application/Trivy/Queries` (mappers and query services);
    - `VulnerabilityReportsHistoryV2Migration.cs` (719 lines), apart from its keys, its order, and how it resumes;
    - the KEV, EPSS, EUVD, CVE.org, NVD, and OSV clients; the end-of-life matching;
    - the second half of `ImageUpdatesTimedHostedService.cs` (791 lines);
    - the file repository readers and the CRD schema models (`Infrastructure/Trivy/Schema`).
  - Frontend: `features/dashboard` (19k lines) and `shared/ui` (23k lines) were read by structure only;
    `features/history-reports`, `features/scan-on-demand`, and `src/demo` were sampled.
  - Other: `tools/`, `media/`, and most of `docs/wiki/` (31 pages) were searched, not read.
- **Not run:** the backend build, the app, a cluster, Redis, an identity provider. `helm template` (4.3.3) was run
  offline on the chart. Small test programs, outside the repository, checked how the app's configuration is read, in
  which unit request durations are recorded, how metrics with the same or with too many labels are exported, which JSON
  resolver answers, which commands the Redis client sends and which rights they need, how a failing initial list is
  retried, how the bell removes an alert (risks 1, 4, 6, 18, 19, and 20), and what the retention of 1.9 and 2.0 deletes
  ([upgrading.md](upgrading.md) §3.1). All diagrams of this folder were parsed with Mermaid 11.17.2.

Companion documents in this folder go deeper on single topics; see [README.md](README.md), which also explains the
short paths used in the evidence. This map says what exists. It authorizes no work.

---

## Purpose

A read-mostly web dashboard over the security reports that Aqua Security's Trivy Operator writes as Kubernetes custom
resources. It covers all twelve report kinds (`Composition/appsettings.json:46-59`), with browse, filter, export,
compare, and dashboard views (`README.md:20-34`). On `release/2.0.0` it adds:

- vulnerability report history: snapshots and CVE deltas over time (`docs/main-doc.md:56-160`);
- a home page: new and fixed vulnerabilities, known-exploited CVEs, EPSS, end of life, tag drift, and where-is search
  (`Api/Home/Controllers/HomeController.cs:23-548`);
- CVE enrichment from KEV, EPSS, and EUVD; CVE details from CVE.org or NVD; details of the other advisories (GHSA, GO,
  DLA, ...) from OSV.dev (`Api/AdvisoryDetails/Controllers/AdvisoryDetailsController.cs:7-11`);
- OS end of life from endoflife.date;
- image updates: whether a tag moved upstream, and which newer tags exist, asked of the image registries
  (`Application/ImageUpdates/Services/ImageUpdatesTimedHostedService.cs:19-36`);
- digest lifetimes: when each digest and tag was seen in the cluster and in the registry
  (`Infrastructure/DigestLifetimes/Stores/DistributedCacheDigestLifetimeStore.cs:16-19`);
- overviews that join everything known about one image, or about one vulnerability;
- Scan on Demand of images not running in the cluster (`docs/work/scan-on-demand.md:3`);
- optional OIDC sign-in (`docs/work/oidc-authentication.md:3`);
- a static demo build of the frontend, with a fake backend in the browser (`src/frontend/package.json:8`).

The README still says authentication, history, and on-demand scans are out of scope (`README.md:63-66`). The behaviour
of history has a written "Business Rules Specification" (`docs/main-doc.md:87-160`); the wiki pages under `docs/wiki/`
describe the other features. Mismatches between text and code are listed under Risks.

Known constraint, stated by the owner: memory is the binding constraint, at 320-500 MB for one cluster
(`docs/work/feature-multi-context-notes.md:61`).

---

## Components and boundaries

### Deployable units

| Unit | What | Evidence |
|------|------|----------|
| Dashboard container | One ASP.NET Core process: the API, two SignalR hubs, background workers, and the built Angular SPA in `wwwroot` | `build/dockerfile:33-39`; `Composition/Api/ApiEndpointExtensions.cs:10-18` |
| Valkey sidecar (optional) | `valkey-server --bind 127.0.0.1 --save 60 100`, RDB on a PVC | `deploy/helm/trivy-operator-dashboard/templates/deployment.yaml:443-460` |
| Scan pods (runtime) | Pods created by the dashboard in the scan namespace; Trivy Operator scans them | `Infrastructure/ScanOnDemand/Kubernetes/ScanPodClient.cs:17-73` |

The deployment strategy is `Recreate` with one replica (`templates/deployment.yaml:12-13`, `values.yaml:264`). Several
components need a single instance:

| Component | Evidence |
|-----------|----------|
| In-memory sessions | `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:61-62` |
| Scan runner ("single replica only") | `Application/ScanOnDemand/HostedServices/OnDemandScanRunnerHostedService.cs:26` |
| Data-protection keys (emptyDir) | `templates/deployment.yaml:465-470` |
| Persistence migrator (no lock) | `Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:12-31` |
| All in-memory report stores | see "In-memory storage model" |

### Backend layering

The backend is five projects (`src/backend/TrivyOperator.Dashboard.sln`), split out of a single project after the
previous map. The compiler now enforces the direction of the references:

| Project | References | .cs files | Lines |
|---------|------------|-----------|-------|
| `Domain` | nothing | 194 | 6.4k |
| `Application` | `Domain` | 352 | 22.1k |
| `Infrastructure` | `Domain`, `Application` | 313 | 17.9k |
| `Api` | `Application` | 67 | 3.1k |
| `Composition` (the executable, assembly `TrivyOperator.Dashboard`) | all | 57 | 5.3k |

`Domain/DDD.md` and its two siblings only link to Microsoft's DDD guidance.

- **Domain:** immutable records for reports, value objects (`Digest`, `Uid`, `ContextName`, `NamespaceName`, `CveId`,
  ...), and store abstractions (`Domain/Shared/Stores/Abstractions/IResourceStore.cs:3-16`). Key modelling choices:
  - **Image-centric reports.** `VulnerabilityReport`, `SbomReport`, and `ExposedSecretReport` are keyed by image
    digest, not by the CR's uid (`Domain/Trivy/Entities/VulnerabilityReport.cs:20`). Many CRs (workload × container ×
    namespace) fold into one domain report with a list of `Occurrences`; the newest CR provides the payload (lines
    30-51). The other kinds are keyed by `Uid`. A CR without a digest gets the placeholder `"n/a"`
    (`Domain/Trivy/ValueObjects/Shared/Digest.cs:5-13`), see risk 10.
  - **Slim/detail split.** The vulnerability and security-assessment kinds have `*Slim` twins. The shared payload
    (vulnerability definitions, package vulnerabilities, checks) lives once, in detail stores (`Domain/Shared/Details`).
- **Application:** the event-pipeline contracts and processors, query services that produce the API DTOs, background
  (hosted) services, and the logic of history, home, scan on demand, enrichment, image updates, digest lifetimes, and
  end of life.
- **Infrastructure:**
  - Kubernetes list/watch sessions and their failure classification;
  - in-memory caches with a codec;
  - Redis stores and the migrator;
  - HTTP clients: GitHub, endoflife.date, CVE.org, NVD, OSV.dev, KEV, EPSS, EUVD, and the image registries;
  - authentication, and the web security middleware.
- **Composition:** the composition root. Every feature has a `*CompositionResolver` that turns configuration into a
  mode, then registers real or `*Null*` implementations (for example
  `Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:164-206`).

### Operating modes

Modes are resolved once at startup and are mutually exclusive:

| Mode | Selected by | Reports come from | Features available | Evidence |
|------|-------------|-------------------|--------------------|----------|
| Default context (default) | `Kubernetes:UseDefaultContext=true` | Watchers → event pipeline → in-memory stores | Everything | `Composition/Kubernetes/KubernetesCompositionResolver.cs:14-15`; `TrivyReportServiceRegistrationExtensions.cs:211-269` |
| Multi-context | `UseDefaultContext=false` | Listed on request for the context in the `X-Kubernetes-Context` header, cached until 10 idle minutes or 30 minutes of age (`InMemoryCache:MultiContextReports`) | No Home, History, Scan on Demand, Image Updates, Digest Lifetimes, CVE Enrichment, Vulnerability Overview, or watcher state; end of life stays empty | `TrivyReportServiceRegistrationExtensions.cs:271-310`; `Infrastructure/Kubernetes/Contexts/HttpHeaderKubernetesContextResolver.cs:10`; `Composition/appsettings.json:134-155` |
| File repository | `FileRepository:BasePath` set | Report JSON files on disk (Trivy Operator's `alternateReportStorage`), cached 10 idle or 60 minutes | As multi-context; only the kinds with a `*CrSubpath`, and through the chart only some of those (risk 4) | `TrivyReportServiceRegistrationExtensions.cs:312-349`; `Composition/Trivy/TrivyReportCompositionResolver.cs:18-28` |

Each report kind can also be turned off (`EnabledTrivyReports:<Kind>`). A disabled kind registers null services and a
`NullResourceRepository` (`TrivyReportServiceRegistrationExtensions.cs:192-201`).

### Default-context data flow (the core of the system)

```text
K8s API --list(paged)/watch--> KubernetesWatchSession (per type x scope)
   -> KubernetesEventPublisher: namespace policy guard, materialize CR -> domain report
   -> bounded Channel (Queues:Capacity=100, FullMode=Wait)            [backpressure into the watcher]
   -> EventDispatcher: one event at a time, processors in stages by priority; a stage starts when the previous ended
        stage 10  DetailsCollector subclasses (vulnerability data, checks, SBOM purls -> details stores)
        stage 50  SlimProjectionProcessor -> ResourceStoreUpdater (slim store)
                  EventPipelineMetricsProcessor, WatcherStateEventProcessor (alerts, /watcher-status)
                  VR only: VulnerabilityReportsHistoryRefresher (Redis) -> history queue -> metrics processor
                  VR only: DigestLifetimeCollector (Redis)
                  VR/CVR:  FixedVersionHistoryCollector (Redis), EolSubjectCollector
   -> Query services <- HydratingResourceProvider (slim + details) <- controllers <- Angular
```

Evidence:

| Step | Evidence |
|------|----------|
| Watch session | `Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSession.cs:18-203` |
| Publisher | `Infrastructure/Kubernetes/EventPipeline/Services/EventPublishers/KubernetesEventPublisher.cs:42-91` |
| Queue | `Infrastructure/BackgroundQueues/BackgroundQueue.cs:14-69`; `Composition/appsettings.json:63-65` |
| Stages | `Application/Shared/EventPipeline/EventProcessors/Abstractions/EventProcessorPriorities.cs:8-11` |
| Dispatcher | `Application/Shared/EventPipeline/EventDispatchers/EventDispatcher.cs:14-110` |
| Store updater | `Application/Kubernetes/EventPipeline/EventProcessors/ResourceStoreUpdater.cs:16-50` |
| Details | `Application/Shared/Details/KubernetesEventProcessors/DetailsCollector.cs:9-20`; `SlimProjectionProcessor.cs:8-31` |
| Hydration | `Application/Shared/Details/Providers/HydratingResourceProvider.cs:5-54` |
| History processors | `Composition/History/HistoryServiceRegistrationExtensions.cs:89-135` |

Dispatcher semantics: a processor that throws is logged and the next stage still runs, so a failed detail write does not
keep the report out of its store (`EventDispatcher.cs:90-110`). A fault of the loop itself is logged as critical, and
the loop is not restarted (lines 48-58).

Watch-session semantics:

- Stored data is cleared ("Flushed") only on 410 Gone or on stop. Any other failure keeps the data and the
  resourceVersion, and the watch resumes after a delay (`KubernetesWatchSession.cs:18-23,82-102,185-193`).
- A paged initial list that fails midway retries the same page when the failure is retryable in place (throttled,
  server-transient, transport, unauthorized). Otherwise the partial state is flushed before the next list (lines
  116-122, 244-274).
- Watch timeouts are jittered (lines 397-402). An object whose JSON cannot be read is skipped and logged (lines
  287-306); an object that cannot be mapped is not, see risk 6.
- Initial lists share a throttle (`MaxConcurrentInitialLists: 2`, `Composition/appsettings.json:69`).
- Watches request bookmarks (`Infrastructure/Kubernetes/Services/NamespacedCustomResourceService.cs:130,177`), and a
  bookmark refreshes the watcher state
  (`Infrastructure/Kubernetes/WatcherStates/Services/WatcherStateEventProcessor.cs:42-48`).
- Namespaced kinds use one cluster-wide watcher per type, or one per type and namespace when `NamespaceList` is set
  (`Application/Kubernetes/EventPipeline/EventPipelineStarters/NamespacedWatchersStarter.cs:21-58`). Exclusions use a
  `metadata.namespace!=` field selector (`Application/Kubernetes/Namespaces/NamespacePolicy.cs:27-30`). The policy is
  fixed at startup (line 14).
- The namespaces themselves are not watched. Without a `NamespaceList`, `GET /api/kubernetes-namespaces` answers with an
  empty list in this mode (`Composition/Kubernetes/KubernetesServiceRegistrationExtensions.cs:99-109`).

### In-memory storage model

- **Two-level dictionaries:** `ContextName → (Key → CacheEntry)`
  (`Infrastructure/Caching/InMemory/TrivyReports/InMemoryEntityCache.cs:26-41`).
- **Entry encoding:** a `CacheEntry` holds the report summary plus `EncodedDetails`, the heavy part encoded with
  Brotli+MemoryPack (`TrivyReportServiceRegistrationExtensions.cs:120`,
  `Infrastructure/Caching/CacheEntityCodec/Codecs/BrotliMemoryPackCacheEntityCodec.cs`).
- **Decode cost:** `GetResources` decodes every entry; `GetResourceSummaries` returns only the summaries
  (`InMemoryEntityCache.cs:101-189`).
- **Concurrency:** writes are lock-free compare-and-swap loops. Image reports merge occurrences on upsert, remove the
  CR's uid from every other digest, and drop one occurrence on delete; the whole report goes when its last occurrence
  is removed (`Infrastructure/Caching/InMemory/TrivyReports/InMemoryImageReportCache.cs:20-46,79-98`).
- **Detail stores:** touched on every report event, at most once per `TouchRefreshInSeconds` (60). A housekeeping
  service removes details that no stored report references and that were not touched within `GraceInHours` (1)
  (`Application/Shared/Details/Options/DetailsOptions.cs:9-15`,
  `Application/Shared/Details/Services/DetailsHousekeepingHostedService.cs:14-19`).
- **Ambient context:** the store reads the Kubernetes context from an ambient resolver, not from the event
  (`InMemoryEntityCache.cs:28`). The owner's notes say this blocks running the pipeline per context
  (`docs/work/feature-multi-context-notes.md:47-57`).

### Background (hosted) services

| Service | What it does | Evidence |
|---------|--------------|----------|
| Event pipelines | Watchers and dispatchers | `Composition/Kubernetes/KubernetesServiceRegistrationExtensions.cs:150` |
| Watcher state | Every minute: detects stale or red watchers and recreates them after about 720 s | `Infrastructure/Kubernetes/WatcherStates/HostedServices/WatcherStateCacheTimedHostedService.cs:19,38` |
| Details housekeeping | One per detail type | `TrivyReportServiceRegistrationExtensions.cs:764-772` |
| History retention | Every `RunIntervalInMinutes`; four digests in parallel; stale images only when every vulnerability watcher is green | `Application/History/VulnerabilityReportsHistory/Retention/VulnerabilityReportsHistoryRetentionTimedHostedService.cs:113-198` |
| Fixed-version housekeeping | Removes the pairs unused for 72 h | `Composition/History/HistoryServiceRegistrationExtensions.cs:123-134`; `DetailsOptions.cs:13` |
| Digest lifetimes retention | Hourly; never removes a running digest | `Application/DigestLifetimes/Services/DigestLifetimeRetentionTimedHostedService.cs:14-19` |
| Image updates | Every minute, at most 200 registry requests; plus a watcher of the mappings file | `Composition/ImageUpdates/ImageUpdatesServiceRegistrationExtensions.cs:117-123` |
| Scan runner | Every 5 s, or at once on a submit | `OnDemandScanRunnerHostedService.cs:17-26` |
| CVE enrichment | KEV, EPSS, and EUVD fetchers plus housekeeping | `Composition/CveEnrichment/CveEnrichmentServiceRegistrationExtensions.cs:67-98` |
| End of life | Fetcher | `Composition/EndOfLife/EndOfLifeServiceRegistrationExtensions.cs:77-83` |
| GitHub releases | Cache refresh | `Composition/GitHub/ReleasesServiceRegistrationExtensions.cs:58` |
| Redis connection | Connection provider | `Composition/DistributedCache/DistributedCacheServiceRegistrationExtensions.cs:49-50` |

Job status is reported through `IJobStatusRegistry` and shown on the home page, for example
`DetailsHousekeepingHostedService.cs:45-51`.

### Frontend

500 files and about 61k lines in `src/frontend/src/app`:

| Folder | Files | Lines |
|--------|-------|-------|
| `core` (layout, logging, migration, motion, persistence, SignalR, state) | 46 | 3.2k |
| `features/dashboard` | 86 | 19.0k |
| `features/trivy-reports` | 83 | 5.6k |
| other features (scan on demand, history, image updates, settings, about, alerts, ...) | 43 | 6.6k |
| `shared/ui` | 194 | 23.3k |
| other `shared` code and `themes` | 43 | 2.8k |

- **App setup:** standalone Angular 22 components (94 of 135 use `OnPush`), signals, and lazy routes
  (`src/frontend/src/app/app.routes.ts:3-63`). Three HTTP interceptors: error logging, the context header, and session
  expiry (`src/frontend/src/app/app.config.ts:32-40`).
- **Startup:** the app waits on a boot screen until the backend answers, retrying for ever with a 10-second cap, then
  loads the settings, the version, and the user, and applies the table migrations
  (`src/frontend/src/app/core/services/main-app-init.service.ts:42-98`).
- **Data loading:** report pages extend a base component that loads the whole dataset of a kind
  (`features/trivy-reports/vulnerability/cluster-vulnerability-reports/cluster-vulnerability-reports.component.ts:55`).
  Filtering and sorting happen in the browser, with Optimus UI tables and virtual scroll in flex mode
  (`shared/ui/trivy-table/trivy-table.component.html:25-26`). Inferred: payload size grows linearly with cluster size;
  there is no server-side paging.
- **Local state:** user settings and table layouts go through `PersistenceService`, whose only store is `localStorage`
  (`core/persistence/persistence.service.ts:1-28`, `core/persistence/local-storage-persistence.service.ts:7-40`), with
  versioned migrations of saved tables (`core/migration/migration.service.ts:38-43`). The selected Kubernetes context
  is also kept there (`core/state/kubernetes-context-state.service.ts:52,88-90`).
- **Session expiry:** a 401 from the backend triggers a one-shot redirect to `auth/login?returnUrl=~/…`, with a
  30-second loop guard in `sessionStorage` (`core/services/session-redirect.service.ts:16-40`). The backend accepts
  only local return URLs (`Api/Authentication/Controllers/AuthenticationController.cs:26`).
- **SignalR:** `core/signalr/resilient-hub-connection.ts:28-35` retries the first start too, and stops on a 401.
- **API client:** generated by ng-openapi-gen from `backend-api.yaml` into git-ignored `src/api`
  (`src/frontend/build/preBuild.js:6-26`, `src/frontend/.gitignore:46-47`). The base URL is `./`
  (`src/frontend/src/environments/environment.prod.ts:3`). The dev proxy forwards `/api`, `/auth`, OIDC callbacks,
  `/swagger`, and the hubs to `localhost:5032` (`src/frontend/proxy.conf.js:9-27`).
- **Demo build:** `src/demo` (1.7k lines) answers every API call from recorded data through a router interceptor
  (`src/frontend/src/demo/http/demo-backend.interceptor.ts`); only `npm run build:demo` includes it.

---

## Interfaces (APIs, events, CLIs, files)

### HTTP API

31 controllers with 134 actions. The 132 JSON operations match the committed OpenAPI file exactly
(`src/frontend/backend-api.yaml`, 101 paths; compared by script on 2026-12-25). The other two are the browser
redirects under `/auth`.

- **Report kinds:** one controller per kind under `/api/<kind>-reports`. Common routes: list, `{uid}`, and
  `denormalized` (flattened rows for tables). The image kinds add `grouped-by-image[/minimal|/{digest}]`, and the
  namespaced kinds add `active-namespaces` (for example
  `Api/Trivy/Controllers/VulnerabilityReportsController.cs:9-11`).
- **SBOMs:** CycloneDX and SPDX per digest, plus `POST export`, which returns a zip
  (`Api/Trivy/Controllers/SbomReportController.cs:30-82`).
- **Home:** 40 aggregate GETs (`Api/Home/Controllers/HomeController.cs:23-548`), backed by a 30-second
  `ActiveVulnerabilityTableCache` that builds one table at a time
  (`Application/Home/Services/ActiveVulnerabilityTableCache.cs:5-45`). Home exists only in default-context mode
  (`Composition/Home/HomeServiceRegistrationExtensions.cs:22-35`).
- **History:** `GET /api/vulnerability-reports-history`, `denormalized`, `cve-deltas[/{digest}]`, `POST snapshots` (a
  read, sent as POST), and `POST reprocess-snapshots`, which recomputes every snapshot and answers with the exception
  text when it fails (`Api/History/Controllers/VulnerabilityReportsHistoryController.cs:15-142`).
- **Scan on Demand:** submit, list, read, cancel, and delete scans; read and delete a result, with its SBOM in
  CycloneDX or SPDX. Every route answers 404 while the feature is off
  (`Api/ScanOnDemand/Controllers/ScanOnDemandController.cs:9-224`).
- **Image updates:** list, by digest, `tag-builds`, and `POST rebuild`
  (`Api/ImageUpdates/Controllers/ImageUpdatesController.cs:11-41`).
- **Overviews:** `image-overview/digest[/check]` and `vulnerability-overview/{id}`
  (`Api/ImageOverview/Controllers/ImageOverviewController.cs:11-39`,
  `Api/VulnerabilityOverview/Controllers/VulnerabilityOverviewController.cs:12-19`).
- **CVE and advisory details:** `cve-details/{cveId}` and `advisory-details/{id}`. Both answer 400 for an invalid id
  and 404 when the id is not in the current reports, unless `AllowAnyCve` / `AllowAnyId` is on (off in
  `Composition/appsettings.json:229,242`; the chart turns `allowAnyCve` on, `values.yaml:190`)
  (`Api/CveDetails/Controllers/CveDetailsController.cs:11-19`, `AdvisoryDetailsController.cs:13-51`).
- **Operations:**

  | Route | Evidence |
  |-------|----------|
  | `POST end-of-life/rebuild` | `Api/EndOfLife/Controllers/EndOfLifeController.cs:34` |
  | `POST cve-enrichment/rebuild` | `Api/CveEnrichment/Controllers/CveEnrichmentController.cs:28` |
  | `GET watcher-status`, `POST watcher-status/recreate` | `Api/Kubernetes/Controllers/WatcherStatusController.cs:12-17` |
  | `GET backend-settings` (feature flags) | `Api/BackendSettings/Controllers/BackendSettingsController.cs:11-14` |
  | `GET app-versions`, `GET kubernetes-contexts`, `GET kubernetes-namespaces`, `GET alerts`, `GET severities` | one controller each |
- **Auth:** `GET /auth/login`, `GET /auth/logout`, and `GET /api/auth/me`
  (`Api/Authentication/Controllers/AuthenticationController.cs:11-61`, `CurrentUserController.cs:8-18`).
- **Errors:** responses are ProblemDetails (`Composition/Api/ApiServiceRegistrationExtensions.cs:61`). Content
  negotiation can return XML (lines 206-211).

### Real-time

| Hub | Messages | Evidence |
|-----|----------|----------|
| `/alerts-hub` | `ReceiveAddedAlert` and removal, broadcast to `Clients.All`; replays current alerts on connect | `Api/Alerts/Hubs/AlertsHub.cs:9-19`; `Api/Alerts/Publishers/AlertPublisher.cs:21,36` |
| `/scan-on-demand-hub` | `ScansChanged`, broadcast | `Api/ScanOnDemand/Hubs/ScanOnDemandHubNotifier.cs:16` |

Both hubs close when the session expires (`Composition/Api/ApiEndpointExtensions.cs:14-16`).

### Operational endpoints

- **Health:** `/healthz/live` fails if any green watcher has had no event for (`WatchTimeoutInSeconds` × 1.1 + 120)
  seconds, which is 780 by default (`Api/Kubernetes/HealthChecks/WatchersLivenessHealthCheck.cs:15-30`). Bookmarks
  keep a quiet cluster fresh. `/healthz/ready` always answers healthy (`WatchersReadinessHealthCheck.cs:11`,
  `// TODO: Add logic`).
- **Metrics:** Prometheus `/metrics`, answered only on the configured port in production
  (`Composition/Observability/ObservabilityEndpointExtensions.cs:14-23`). OTLP export is optional. The custom metrics:

  | Metric (without the `trivyoperatordashboard.` prefix) | Labels | Evidence |
  |-------|--------|----------|
  | `watcher.processed_messages.count` | see [operations.md](operations.md) | `Infrastructure/Metrics/MetricsClient.cs:16-20` |
  | `cache.size` | `value_kind`, `value_type`, and `key_name` for the report stores | `Infrastructure/Caching/ConcurrentCache/Cache.cs:17-22,126-127`; `ResourceDictionaryCache.cs:13-28` |
  | `history.cve_changes.count` | `resource_kind`, `registry`, `repository`, `tag`, `severity`, `change_type` | `Application/History/VulnerabilityReportsHistory/Metrics/VulnerabilityReportsHistoryMetrics.cs:16-54` |
  | `history.new_pairs.count`, `history.new_fixes.count` | `resource_kind`, `severity` | `Application/History/FixedVersionHistory/Metrics/FixedVersionHistoryMetrics.cs:19-45` |
  | `image_updates.rebuilds.count`, `image_updates.newer_tags.count` | `registry`; `registry`, `kind` | `Application/ImageUpdates/Metrics/ImageUpdatesMetrics.cs:18-39` |
  | `end_of_life.base_os.images` | `context_name`, `state` | `Application/EndOfLife/Metrics/EndOfLifeMetrics.cs:35-77` |
- **Swagger:** outside production only (`ObservabilityEndpointExtensions.cs:25-34`).

### Kubernetes

| Interaction | Scope | Evidence |
|-------------|-------|----------|
| list/watch | `aquasecurity.github.io/*` | `deploy/helm/trivy-operator-dashboard/templates/clusterrole.yaml:6-12` |
| list, get namespaces | Listed in multi-context mode only; the scan namespace is read once when Scan on Demand is on. The chart also grants `watch`, which nothing uses | `Infrastructure/Kubernetes/Services/NamespacedResourceService.cs:23`; `Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:103` |
| create/get/list/delete pods | Scan namespace only, from a Role the chart creates; checked at startup with `SelfSubjectAccessReview`. A failed check turns Scan on Demand off and the app keeps running | `templates/role-scan-on-demand.yaml:1-30`; `Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:23-92` |

### Files

| File | Purpose | Evidence |
|------|---------|----------|
| kubeconfig | Optional, mounted with `subPath`; the chart mounts it at the wrong path, see risk 2 | `templates/deployment.yaml:425-429` |
| File-repository report folders | Report input in file-repository mode | `Composition/appsettings.json:80-94` |
| End-of-life mappings | Defaults plus an optional override, reloaded on change | `Composition/endoflife.config.json`; `Composition/Configuration/TrivyDashboardConfigurationReader.cs:28-35` |
| Image-update mappings | Optional registry and repository mappings, reloaded on change | `TrivyDashboardConfigurationReader.cs:37-44`; `templates/configmap-registries.yaml` |
| Registry credentials | Optional folder of docker config files, read again every 60 s | `Infrastructure/ImageUpdates/Credentials/DockerConfigFolderCredentialProvider.cs:10-26` |
| Scan pod template | Optional (`ScanOnDemand:PodTemplateFile`) | `Application/ScanOnDemand/Options/ScanOnDemandOptions.cs:24-27` |
| Serilog configuration | Console sink; the file sink is present but disabled | `Composition/serilog.config.json:18` |
| Data-protection keys | Written when `KeysPath` is set | `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:126-142` |

### Outbound HTTP

Every source except OTLP is on by default:

| Source | What is sent | Evidence |
|--------|--------------|----------|
| GitHub API (update checks) | nothing but the request | `Composition/appsettings.json:156-160` |
| endoflife.date | product names | `Composition/appsettings.json:164` |
| Image registries of the running images | repository and tag names; the credentials of a matching docker config | `Composition/appsettings.json:172-195`; `Infrastructure/ImageUpdates/Services/RegistryClient.cs:18-22` |
| CISA KEV | nothing but the request | `Composition/appsettings.json:201` |
| FIRST EPSS | the CVE ids of the cluster | `Composition/appsettings.json:209` |
| ENISA EUVD | nothing but the request | `Composition/appsettings.json:218` |
| CVE.org or NVD | the CVE id asked for | `Composition/appsettings.json:228-236` |
| OSV.dev | the advisory id asked for | `Composition/appsettings.json:240-247` |
| OTLP exporter | traces and metrics | `Composition/appsettings.json:248-262` |

Every client has a per-request timeout from its settings; GitHub's has only the default of `HttpClient`, 100 seconds
(`Infrastructure/GitHub/Services/GitHubClient.cs:9-36`). No Polly or resilience policy is attached anywhere, although
`Microsoft.Extensions.Http.Polly` is referenced
(`src/backend/TrivyOperator.Dashboard.Infrastructure/TrivyOperator.Dashboard.Infrastructure.csproj`). Retries come from
each hosted service's `ErrorTtlInMinutes` instead.

---

## Data stores and schemas

### In memory (default context): the primary store for live data

The live data lives in the slim report dictionaries, the detail stores, enrichment caches, end-of-life caches, the
image-update results, the GitHub release cache, watcher state, alerts, job status, and sessions. None of it survives a
restart, and after a restart every watcher re-lists from the API server. Inferred: the startup cost scales with the
total size of all CRs, and SBOMs are paged at 20 for that reason (`Composition/appsettings.json:71-73`; the owner
reports SBOMs average about 200 KB, `docs/work/feature-multi-context-notes.md:44`).

### Redis/Valkey: History, fixed-version history, digest lifetimes, Scan on Demand, migrations

**Client:** StackExchange.Redis. One connection is shared through `DistributedCacheConnectionProvider`, and
`DistributedCacheExecutor` retries only connection and timeout errors
(`Infrastructure/Caching/Distributed/DistributedCacheExecutor.cs:20-56`). The default is 5 retries with decorrelated
jitter, from 50 ms to 1 s (`Composition/appsettings.json:109-113`).

**Startup:** when History or Scan on Demand is on, startup blocks for up to about 60 seconds until Redis answers a ping,
then fails (`Composition/DistributedCache/DistributedCacheCompositionResolver.cs:8-11`,
`Composition/DistributedCache/DistributedCacheStartupChecks.cs:8-97`).

**Key layout:**

| Keys | Type and content | Evidence |
|------|------------------|----------|
| `vr:{<digest>}:<cvesHash>` (`:` in the digest becomes `_`) | Hash: metadata, `firstSeenAt`, `lastSeenAt`, `cvesDeltas`, the encoded vulnerabilities, `codec` | `Infrastructure/History/Stores/DistributedCacheKeyExtensions.cs:20-41`; `DistributedCacheVulnerabilityReportsHistoryStore.cs:32-38` |
| `vr:digests` (set) | Digest index | `DistributedCacheKeyExtensions.cs:14` |
| `fv:{<vulnId>\|<package>}`, `fv:changes` (sorted set), `fv:startedAt` | Fixed-version history: one hash per CVE and package pair | `Infrastructure/History/Stores/DistributedCacheFixedVersionHistoryStore.cs:15-40` |
| `dl:digests` | Digest lifetimes: one hash, one JSON value per digest | `Infrastructure/DigestLifetimes/Stores/DistributedCacheDigestLifetimeStore.cs:16-25` |
| `sod:scan:<id>`, `sod:scans`, `sod:result:{<digest>}`, `sod:result:{<digest>}:scans` | Scans and results, with TTLs (default `ResultTtlHours` 168) | `Infrastructure/ScanOnDemand/Stores/ScanOnDemandKeys.cs:10-26`; `DistributedCacheOnDemandScanStore.cs:24-46` |
| `persistence:migrations` | Migration history | `Infrastructure/History/Migrations/Migrator/PersistenceMigrationHistoryStore.cs:13` |

**Snapshot identity:** a snapshot is keyed by `(Digest, CvesHash)`
(`Domain/History/VulnerabilityReportsHistory/ValueObjects/SnapshotKey.cs:5`). The namespace is not part of the key;
namespaces are a merged set in the metadata.

**Hashes** (`Domain/History/VulnerabilityReportsHistory/Hashes/VulnerabilityHashExtensions.cs`):

- `CvesHash` is SHA-256 over the `CVE id|severity` pairs, sorted by id (lines 11-23).
- `VulnerabilitiesHash` is SHA-256 over fixed version, package name, CVE `Modified` date, and score, ordered by id,
  package, installed version, and target (lines 25-47).

**How a report becomes a snapshot**
(`Application/History/VulnerabilityReportsHistory/KubernetesEventProcessors/VulnerabilityReportsHistoryRefresher.cs`):

| Case | Result | Lines |
|------|--------|-------|
| First report of a digest | Snapshot stored, deltas 0, not counted in the metric | 142-146 |
| Same as the latest snapshot | Only `lastSeenAt` and the metadata move | 148-161, 408-417 |
| Older report of a known snapshot | Ignored | 163-172 |
| New set of CVEs | New snapshot, deltas against the previous one, metric | 178-219 |
| Same CVEs, other scores or fixes | The snapshot's content is replaced | 221-249 |
| A known set becomes the latest again | The snapshot moves, its neighbours' deltas are recomputed, metric | 251-344 |

**Consistency:**

- Optimistic WATCH-style transactions (`CreateTransaction` with `AddCondition`) guard codec upgrades, delta updates,
  the fixed-version deletes, and the digest-lifetime merges
  (`DistributedCacheVulnerabilityReportsHistoryStore.cs:145-158,186-187`;
  `DistributedCacheFixedVersionHistoryStore.cs:343-346`; `DistributedCacheDigestLifetimeStore.cs:134-140`).
- Most other writes are plain or batched. There is no Lua and no distributed lock.

**Lookups:** the snapshots of a digest are found with `SCAN MATCH vr:{<digest>}:*` over the whole keyspace, page size
1000, then three reads per match (`DistributedCacheVulnerabilityReportsHistoryStore.cs:225-310`,
`Infrastructure/Caching/Distributed/DistributedCachePrimitives.cs:281-319`), see risk 9.

**Codecs:** JSON or MemoryPack, each optionally Brotli. Each entry records the codec that wrote it, and there is a
default-codec upgrade path (`DistributedCacheVulnerabilityReportsHistoryStore.cs:86-173`).

**Migrations:**

- A custom runner runs before the app serves (`Composition/Program.cs:72`). Migrations are ordered by `Order`; ties run
  in random order (`Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:99-104`).
- Status is recorded as Started, Finished, or Error; a failure stops startup (lines 33-80). There is no lock, which
  assumes a single instance.
- Two migrations exist: `VulnerabilityReportsHistoryV2Migration` (order 10, per-namespace to per-digest keys;
  `Infrastructure/History/Migrations/VulnerabilityReportsHistoryV2Migration.cs:45-46`) and
  `DigestLifetimeV1Migration` (order 20, builds the lifetimes from the history and deletes `vr:digests:firstSeenAt`;
  `Infrastructure/DigestLifetimes/Migrations/DigestLifetimeV1Migration.cs:16-37`).

**Retention**
(`Domain/History/VulnerabilityReportsHistory/Services/VulnerabilityReportsHistoryRetentionService.cs:28-84`):

1. A digest with no current report, last seen more than `DeleteStaleImagesAfterDays` ago, loses its whole history.
2. Every snapshot newer than `KeepDays` stays.
3. If those are at least `KeepLast`, every older one goes.
4. Otherwise the newest older ones stay, up to `KeepLast`. An active digest is never emptied.

Defaults: 60 days and 2 snapshots in `Composition/appsettings.json:101-106`; the chart sets 14 days
(`values.yaml:51-55`).

**Persistence of the sidecar:** Valkey RDB, `--save 60 100`, on a 10Gi PVC (`templates/deployment.yaml:443-460`,
`values.yaml:67-70`). The owner reports about 16 MB for 40 days of history
(`docs/work/feature-multi-context-notes.md:62`).

### Browser

`localStorage` holds settings, table layouts, and the selected context; `sessionStorage` holds the login loop guard
(see Frontend).

---

## Dependencies and runtimes

**.NET:** SDK 10.0.100, `latestMinor` (`src/backend/global.json`), targeting `net10.0`
(`src/backend/Directory.Build.props`).

| Package | Version | Project | Notes |
|---------|---------|---------|-------|
| KubernetesClient | 21.0.41 | Infrastructure | the failure classifier was "checked against v19.0.2" (`Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/Failures/WatchFailureClassifier.cs:10`) |
| YamlDotNet | 18.1.2 | Infrastructure | pinned for GHSA-r5w3-c3gf-w53h |
| MemoryPack | 1.22.0 | Infrastructure | |
| Microsoft.AspNetCore.Authentication.OpenIdConnect | 10.0.16 | Infrastructure, Api | |
| Microsoft.IdentityModel.Protocols.OpenIdConnect | 8.26.0 | Infrastructure, Api | pinned for GHSA-jhxf-6qff-p2jg |
| Microsoft.Extensions.Http.Polly | 10.0.16 | Infrastructure | **unused** |
| StackExchange.Redis | 3.6.0 | Infrastructure | |
| OpenTelemetry (console, OTLP, instrumentation) | 1.22.0 | Composition | |
| OpenTelemetry Prometheus exporter | 1.22.0-beta.1 | Composition | prerelease |
| Serilog, Serilog.AspNetCore, Serilog.Sinks.File | 4.4.2, 10.0.0, 8.0.0 | Composition | |
| Swashbuckle | 10.3.1 | Composition | used outside production only |

**Frontend:** Angular 22.3, Optimus UI 2.2 (a fork of PrimeNG 21), Tailwind 4.3, Cytoscape with fcose,
`@microsoft/signalr` 10, ngx-markdown 22, and rxjs 7.8. Tooling is TypeScript 6.0, ESLint 9, Prettier 3.10, Karma, and
Jasmine (`src/frontend/package.json:26-83`). Versions are pinned exactly, and npm refuses releases younger than three
days (`src/frontend/.npmrc`). `preBuild.js` imports `@apidevtools/json-schema-ref-parser`, which is a transitive
dependency only (`src/frontend/build/preBuild.js:1`, `src/frontend/package-lock.json:14755`).

**Images:** build on `node:26` and `dotnet/sdk:10.0`; run on `dotnet/aspnet:10.0-noble-chiseled`
(`build/dockerfile:2,24,33`). The sidecar is `valkey/valkey:7.2` (`values.yaml:64-66`).

**External services:** see the outbound HTTP table under Interfaces. The README says it was tested with Kubernetes
1.30-1.32 and Trivy Operator 0.23-0.27 (`README.md:91-96`).

---

## Build, test, and deploy

- **Build:** a three-stage Dockerfile (`build/dockerfile:1-39`): `npm ci`, the Angular production build, a CycloneDX
  SBOM of the shipped npm packages, and gzip and brotli copies of the static files; then `dotnet publish` of the
  Composition project with the version arguments; then the chiseled runtime. `PrecompressedStaticFilesMiddleware` serves
  the compressed copies. There are no NuGet lock files (`src/backend/.gitignore` excludes them), so the image build
  resolves transitive packages again each time.
- **CI** (`.github/workflows/docker-publish.yml`):
  - manual dispatch only (lines 3-7);
  - GitVersion sets the versions (lines 39, 45);
  - an amd64/arm64 matrix pushes by digest to GHCR;
  - the manifests are merged, then signed with cosign by tag (lines 291-298).

  The Helm chart publishes through a separate manual workflow (`.github/workflows/helm-publish.yml:3-4`). No job runs
  tests, lint, or a build check.
- **Tests:** none. There is no `*.spec.ts` file and no .NET test project in the solution. `npm test` and `npm run lint`
  exist (`src/frontend/package.json:13,22`). The only test in the repository is the chart's connection test
  (`templates/tests/test-connection.yaml`).
- **Code style:** `jb cleanupcode` for the backend and Prettier for the frontend, both run by hand (`DEV_NOTES.md`).
- **Helm chart** (`deploy/helm/trivy-operator-dashboard/`):
  - chart and app version 1.9.0 (`Chart.yaml:7-9`, `values.yaml:269`), although the values and templates are for 2.0;
  - every 2.0 feature has values: authentication, image updates, digest lifetimes, CVE and advisory details, scan on
    demand with its RBAC, watchers (`values.yaml:97-256`);
  - `helm template` renders with the default values;
  - probes: startup and readiness on `/healthz/ready`, liveness on `/healthz/live` (`values.yaml:331-346`).
- **Static manifest** (`deploy/static/trivy-operator-dashboard.yaml`, 302 lines): still for 1.9, with the 1.9 image and
  the renamed 1.9 report switches (lines 127, 140-161), and no authentication settings.

---

## Security-relevant areas (authentication, authorization, secrets, network exposure)

### Authentication (off by default)

- **Flow:** OIDC authorization code with PKCE
  (`Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:167-229`). Production uses `form_post`, so
  the code stays out of the ingress logs (lines 208-216). There are presets for Generic, Entra ID, ADFS, and Keycloak
  (`Infrastructure/Authentication/OidcPresetResolver.cs:32-60`).
- **Sessions:** cookie plus a server-side ticket store. The cookie carries only a random 256-bit key. There is an idle
  timeout (default 60 minutes) and an absolute timeout (default 12 hours); a ticket without a deadline is refused
  (`Infrastructure/Authentication/InMemoryTicketStore.cs:12-22,45-51,104-119`). Only the ID token is kept, server-side,
  to sign out at the provider (`Infrastructure/Authentication/OidcEvents.cs:32-52`).
- **Audit:** sign-in, sign-out, and expiry are logged with the user's name and stable id
  (`Infrastructure/Authentication/SessionCookieEvents.cs:12-34`, `AuthenticatedUserDescriber.cs:9-25`).
- **Fail-closed configuration:** if authentication is on but misconfigured, the host refuses to start
  (`AuthenticationServiceRegistrationExtensions.cs:90-120`).
- **Cookie:** `__Host-tod-auth`, HttpOnly, SameSite=Lax, Secure in production
  (`AuthenticationServiceRegistrationExtensions.cs:144-165`).
- **Data-protection keys:** on the filesystem when `KeysPath` is set; Helm uses an emptyDir, so a new pod means a new
  key ring and users sign in again (`templates/deployment.yaml:465-470`).

### Authorization

When authentication is on, the fallback policy is "authenticated user"
(`AuthenticationServiceRegistrationExtensions.cs:79-83`), and there are no roles. The owner's notes state "every
signed-in user sees and can do everything" (`docs/work/oidc-authentication.md:468`). When authentication is off (the
default), every endpoint is anonymous, including:

- Scan on Demand, which creates pods and pulls any image;
- the rebuild, recreate, and reprocess endpoints;
- with the chart's defaults, the CVE-details lookup of any CVE id, proxied to CVE.org or NVD (`values.yaml:190`).

The submitter of a scan is never recorded: the controller passes `null`, with a comment that says it waits for
authentication, which now exists (`Api/ScanOnDemand/Controllers/ScanOnDemandController.cs:35-36`).

### Web protections (on with or without authentication)

- **CORS:** allow-list only, empty by default (`Composition/Api/ApiServiceRegistrationExtensions.cs:136-163`).
- **Same-origin middleware:** blocks cross-origin POST, PUT, PATCH, and DELETE, and WebSocket upgrades; the OIDC
  callback is the one exception (`Infrastructure/WebSecurity/SameOriginRequestMiddleware.cs:8-101`). Requests with no
  Origin and no Sec-Fetch-Site header (curl, scripts) pass. With authentication off, any non-browser client inside the
  network can therefore call every state-changing endpoint.
- **Security headers:** nosniff, `X-Frame-Options: DENY`, `frame-ancestors 'none'`, and `no-referrer`
  (`Infrastructure/WebSecurity/SecurityHeadersMiddleware.cs:9-27`). There is no full CSP.
- **Forwarded headers:** trusted from anybody unless `KnownNetworks`/`KnownProxies` is set; an invalid value stops the
  app, and a warning is logged when authentication is on and both are empty
  (`Composition/Api/ApiServiceRegistrationExtensions.cs:83-134`).

### Multi-context

The `X-Kubernetes-Context` header picks any context in the mounted kubeconfig, and nothing checks whether the user may
use it (`Infrastructure/Kubernetes/Contexts/HttpHeaderKubernetesContextResolver.cs:10`).

### Scan on Demand isolation

Evidence is `Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs` unless noted.

- **Init container:** `pause` never exits, so the target image never runs. Its name, image, and command always come
  from the settings (lines 11-12, 66-77). A custom `InitContainerCommand` that exits would let the image run.
- **Pod settings:** `automountServiceAccountToken: false`, `ActiveDeadlineSeconds` as a safety net (lines 40-44); by
  default non-root, the RuntimeDefault seccomp profile, a read-only root, dropped capabilities, and tiny resource
  limits (lines 94-136). A pod template may replace those defaults, with at most one container and one init container
  (`Infrastructure/ScanOnDemand/Kubernetes/ScanPodTemplateProvider.cs:72-87`).
- **Validation:** the registry allow-list and deny-list are empty by default, so any registry is accepted
  (`Application/ScanOnDemand/Options/ScanOnDemandOptions.cs:32-35`). The image reference is parsed and normalized
  (`Domain/Trivy/ValueObjects/Shared/ImageReference.cs`). The deny-list wins
  (`Application/ScanOnDemand/Services/ScanRequestValidator.cs:45-88`).
- **Namespace isolation:** the scan namespace is reserved first, so it never reaches the main pipeline
  (`Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:51-60`).
- **Limits:** a cap on queued scans (default 20), checked without atomicity
  (`Application/ScanOnDemand/Services/OnDemandScanService.cs:39-57`), and a cap on concurrent scans (default 3).

### Secrets

- **OIDC client secret:** from the chart's Secret or an `existingSecret` (`templates/secret.yaml`,
  `templates/deployment.yaml:137-186`).
- **Redis connection string:** in a Secret (`templates/secret.yaml:7`). The static manifest's Secret holds the base64
  of the placeholder `localhost:6379,…` (`deploy/static/trivy-operator-dashboard.yaml:21`), not a credential.
- **Registry credentials:** the chart mounts a secret named `regcred` by default when the release namespace has one
  (`values.yaml:144`, `templates/deployment.yaml:420-424,474-479`). The image-update checks then use those credentials
  for matching registries. They go only to the registry and to the HTTPS token realm it names, and are never logged
  (`Infrastructure/ImageUpdates/Services/RegistryClient.cs:18-22,345-402`).
- **NVD API key:** set by configuration (`Composition/appsettings.json:236`), empty in the repository.
- No real credentials are in the files read.

### Network exposure

- **Ports:** Kestrel listens on all interfaces, 8900 for the app and 8901 for unauthenticated metrics
  (`Composition/TrivyOperatorDashboard/TrivyOperatorDashboardHostConfiguration.cs:20-37`). The Ingress is enabled by
  default (`values.yaml:306`).
- **Outbound:** the image-update check calls every registry named in the vulnerability reports, over HTTPS, unless
  `ImageUpdates:RegistryAllowList` is set (`Application/ImageUpdates/Options/ImageUpdatesOptions.cs:40-45`). Inferred:
  whoever can create workloads in the cluster chooses those hosts; answers are not returned to the caller.
- **Sidecar:** Valkey binds to loopback only (`templates/deployment.yaml:446-451`), so `ssl=False` and no password are
  confined to the pod. An external Redis would need its own connection string.

### Kubernetes RBAC

The chart grants read-only access to Trivy CRDs and namespaces (`templates/clusterrole.yaml:6-12`), and the pod
permissions of Scan on Demand in its own namespace only (`templates/role-scan-on-demand.yaml:10-13`).

### Supply chain

- Actions pinned by tag, not by SHA: `gittools/actions@v3.0.3` and `@v3.0.0`, `sigstore/cosign-installer@v3.5.0`
  (`docker-publish.yml:39,45,292`), and `actions/checkout@v3` and `azure/setup-helm@v3` (`helm-publish.yml:12,15`).
- Floating image tags: `node:26`, `dotnet/sdk:10.0`, and `valkey:7.2`.
- npm versions are pinned and installed with `npm ci`; NuGet has no lock file.

---

## Risks and debt observed

"Rendered" means checked with `helm template`; "Reproduced" means seen in a small test program; "Inferred" means
reasoned from the code and not run. Please verify the inferred ones. Ordered by group, then by expected impact.

### Deployment

1. **OpenTelemetry without a Prometheus port stops the app at startup.** The chart always sets
   `OPENTELEMETRY__PROMETHEUSEXPORTERPORT`, and its default is empty (`values.yaml:125`,
   `templates/deployment.yaml:199-200`; rendered). With `openTelemetry.enabled: true`, the code reads the empty value as
   "no port" and leaves out the exporter
   (`Composition/Observability/ObservabilityServiceRegistrationExtensions.cs:49,146-149`), but treats the same value as
   "set" when it maps the scraping endpoint (`Composition/Observability/ObservabilityEndpointExtensions.cs:11-12`).
   *Failure:* turning on OTLP push alone, which the documents advise over having both (`docs/install-doc.md:345`,
   `docs/wiki/Observability.md:42`), puts the pod in a crash loop. The two different readings were confirmed with a
   small .NET 10 program; the exception itself is inferred, from the comment on
   `Composition/Observability/ObservabilityEndpointExtensions.cs:9-10`. *Workaround:* set the port to 8901. Not new:
   1.9 stops on the same setting, with another error (reproduced).
2. **A custom kubeconfig cannot work through the chart.** The file is mounted *at* `kubeConfigPath`
   (`templates/deployment.yaml:425-429`), while the app is told to read `<kubeConfigPath>/<kubeConfigFileName>`
   (`templates/_helpers.tpl:70-74`). *Failure (rendered):* with path `/app/kube` and file `config`, the file is at
   `/app/kube` and the app looks for `/app/kube/config`. It does not find it, logs a warning, and uses the account of
   its own pod (`Infrastructure/Kubernetes/ClientFactory/KubernetesClientFactory.cs:64-91,203-215`), so it shows its
   own cluster instead of the one asked for. `docs/install-doc.md:53-55,278-282` describes the setup as working.
3. **Scan on Demand without History has no Redis.** With `history.enabled: false`, the chart sets no connection string
   and starts no sidecar (`templates/deployment.yaml:102-124,443-460`; rendered). The app falls back to
   `localhost:6379`. *Failure (inferred):* the startup check waits 60 seconds and stops the app, in a loop.
   *Workaround:* pass `HISTORY__DISTRIBUTEDCACHE__CONNECTIONSTRING` through `extraEnvValues`.
4. **File repository mode reads a random part of the report kinds.** The chart writes the settings in capitals
   (`FILEREPOSITORY__SBOMREPORTCRSUBPATH`, `templates/deployment.yaml:74-101`). The app looks for keys that end in
   `Subpath`, with a case-sensitive comparison (`TrivyDashboardConfigurationReader.cs:80-99`, line 88). .NET returns
   each key in the spelling of either `appsettings.json` or the environment, and which one is not fixed. A key seen in
   capitals is skipped, and its kind is disabled. *Failure (reproduced):* a small .NET 10 program with the same
   configuration sources, the app's `appsettings.json`, and the rendered environment was started 40 times. No start
   read all six kinds the chart sets a path for; vulnerability reports were never read. In production the kinds would
   change at each restart. It worked in 1.9, which read each key by name. *Workaround:* none through the values;
   without the `…SUBPATH` variables in the manifest, the defaults of the app apply and all five are read (10 of 10).
5. **Smaller chart defects:**
   - Any `serviceAccount.name`: the pod uses that account, but the ClusterRoleBinding still names the default one
     (`templates/clusterrolebinding.yaml:12`; rendered). *Failure:* the app cannot list any report.
   - A changed secret does not restart the pod: there is no checksum annotation (rendered). *Failure:* after
     `helm upgrade` with a new OIDC client secret, the pod keeps the old one.
   - The pod does not meet the `restricted` Pod Security Standard ([kubernetes.md](kubernetes.md) §3). *Failure
     (inferred):* it does not start in a namespace that enforces it.
   - `service.port` below 1024 (such as 80) becomes the container port and `MAINAPPPORT` (rendered), but the app
     accepts only 1024-65535 and falls back to 8900 without a message (`TrivyDashboardConfigurationReader.cs:165-170`).
     *Failure (inferred):* the probes call a port nobody listens on, and the pod restarts for ever.
   - `inMemoryCache.expireInMinutes` sets a key the app no longer reads (`values.yaml:252-253`,
     `templates/deployment.yaml:354-355`, `Infrastructure/Caching/ConcurrentCache/InMemoryCacheOptions.cs:4-20`).
   - The sidecar's storage class is `managed-csi-premium` (`values.yaml:68`), which exists only on AKS. Inferred: a
     default install stays Pending elsewhere.
   - Defaults differ from the app's: history 14 days and a run every 6 hours, against 60 and hourly; `allowAnyCve` on,
     against off.
   - The chart has the templates of 2.0, but still carries version 1.9.0 and the 1.9.0 image (`Chart.yaml:7-9`,
     `values.yaml:269`; the maintainer knows about the tag, `docs/work/wiki-review.md:76`). *Failures (inferred):*
     installed as it is, it runs the 1.9 app, which ignores the 2.0 settings; and running `helm-publish.yml` from this
     branch pushes a chart 1.9.0 over the published one. Not certain, please verify: whether GHCR lets a tag be
     replaced (it does for images).
   - The static manifest is still the one of 1.9: its `KUBERNETES__TRIVYUSE…` switches have no effect in 2.0.

### Correctness

6. **An initial list can start again for ever, so its kind never finishes loading.** Every listed page resets the
   failure counter (`KubernetesWatchSession.cs:227`). A list that fails after its first page therefore starts again at
   once or within a second, the watcher never turns red, and no alert is raised. The loop was reproduced with the app's
   own session and retry classes against a fake API server: 100 lists in 20 seconds. Two causes, both unlikely, with a
   large effect:
   - **An object that cannot be mapped.** Unreadable JSON is skipped, but mapping runs outside the publisher's `try`
     (`Infrastructure/Kubernetes/EventPipeline/Services/EventPublishers/KubernetesEventPublisher.cs:61-67`), and value
     objects throw on values they do not know, such as a score outside 0-10
     (`Domain/Trivy/ValueObjects/Vulnerabilities/VulnerabilityScore.cs`) or an unknown severity
     (`Domain/Trivy/ValueObjects/Shared/Severity.cs:36-39`). On the first page the watcher does turn red, but the kind
     is blocked all the same. In a running watch only that one event is lost.
   - **A list that outlives its continue token.** Kubernetes keeps the token
     [5 minutes by default](https://kubernetes.io/docs/reference/using-api/api-concepts/), then answers 410. The app
     drops what it has loaded and starts again without a delay, although the comment promises a backoff
     (`WatchRetryPolicy.cs:16-17`). The list waits for the processors, so slow history writes make it longer. *Failure
     (inferred):* on a cluster with very many or very large reports, a kind fills up, is emptied, and starts over.
7. **A Redis outage can take the whole dashboard down.** The history refresher retries a report until it is stored,
   with a 1-30 second backoff (`VulnerabilityReportsHistoryRefresher.cs:22-24,346-366`), on purpose: "a dropped one is
   lost history". *Failure (inferred):* while it retries, no later vulnerability report reaches the store; after 780
   seconds the watcher counts as stale, liveness fails, and the pod restarts; the startup check then waits 60 seconds
   for Redis and stops the app. The kinds that do not need Redis go down with it. It takes no full outage: the loop
   catches every error, so a lasting one does the same, such as a write refused because Valkey cannot save to a full
   disk, or a command refused to a restricted user. New in 2.0: 1.9 logged a failed write and went on
   ([upgrading.md](upgrading.md) §3.4).
8. **History can miss a namespace.** A report of a known digest that is not newer than the stored snapshot is dropped
   before its namespace is merged (`VulnerabilityReportsHistoryRefresher.cs:163-172`,
   `DistributedCacheVulnerabilityReportsHistoryStore.cs:668-675`). *Failure (inferred):* the same image runs in `a`
   and `b`; the initial list delivers the newer report of `a` first; filtering history by `b`
   (`Application/History/Queries/History/Services/VulnerabilityReportsHistoryService.cs:38-41`) does not show the image
   until its report in `b` is scanned again.
9. **History lookups scan the whole Redis keyspace, once per digest.** Every vulnerability report event runs one `SCAN`
   (`DistributedCacheVulnerabilityReportsHistoryStore.cs:237`). The history page and the retention run one per digest,
   and the page does it one after the other (`VulnerabilityReportsHistoryService.cs:33-42,55-61,73-78`). The keyspace
   also holds one key per CVE and package pair (`fv:{…}`). *Failure (inferred):* with 500 images and 50,000 keys, one
   page load makes about 25,000 `SCAN` round trips.
10. **Reports without a digest share one key.** A missing digest becomes `"n/a"`
   (`Domain/Trivy/ValueObjects/Shared/Digest.cs:5-13`). The digest lifetimes and image updates skip it
   (`DigestLifetimeCollector.cs:62`, `ImageUpdateSubject.cs:16`); the live store and the history do not. *Failure
   (inferred):* two such images merge into one report showing only the newest one's
   vulnerabilities, and share one timeline. Not certain, please verify: whether supported Trivy Operator versions
   write reports without a digest.
11. **`CvesHash` sorts by CVE id only** (`VulnerabilityHashExtensions.cs:17`). *Failure (inferred, minor):* a CVE listed
    twice with different severities can hash differently when the report's order changes, creating a snapshot with no
    real change.
12. **Stores take their context from the ambient resolver, not from the event** (`InMemoryEntityCache.cs:28`). The
    owner has already identified this as blocking multi-context watching
    (`docs/work/feature-multi-context-notes.md:49-54`).

### Operability

13. **The readiness probe is a stub** (`WatchersReadinessHealthCheck.cs:11`). The pod is "ready" before any watcher has
    listed, so the startup probe gates nothing, and after a restart the pages show partial data without saying so.
14. **No automated tests and no CI quality gate.** The subtle logic has no regression protection: watch-session
    recovery, compare-and-swap merges, the snapshot timeline, retention, the migrators, the session store, the registry
    client, and the scan lifecycle. The maintainer's own list says the 2.0 chart was never installed on a cluster
    (`docs/work/to-be-tested.md:13`), which fits risks 1-5.
15. **Single replica everywhere**, by design (see Components). There is no HA, and `Recreate` means downtime on every
    upgrade. Every restart re-lists all CRs and re-downloads every enrichment feed.
16. **Full datasets go to the browser.** There is no server-side paging; tables load whole kinds through the
    `denormalized` endpoints.

### Security posture

17. Everything is anonymous by default, and there is no role model when authentication is on. Any caller can pick any
    multi-context context. Scan on Demand accepts any registry by default, and does not record who asked.

### Debt and documentation drift

18. **Smaller items:**
    - Dead code: two random-alert generators with `async void` handlers, registered nowhere
      (`Application/Alerts/Internals/SingleBucketTimedHostedService.cs:32`,
      `Application/Alerts/Internals/MultiBucketTimedHostedService.cs:35`), and the unused Polly package.
    - A stale TODO (`Composition/History/HistoryServiceRegistrationExtensions.cs:71-76`).
    - A playground route `test1` ships to production (`src/frontend/src/app/app.routes.ts:46-49`).
    - Large files: `HomeService.cs` (1898 lines), `TrivyReportServiceRegistrationExtensions.cs` (1426),
      `HomeSearchService.cs` (950), the history store (852).
    - The `Details` settings are read but absent from `appsettings.json` (`DetailsOptions.cs:9-15`), so nobody can
      discover the 72-hour fixed-version grace.
    - The watch session never disposes its linked token source (`KubernetesWatchSession.cs:76-77`).
    - The history retention builds its policy outside its `try`
      (`VulnerabilityReportsHistoryRetentionTimedHostedService.cs:117-129`): with `KeepLast` below 2 the run throws
      unseen, and the retention never runs.
    - The cosign step signs by tag (`docker-publish.yml:294-298`).
    - The histogram bounds, meant as milliseconds, apply to every histogram, while ASP.NET Core records durations in
      seconds (reproduced): every request falls in the first bucket, up to 200
      (`ObservabilityServiceRegistrationExtensions.cs:50-53,108-115`). No latency percentile can be computed.
    - The metric `cache.size` shows one report store instead of all: every kind has the same labels, as the type name is
      always ``CacheEntry`2`` (`ResourceDictionaryCache.cs:21`; reproduced).
    - A metric keeps 2,000 series, the default of OpenTelemetry; what comes later loses its labels (reproduced).
      *Failure (inferred):* on a cluster with many hundreds of images, the documented alert on new CVEs
      (`docs/tips-and-tricks.md:98-120`) goes blind for new tags, one by one, until the pod restarts.
    - The startup checks of Scan on Demand promise to turn the feature off, "never the app"
      (`Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:25`), but let a timeout through (line 77). *Failure
      (inferred):* the Kubernetes API does not answer while the pod starts, and the app stops.
    - OTLP over HTTP sends traces and metrics to the same address, without the path of the signal (lines 76-88,
      117-129). *Failure (inferred from the documented behaviour of the exporter):* a collector refuses one or both.
    - The 30 source-generated JSON contexts are never used: they are appended behind the default resolver, which works
      by reflection and answers first (`Composition/Api/ApiServiceRegistrationExtensions.cs:168-200`; reproduced). So
      enums go out as numbers, as the contract says (`src/frontend/backend-api.yaml:4923-4930`), although every context
      asks for strings. *Failure:* putting the contexts first, which looks like a harmless optimization, turns the enums
      into strings, and the frontend compares numbers
      (`src/frontend/src/app/features/image-updates/image-updates.component.ts:140`).
    - Outside the default context, end of life reports itself as enabled but never has data: its subjects come only
      from an event processor (`Composition/EndOfLife/EndOfLifeCompositionResolver.cs:7-17`,
      `Application/EndOfLife/KubernetesEventProcessors/EolSubjectCollector.cs:11-18`).
19. **Docs drift:**
    - The README scope (`README.md:63-66`), and `RELEASE_NOTES.md`, which has no 2.0 entry.
    - `docs/tips-and-tricks.md:7`: "Until on-demand scanning is available in the application…".
    - `docs/main-doc.md:103-105,142` describe history per namespace and digest; the code works per digest.
    - `docs/main-doc.md:144` says the number of snapshots kept is "fixed at 2"; it is configurable (minimum 2), and the
      flow chart below it still says a digest with only old snapshots loses them all.
    - `docs/install-doc.md:12-15` says the app watches the namespaces, and starts and stops watchers with them. In 2.0
      nothing watches namespaces, and the namespace policy is fixed at startup (`NamespacePolicy.cs:14`).
    - `docs/install-doc.md:22` calls the static manifest a render of the chart; it is the one of 1.9.
    - The Redis rights of `docs/install-doc.md:302-321` (from 1.9) and the wiki's candidate for 2.0
      (`docs/wiki/Configuration-Reference.md:103-128`, marked as untested) both refuse commands that the app needs
      (reproduced). Inferred: the app does not start with either ([kubernetes.md](kubernetes.md) §6).
    - `docs/wiki/Upgrading.md:38` calls the moved report switches "the only breaking change"; there are more
      ([upgrading.md](upgrading.md) §3.1).
    - `docs/work/wiki-review.md:86` says a crash of Valkey loses "up to a minute of changes". With `--save 60 100`,
      fewer than 100 changes wait, without a time limit, until more come or the pod stops cleanly.
    - `docs/work/scan-on-demand.md:155-157` says the chart has no values for Scan on Demand; it has
      (`values.yaml:210-229`).
    - `docs/wiki/Architecture.md:69` and `docs/work/to-be-tested.md:21` say the file repository mode was tried and
      works; through the chart it does not (risk 4). The first of them also holds a stray `$1`.
    - `Infrastructure/History/Migrations/Migrator/mini-doc.md` uses type and method names that no longer exist.

### Frontend

20. **An alert never leaves an open page.** A regression from 1.9. The bell removes an alert by comparing `emitterKey`
    with `!==` (`core/services/alerts.service.ts:97-99`). In 2.0 the key is a list
    (`Application/Alerts/Queries/Models/AlertDto.cs:8`), and two lists parsed from two messages are never the same
    object; in 1.9 it was a string. *Failure (reproduced with the same filter):* a watcher fails and recovers; the bell
    still counts one alert, and two after the next failure, until the connection drops or the page is reloaded.
21. **A late answer can overwrite a newer one.** The base class of the report pages never cancels the request before
    (`shared/abstracts/pages/data-page-base.ts:41-48`), and a failed load leaves the old rows (lines 60-63). *Failure
    (inferred):* the user switches from cluster A to B while A is still answering, or B does not answer at all, and
    sees A's reports under B's name. The same happens with the severity filter. Details: [frontend.md](frontend.md) §12.

### Upgrade from 1.9

22. **The upgrade can lose history, in three ways.** Details: [upgrading.md](upgrading.md) §3.1 and §4.
    - The first start converts the history and then deletes the 1.9 keys. Nothing makes a copy, so a rollback finds no
      history (`Infrastructure/History/Migrations/VulnerabilityReportsHistoryV2Migration.cs:123-143`).
    - The first retention run deletes the history of images gone for more than three days; 1.9 kept it for 14
      (reproduced). The user guide says "Kept" (`docs/wiki/Upgrading.md:30`).
    - *Inferred:* after a rollback and a second upgrade, what 1.9 wrote in between is neither converted nor deleted.

### Status of the previous map's risks

| Previous risk (2026-11-29) | Status at this commit |
|----------------------------|-----------------------|
| 1 History refresher spins without delay | Reduced: backoff and cancellation added; still unlimited, on purpose (risk 7) |
| 2 History metric misses new snapshots | Fixed (`VulnerabilityReportsHistoryRefresher.cs:215,368-371`) |
| 3 `lastSeenAt` never refreshed, history lost | Fixed (`VulnerabilityReportsHistoryRefresher.cs:148-161`); retention keeps `KeepLast` |
| 4 Package upgrades invisible to history | Withdrawn: a digest's content never changes, so an upgrade is another digest. The sort order remains (risk 11) |
| 5 Scope per digest | Intended; the document is stale (risk 19) |
| 6 `KeepLast` contradiction | Fixed in code; the document is stale (risk 19) |
| 7 Phantom occurrences after a digest change | Fixed (`InMemoryImageReportCache.cs:20-46`) |
| 8 Processor order implicit | Fixed by priority stages (`EventDispatcher.cs:14-17`) |
| 9 Ambient context | Open (risk 12) |
| 10 Readiness stub, liveness on a quiet cluster | Readiness open (risk 13). Liveness answered: bookmarks keep watchers fresh |
| 11 Manifests disagree with the backend | Mostly fixed in Helm; new defects found (risks 1-5) |
| 12 Private Redis IP in `appsettings.json` | Fixed: `localhost` (`Composition/appsettings.json:108`) |
| 13 No tests, no CI gate; 14 single replica | Open |
| 15 `SCAN` per event | Open, and wider than described (risk 9) |
| 16 Home data health decodes everything | Fixed for the SBOMs, the large ones (`Application/Home/Queries/Services/HomeService.cs:131-137`) |
| 17 Full datasets to the browser; 18 anonymous by default | Open |

---

## Decisions already embedded

| Decision | Evidence | Expensive to reverse? |
|----------|----------|-----------------------|
| One deployable: an ASP.NET Core process serves the API, the hubs, the workers, and the SPA | `build/dockerfile:33-39`; `Composition/Api/ApiEndpointExtensions.cs:10-18` | Medium |
| Single instance (in-memory stores, sessions, scan runner, migrator, `Recreate`) | `AuthenticationServiceRegistrationExtensions.cs:61-62`; `OnDemandScanRunnerHostedService.cs:26`; `templates/deployment.yaml:12-13` | High |
| Five projects with compiler-enforced layers; a configuration-driven composition root with null implementations | `src/backend/TrivyOperator.Dashboard.sln`; the `*CompositionResolver.cs` files in `Composition/` | High |
| Mutually exclusive operating modes, with features gated per mode | `KubernetesCompositionResolver.cs:9-15`; `HomeServiceRegistrationExtensions.cs:22-35` | High |
| Watches feed in-memory stores as the source of live data (no database), with flush only on 410 or stop | `KubernetesWatchSession.cs:18-23`; `ResourceStoreUpdater.cs:28-31` | High |
| A per-type event pipeline: bounded channel, a sequential dispatcher, processors in priority stages | `BackgroundQueue.cs:14-24`; `EventDispatcher.cs:14-17` | High |
| Image-centric domain: vulnerability, SBOM, and exposed-secret reports keyed by digest, merging occurrences | `Domain/Trivy/Entities/VulnerabilityReport.cs:20,30-51`; `InMemoryImageReportCache.cs` | High |
| Slim reports, shared detail stores, and grace-based housekeeping, to save memory | `TrivyReportServiceRegistrationExtensions.cs:515-552`; `DetailsOptions.cs`; `DetailsHousekeepingHostedService.cs` | High |
| Brotli+MemoryPack encoding of cached entries | `TrivyReportServiceRegistrationExtensions.cs:120` | Medium |
| Redis/Valkey as the only persistent store, with hand-made key layouts, optimistic transactions, SCAN lookups, and a codec per entry | `DistributedCacheKeyExtensions.cs`; `DistributedCacheVulnerabilityReportsHistoryStore.cs` | High (stored data) |
| History as a timeline of snapshots per digest, identified by `CvesHash` and positioned by `lastSeenAt` | `VulnerabilityReportsHistoryRefresher.cs`; `SnapshotTimeline.cs`; `docs/main-doc.md:87-104` | High |
| An event is retried until its history is stored | `VulnerabilityReportsHistoryRefresher.cs:22-24` | Low |
| A custom persistence migrator run at startup, before anything serves | `PersistenceMigrationRunner.cs`; `Composition/Program.cs:72` | Medium |
| Multi-context selected per request by an HTTP header, loaded on request with an expiry | `HttpHeaderKubernetesContextResolver.cs:10`; `TrivyReportServiceRegistrationExtensions.cs:271-310` | Medium |
| Scan on Demand as pods with a never-ending init container, scanned by Trivy Operator; state in Redis; a polling runner | `ScanPodSpecBuilder.cs:8-12`; `OnDemandScanRunnerHostedService.cs:17-26` | Medium |
| BFF-style OIDC: code+PKCE, server-side sessions, no tokens in the browser, optional and off by default | `AuthenticationServiceRegistrationExtensions.cs:25-83`; `docs/work/oidc-authentication.md:475-478` | Medium |
| Cross-site protection by same-origin middleware plus a CORS allow-list, rather than anti-forgery tokens | `SameOriginRequestMiddleware.cs:8-19` | Low |
| Image updates asked of the registries from the backend, within a request budget, kept in memory | `ImageUpdatesTimedHostedService.cs:19-36`; `ImageUpdatesOptions.cs:32-34` | Low |
| External enrichment fetched in-process on timers and cached in memory | `CveEnrichmentServiceRegistrationExtensions.cs:67-98`; `EndOfLifeServiceRegistrationExtensions.cs:77-83` | Low |
| A frontend client generated from OpenAPI, with the spec committed and fetched by hand from Swagger | `src/frontend/build/preBuild.js`; `src/frontend/package.json:15` | Low |
| Angular, Optimus UI, and Tailwind; datasets filtered in the browser; settings behind one persistence service | `src/frontend/package.json:26-43`; `core/persistence/persistence.service.ts` | High |
| Serilog to the console; OpenTelemetry; a Prometheus pull endpoint on a separate port | `Composition/serilog.config.json`; `ObservabilityEndpointExtensions.cs:14-23` | Low |
| A multi-arch image on GHCR, signed with cosign; Helm and a static manifest; manual-only CI | `.github/workflows/docker-publish.yml`; `deploy/` | Medium |

---

## Open questions

1. **Redis outage (risk 7):** should a lasting Redis failure stall the report pipeline and restart the pod, or should
   history be skipped and recorded as missing?
2. **Chart (risks 1-5):** which of these block the 2.0 release? Is the chart meant to be versioned 2.0.0, and is the
   static manifest still supported?
3. **Reports without a digest (risk 10):** do supported Trivy Operator versions write them?
4. **Mapping failures (risk 6):** should an object that cannot be mapped be skipped and reported, as malformed JSON
   already is?
5. **History spec:** `docs/main-doc.md:87-160` still describes a per-namespace scope and a fixed `KeepLast`. Is the code
   right, so that the document should change?
6. **Readiness:** should readiness wait for the initial lists of the watchers?
7. **Authorization:** what is the target model (roles from `ICurrentUser`, `docs/work/oidc-authentication.md:468`)?
   Until then, should state-changing endpoints and Scan on Demand require authentication or a flag?
8. **Registry credentials:** is reading a secret named `regcred` by default intended?
9. **Multi-context:** the owner's notes leave five questions open (`docs/work/feature-multi-context-notes.md:79-85`).
10. **Scale targets:** how many images, CRs, and namespaces must one instance handle, and at what memory budget
    (320-500 MB today)? This decides whether risks 9 and 16 matter now.
11. **Tests:** is the lack of tests and CI gates accepted? Which subsystem should get regression tests first?
12. Not certain, please verify: backup of the Valkey PVC, and Redis authentication for external Redis in real
    deployments.
13. **Upgrade (risk 22):** should 2.0 copy the 1.9 history before it deletes it, or keep it for one release? Should the
    rule for stale images apply to history that was just migrated?
