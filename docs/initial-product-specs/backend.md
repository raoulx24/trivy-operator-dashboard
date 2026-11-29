# Backend (ASP.NET Core)

- **Commit:** d69abcc070be3e1a0b2a193f57d6730e97614e34 (branch `release/2.0.0`)
- **Date:** 2026-11-29
- **Status:** describes what exists. This is input data, not a spec. Paths are relative to
  `src/backend/TrivyOperator.Dashboard/` unless they start with `src/`, `deploy/`, or `docs/`.
- **Diagrams** are in [architecture.md](architecture.md); risks and embedded decisions are in
  [existing-system-map.md](existing-system-map.md). This document is the code-level companion of
  [frontend.md](frontend.md).
- **Not read in detail:** the Home query logic (`Application/Home/Queries/Services/*`), the enrichment and end-of-life
  clients, the file-repository readers, the multi-context provider, and the V2 migration body.

---

## 1. Stack

| Concern | Choice | Evidence |
|---------|--------|----------|
| Runtime | .NET 10 (`net10.0`), nullable on, implicit usings; RIDs win-x64, linux-x64, linux-arm64 | `TrivyOperator.Dashboard.csproj:2-18`; `src/backend/global.json` |
| Web | ASP.NET Core MVC controllers (`AddControllersWithViews`), SignalR, minimal health endpoints, static files + `MapStaticAssets` | `Composition/Api/ApiServiceRegistrationExtensions.cs:71-74`; `Composition/Api/ApiEndpointExtensions.cs` |
| Kubernetes | KubernetesClient 19 (typed core API + `CustomResource` for Trivy CRDs) | `csproj:16` |
| Persistence | StackExchange.Redis 3.4 (Redis/Valkey); MemoryPack 1.21 (+ source generator) | `csproj:17-21,41` |
| Auth | `Microsoft.AspNetCore.Authentication.OpenIdConnect` + cookies | `csproj:22` |
| Telemetry | OpenTelemetry (hosting, ASP.NET Core, HTTP, runtime; console, OTLP, Prometheus exporters) | `csproj:24-30` |
| Logging | Serilog (console, file, expressions, environment and thread enrichers) | `csproj:31-40` |
| API docs | Swashbuckle (non-Production only) | `csproj:42` |
| Unused | `Microsoft.Extensions.Http.Polly` | `csproj:23`; no usage in code |

## 2. Project layout

The backend is one project, with layers as top-level folders and features as sub-folders inside each layer.

```text
TrivyOperator.Dashboard/
  Program.cs              host bootstrap (89 lines)
  Constants.cs            UserAgentName "TrivyOperator.Dashboard/2.0" (outbound HTTP)
  appsettings.json, serilog.config.json, endoflife.config.json
  Api/                    61 files   controllers, hubs, health checks, JSON contexts
  Application/            297 files  query services, event processors, hosted services, options
  Domain/                 178 files  entities, value objects, domain services, store interfaces
  Infrastructure/         290 files  Kubernetes, caches, Redis, HTTP clients, auth, web security
  Composition/            47 files   composition root
  wwwroot/                favicon (the SPA is copied in at image build)
```

### Features across layers

| Feature | Api | Application | Domain | Infrastructure | Composition |
|---------|:---:|:-----------:|:------:|:--------------:|:-----------:|
| Trivy reports (12 kinds) | `Api/Trivy` | `Application/Trivy` | `Domain/Trivy` | `Infrastructure/Trivy`, `Kubernetes`, `Caching`, `FileRepository` | `Composition/Trivy` |
| Kubernetes (contexts, namespaces, watchers) | `Api/Kubernetes` | `Application/Kubernetes` | `Domain/Kubernetes` | `Infrastructure/Kubernetes` | `Composition/Kubernetes`, `WatcherStates` |
| History (VR snapshots, fixed versions) | `Api/History` | `Application/History` | `Domain/History` | `Infrastructure/History` | `Composition/History`, `DistributedCache` |
| Home | `Api/Home` | `Application/Home` | — | — | `Composition/Home` |
| Scan on Demand | `Api/ScanOnDemand` | `Application/ScanOnDemand` | `Domain/ScanOnDemand` | `Infrastructure/ScanOnDemand` | `Composition/ScanOnDemand` |
| CVE enrichment (KEV, EPSS, EUVD) | `Api/CveEnrichment` | `Application/CveEnrichment` | `Domain/CveEnrichment` | `Infrastructure/CveEnrichment` | `Composition/CveEnrichment`, `CveSubjects` |
| CVE details (CVE.org, NVD) | `Api/CveDetails` | `Application/CveDetails` | `Domain/CveDetails` | `Infrastructure/CveOrg`, `Nvd` | `Composition/CveDetails` |
| End of life | `Api/EndOfLife` | `Application/EndOfLife` | `Domain/EndOfLife` | `Infrastructure/EndOfLife` | `Composition/EndOfLife` |
| Releases (GitHub) | `Api/AppVersions` | `Application/Releases`, `AppVersions` | `Domain/Releases` | `Infrastructure/GitHub` | `Composition/GitHub` |
| Alerts | `Api/Alerts` | `Application/Alerts` | — | `Infrastructure/Kubernetes/WatcherStates/Refresher` | `Composition/Alerts` |
| Authentication | `Api/Authentication` | `Application/Authentication` | — | `Infrastructure/Authentication`, `WebSecurity` | `Composition/Authentication` |
| Backend settings | `Api/BackendSettings` | `Application/BackendSettings` | — | — | `Composition/BackendSettings` |
| Observability | — | `Application/Metrics` | — | `Infrastructure/Metrics` | `Composition/Observability`, `Health` |

Each folder uses `Abstractions/` for interfaces, `Models/` for DTOs, `Options/` for settings, `Mappers/` for mapping
extensions, and `Serializations/` for JSON contexts.

## 3. Host bootstrap and composition root

`Program.cs` runs these steps in order:

1. own configuration;
2. Serilog;
3. Kestrel;
4. the Redis reachability check;
5. API services;
6. authentication;
7. OpenTelemetry;
8. health;
9. `AddTrivyOperatorDashboardServices`;
10. build;
11. lifecycle hooks;
12. Scan on Demand startup checks;
13. history migrations;
14. the middleware pipeline;
15. endpoints;
16. run.

Evidence: `Program.cs:26-89`; the sequence diagram is in [architecture.md](architecture.md) §4.

`AddTrivyOperatorDashboardServices` registers features in this order: job status, alerts, backend settings, GitHub,
end of life, CVE subjects, CVE enrichment, CVE details, Kubernetes, namespaces, Trivy reports, Trivy dependencies,
watcher state, history, Scan on Demand, home (`Composition/TrivyOperatorDashboard/TrivyOperatorDashboardServiceRegistrationExtensions.cs:21-39`).

**The composition pattern**, used by every feature:

```text
Composition/<Feature>/
  <Feature>CompositionResolver.cs          configuration -> enum mode (Disabled, DefaultContext, ...)
  <Feature>ServiceRegistrationExtensions   "1st level": switch on the mode
                                           "2nd level": private Add...Services per mode
  <Feature>StartupChecks.cs (optional)     runs after Build, before Run
```

- **Null objects.** A disabled mode registers null services such as `VulnerabilityReportsHistoryNullService`,
  `DistributedCacheVulnerabilityReportsHistoryNullStore`, `PersistenceMigrationNullRunner`, and `HomeNullService`. It
  does not leave services out, so consumers never test for null
  (`Composition/History/HistoryServiceRegistrationExtensions.cs:49-65`). Null query services report
  `IsEnabled = false`; real ones derive from `QueryService` (`IsEnabled => true`)
  (`Application/Shared/Queries/Services/QueryService.cs`).
- **Raw configuration helpers.** The resolvers read raw configuration through the extension methods in
  `Composition/Configuration/TrivyDashboardConfigurationReader.cs:63-163` (`LoadUseHistory`,
  `LoadUseDefaultContext`, ...). Some of these defaults differ from the options classes
  ([configuration.md](configuration.md) §3).
- **Composition log.** `CompositionLogger` is a static logger available before the container is built. It logs every
  decision ("Adding ... services", "... disabled") (`Composition/Shared/CompositionLogger.cs`).
- **Keyed services** separate the detail families (`DetailFamilies.Vulnerability`, `.Sbom`, `.SecurityAssessment`):
  `GetKeyedService<InMemoryDetailRepository<...>>(DetailFamilies.Vulnerability)`
  (`Composition/Trivy/DetailFamilies.cs`; `Composition/Home/HomeServiceRegistrationExtensions.cs:31-38`).

**Trivy report wiring.** `Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs` has 1282 lines. It is
generic over `<TReportCr, TReport, TId>` and calls `AddTrivyReportServices` once per kind (lines 111-149). What each
mode registers:

| Mode | Registered per kind | Lines |
|------|---------------------|-------|
| DefaultContext | mapper; slim services or a cache entry builder; `ResourceDictionaryCache`; in-memory store/provider; Kubernetes resource service + pipeline starter + watcher registry; background queue; dispatcher; processors (`ResourceStoreUpdater` or slim, `EventPipelineMetricsProcessor`, details collectors); query services | 193-251 |
| MultiContext | mapper; aggregators; Kubernetes infra services; cache entry builder; `ExpiringResourceDictionaryCache`; `KubernetesResourceProvider`; query services | 253-289 |
| FileRepository | mapper; aggregators; `FileTrivyReportService`; cache entry builder; expiring cache; `FileTrivyReportProvider`; query services | 291-327 |
| Disabled | null query services + `NullResourceRepository` | 177-183 |

Kind-specific choices are `switch (typeof(TReport).Name)` blocks: mapper, cache entry builder, in-memory cache type,
cluster-scoped vs namespaced pipeline (lines 681-1260).

## 4. Domain model

### Report entities

| Kind | Id type | Shape | Evidence |
|------|---------|-------|----------|
| `VulnerabilityReport`, `SbomReport`, `ExposedSecretReport` | `Digest` | Image report (`IImageReport`): one per image digest, with `Occurrences` (one per CR: workload, container, namespace, uid) | `Domain/Trivy/Entities/VulnerabilityReport.cs:7-22` |
| `ConfigAuditReport`, `RbacAssessmentReport`, `InfraAssessmentReport` | `Uid` | Namespaced security assessment (`ISecurityAssessmentReport`) with a `*Slim` twin | `Domain/Trivy/Entities/*Slim.cs` |
| `ClusterConfigAuditReport`, `ClusterRbacAssessmentReport`, `ClusterInfraAssessmentReport` | `Uid` | Cluster-scoped assessment with a `*Slim` twin | same |
| `ClusterVulnerabilityReport` | `Uid` | Cluster-scoped vulnerabilities with a `*Slim` twin | `Domain/Trivy/Entities/ClusterVulnerabilityReportSlim.cs` |
| `ClusterSbomReport`, `ClusterComplianceReport` | `Uid` | Cluster-scoped | `Domain/Trivy/Entities/*` |

**Report contracts** (`Domain/Trivy/Entities/Abstracts/`, 13 files):

| Interface | Role |
|-----------|------|
| `ITrivyReport<TSelf, TId>` | `MergeFrom`, `IsOtherNewer` |
| `ISlimmable<TSlim>` | `ToSlim()` |
| `IHydratable` | — |
| `INamespacedTrivyReport` | `HasNamespaceName` |
| `IClusterScopedTrivyReport` | — |
| `IHasSeverityCounters` | — |
| `IVulnerabilityReport`, `IVulnerabilitySlimReport` | Vulnerability kinds |
| `ISecurityAssessmentReport`, `ISecurityAssessmentSlimReport` | Assessment kinds |
| `ISbomReport` | SBOM kinds |
| `IResourceReport` | — |

**Merge rule** (`VulnerabilityReport.cs:37-59`): occurrences are unioned. The scan payload (scanner, OS, counters,
vulnerabilities) comes from the newer report by `LastSeenAt`, and ties go to the incoming report.

**Value objects** are `readonly record struct`s or records with validation. Examples:

- `CveId`, with a `CVE-` prefix and length checks (`Domain/Shared/ValueObjects/CveId.cs:5-27`);
- `Digest`, `Uid`, `NamespaceName` (cluster-scoped when empty), `ContextName` (unset means default), `Timestamp`;
- `WatcherScope`, `ResourceLocation`, `ImageReference`, `ScanId`.

Grouped by area: `Domain/Kubernetes/ValueObjects` (12), `Domain/Trivy/ValueObjects/*` (55),
`Domain/Shared/ValueObjects` (6).

### Store abstractions

Evidence: `Domain/Shared/Stores/Abstractions/*`; `Domain/Shared/Details/Abstractions/*`.

```text
IResourceStore<TResource, TKey>        Upsert, Delete(key, uid), Get, ClearByNamespace, ClearContext     (write side)
IResourceProvider<TResource, TKey>     GetResource(s), GetResourceSummary/Summaries, GetResourceIds      (read side)
IResourceRepository = Store + Provider             in-memory default-context caches
IExpiringResourceProvider / Repository  + Clear    multi-context and file-repository caches
IResourceEntryProvider<TEntry, TKey>   the stored entries (e.g. slims) without hydration
IDetailStore / IDetailProvider / IDetailRepository   shared details, with TouchedAt and RemoveIf
NullResourceRepository, NullExpiringResourceRepository   for disabled kinds
```

### Other domain areas

| Area | Contents | Evidence |
|------|----------|----------|
| History | `Snapshot` (key, metadata, vulnerabilities, deltas, `ModifyMoment`), `SnapshotKey(Digest, CvesHash)`, the `SnapshotTimeline` placement service, the retention service, hashes, and the fixed-version history entities | `Domain/History/*` |
| Scan on Demand | `OnDemandScan`, an immutable state machine (`MarkRunning`, `MarkCompleted`, `MarkFailed`, `MarkTimedOut`, ... with `EnsureState` guards); `OnDemandScanResult`; `ImageReference` (normalization as container runtimes do it: `docker.io`, `library/`, `latest`) | `Domain/ScanOnDemand/Entities/OnDemandScan.cs:3-87`; `Domain/ScanOnDemand/ValueObjects/ImageReference.cs` |
| End of life | `EolProduct`, `EolRelease`, `EolCycleMatcher` | `Domain/EndOfLife/*` |
| CVE enrichment | `CveInfo`, `KevEntry`, `EpssScore`, `EuvdEntry`, `CirclInfo` | `Domain/CveEnrichment/Entities/*` |

## 5. Kubernetes integration

| Component | Responsibility | Evidence |
|-----------|----------------|----------|
| `KubernetesClientFactory` | One client per kubeconfig context. Config comes from `Kubernetes:KubeConfigFileName`, else in-cluster, else `~/.kube/config`. Also the `IContextProvider` for multi-context | `Infrastructure/Kubernetes/ClientFactory/KubernetesClientFactory.cs:60-201` |
| `TrivyReportCrdFactory` + `*Crd` | Group `aquasecurity.github.io`, version `v1alpha1`, plural names per kind | `Infrastructure/Trivy/Factories/TrivyReportCrdFactory.cs:22-36`; for example `Infrastructure/Trivy/Schema/VulnerabilityReports/Crds/VulnerabilityReportCrd.cs` |
| `*CustomResourceService` | Paged list and watch, cluster-scoped or namespaced. A page that fails to deserialize is re-read item by item, so one malformed CR is skipped rather than failing the page | `Infrastructure/Kubernetes/Services/ClusterScopedCustomResourceService.cs:39`; `NamespacedCustomResourceService.cs:44,68` |
| `KubernetesWatchSession` | The list+watch loop per type and scope | `Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSession.cs` |
| `WatchFailureClassifier`, `WatchRetryPolicy` | Exception → category (`Gone`, `Throttled`, `ServerTransient`, `Transport`, `Unauthorized`, `Forbidden`, `NotFound`, `Unknown`) → delay; the Red rule | `.../WatchSessions/Failures/*`; `Application/Kubernetes/Models/WatchFailure.cs` |
| `KubernetesWatchSessionThrottle` | Shared semaphore for initial lists | `.../WatchSessions/KubernetesWatchSessionThrottle.cs` |
| Watcher registries + starters | Create, track, and recreate sessions per `WatcherScope`; the cluster-scoped starter per kind; `NamespacedWatchersStarter` for the namespaced kinds | `Infrastructure/Kubernetes/EventPipeline/Services/WatcherRegistries/*`; `Application/Kubernetes/EventPipeline/EventPipelineStarters/*` |
| `NamespacePolicyProvider` | Include, exclude, and reserved namespaces, fixed at startup; the field selector | `Application/Kubernetes/Namespaces/*` |
| Watcher state | `WatcherStateEventProcessor` (status per watcher), the timed refresh/recreate service, and `WatcherStateAlertRefresh` (the only alert emitter) | `Infrastructure/Kubernetes/WatcherStates/*` |

## 6. Data path: CR → domain → cache → DTO

```text
Infrastructure/Trivy/Schema/*            CR models (CustomResource + report schema types)
  │  IResourceMapper<TCr, TReport>       Infrastructure/Trivy/Mappers/ToDomain/*  (+ IResourceKeyProvider)
  ▼
ResourceMaterializer                     Infrastructure/Kubernetes/ResourceMaterializer/ResourceMaterializer.cs
  ▼  domain report (immutable record)
ICacheEntryBuilder<TReport, TId>         Infrastructure/Trivy/CacheEntryBuilders/*
  │  heavy parts -> PersistenceModels    Infrastructure/Trivy/PersistenceModels/* ([MemoryPackable])
  │  -> ICacheEntityCodec.Encode         BrotliMemoryPackCacheEntityCodec (registered once)
  ▼
CacheEntry { Entry = summary/slim, EncodedDetails = byte[] }   in ResourceDictionaryCache
  ▼  read: ToEntity (decode + map back) / HydratingResourceProvider (slim + details stores)
Query service -> Application/Trivy/Queries/Trivy/Mappers/*  (ToDtos, ToDenormalizedDtos, ToDto)
  ▼
DTO (Application/*/Queries/Models) -> controller -> System.Text.Json source-generated context
```

Evidence: `Infrastructure/Trivy/CacheEntryBuilders/VulnerabilityReportCacheEntryBuilder.cs:11-40`;
`Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:119,681-870`;
`Application/Trivy/Queries/Trivy/Services/VulnerabilityReports/VulnerabilityReportService.cs:9-60`.

- **Summaries first.** `TrivyQuerySupport.GetResources` filters on the cheap summaries (namespace, severities) and
  decodes only the matching ids (`Application/Trivy/Queries/Trivy/Shared/TrivyQuerySupport.cs:11-90`).
- **Error envelope.** `QueryResponse<T>(Payload, Error)` carries a non-fatal error with partial data
  (`Application/Shared/Queries/QueryResponse.cs`).
- **Stable row ids.** `DeterministicId.Create(...)` builds GUIDs by hashing field values, so table rows have the same
  id across requests (`Application/Shared/Queries/Identity/DeterministicId.cs`).
- **Commented-out profiling code** (`PerfTimers`) is left in `VulnerabilityReportCacheEntryBuilder.cs:37-65`.

## 7. HTTP API conventions

| Convention | Detail | Evidence |
|------------|--------|----------|
| Controllers | `[ApiController]`, `[Route("api/<kebab-name>")]`, primary-constructor injection of one or more query services, thin actions | `Api/Trivy/Controllers/VulnerabilityReportsController.cs:8-40` |
| OpenAPI | Every action has `Name = "<OperationId>"`, which becomes the generated client's method name, plus `[ProducesResponseType]` for 200/400/404/500 with `application/json` or `application/problem+json` | same |
| Errors | `Problem(statusCode, title, detail)` for 400 and 404; unhandled exceptions go to `UseExceptionHandler` + `AddProblemDetails` (Production) | `ApiServiceRegistrationExtensions.cs:55`; `ApiApplicationPipelineExtensions.cs:19-27` |
| Status semantics | Some lookups answer 200 with an error status in the body (for example CVE details when the provider failed) | `Api/CveDetails/Controllers/CveDetailsController.cs:11-13` |
| Cancellation | About 94 of 120 async actions take a `CancellationToken` (rough grep). For example `GET /api/vulnerability-reports` does not pass one, while its service accepts it (`VulnerabilityReportsController.cs:14-15`) | grep over `Api/**/*Controller.cs` |
| Content negotiation | `RespectBrowserAcceptHeader`, an XML output formatter, a global `Produces("application/json")` filter | `ApiServiceRegistrationExtensions.cs:195-200` |
| Serialization | A `JsonSerializerContext` per area (28 contexts) chained into `TypeInfoResolverChain`, plus custom `DateTime` and `DateTime?` converters | `ApiServiceRegistrationExtensions.cs:159-193`; `Infrastructure/Shared/JsonConverters/*` |
| Browser-only endpoints | `/auth/login` and `/auth/logout`: no `[ApiController]`, hidden from Swagger, redirects | `Api/Authentication/Controllers/AuthenticationController.cs:11-18` |
| Hubs | `Hub` subclasses with server-to-client methods only. The client methods are string constants (`ReceiveAddedAlert`, `ScanOnDemandHub.ScansChangedMethod`) | `Api/Alerts/Hubs/AlertsHub.cs`; `Api/ScanOnDemand/Hubs/*` |
| Health | `IHealthCheck` implementations in `Api/Kubernetes/HealthChecks`, mapped anonymously | `Composition/Health/*` |

## 8. Event pipelines

Two pipelines share one generic engine (`Application/Shared/EventPipeline/*`, `Infrastructure/BackgroundQueues/BackgroundQueue.cs`):

| Pipeline | Event | Queue | Processors |
|----------|-------|-------|------------|
| Kubernetes, per report kind | `KubernetesEvent<TResource, TKey>` (scope, location, type, resource, uid, failure, malformed) | `KubernetesBackgroundQueue<TResource, TKey>` | `IKubernetesEventProcessor<TResource, TKey>`: all registrations for the type |
| History | `HistoryEvent<Snapshot>` | `HistoryBackgroundQueue<Snapshot>` | `IHistoryEventProcessor<Snapshot>`: today only `VulnerabilityReportsHistoryMetricsProcessor` |

Evidence: `Application/Kubernetes/Models/KubernetesEvent.cs`; `Composition/History/HistoryServiceRegistrationExtensions.cs:131-143`.

**Event types** (`PipelineEventType`): `InitialAdded`, `Added`, `Modified`, `Deleted`, `Initialized`, `Flushed`,
`Error`, `Throttled`, `Skipped`, `Bookmark`, `WatcherConnected`, `Unknown`. The processors switch over them
explicitly and logs a warning on `Unknown` (`Application/Kubernetes/EventPipeline/EventProcessors/ResourceStoreUpdater.cs:21-52`).

**Processors per kind** in default-context mode:

| Processor | Kinds | Evidence |
|-----------|-------|----------|
| `ResourceStoreUpdater`, or `SlimProjectionProcessor` → `ResourceStoreUpdater<Slim>` | all | `TrivyReportServiceRegistrationExtensions.cs:239-243` |
| `DetailsCollector` subclasses | slim kinds, SBOM | `TrivyReportServiceRegistrationExtensions.cs:391-680` |
| `EventPipelineMetricsProcessor` | all | `TrivyReportServiceRegistrationExtensions.cs:245-247` |
| `WatcherStateEventProcessor` | all | `Composition/WatcherStates/*` |
| `VulnerabilityReportsHistoryRefresher` | VR | `Composition/History/HistoryServiceRegistrationExtensions.cs:98` |
| `FixedVersionHistoryCollector` | VR, CVR | `Composition/History/HistoryServiceRegistrationExtensions.cs:114-119` |
| `EolSubjectCollector` | VR, CVR | `Application/EndOfLife/KubernetesEventProcessors/EolSubjectCollector.cs` |
| CVE subject collectors | VR, CVR | `Composition/CveSubjects/*` |

**Execution semantics:**

- **Concurrency:** one dequeue loop per type. For each event the processors run concurrently through `Task.WhenAll`,
  and the next event waits for all of them (`Application/Shared/EventPipeline/EventDispatchers/EventDispatcher.cs:34-96`).
- **Errors:** processor exceptions are logged and the event is dropped for that processor.
- **Backpressure:** the bounded channel uses `FullMode.Wait`, so a slow processor slows the watcher.

## 9. Background services

There are 14 registrations, 2 of them per detail family.

| Service | Kind | Schedule | Evidence |
|---------|------|----------|----------|
| `EventPipelineHostedService` | BackgroundService | Starts all `IEventPipelineStarter`s, then the watchers | `Application/Shared/EventPipeline/HostedServices/EventPipelineHostedService.cs` |
| `WatcherStateCacheTimedHostedService` | IHostedService + timer | Watcher staleness, recreation, alert refresh | `Infrastructure/Kubernetes/WatcherStates/HostedServices/*` |
| `DetailsHousekeepingHostedService` (per detail family) | BackgroundService | `Details:HousekeepingIntervalInSeconds` | `Application/Shared/Details/Services/DetailsHousekeepingHostedService.cs` |
| `FixedVersionHistoryHousekeepingHostedService` | BackgroundService | Same interval, longer grace | `Application/History/FixedVersionHistory/Housekeeping/*` |
| `VulnerabilityReportsHistoryRetentionTimedHostedService` | IHostedService + timer | `History:Retention:RunIntervalInMinutes`; skips a tick while the previous run is still going | `Application/History/VulnerabilityReportsHistory/Retention/*:55-70` |
| `OnDemandScanRunnerHostedService` | IHostedService | `PollIntervalSeconds`, or woken by a submit; cleanup every 10 min | `Application/ScanOnDemand/HostedServices/*` |
| `KevTimedHostedService`, `EpssTimedHostedService`, `EuvdTimedHostedService`, `CveEnrichmentHousekeepingHostedService` | timed | `CveEnrichment:*` | `Application/CveEnrichment/Services/*` |
| `EndOfLifeTimedHostedService` | timed | `EndOfLife:ProcessingIntervalInSeconds` | `Application/EndOfLife/Services/*` |
| `GitHubReleaseCacheTimedHostedService` | IHostedService + timer | `GitHub:CheckForUpdatesIntervalInMinutes` | `Application/Releases/Services/*` |
| `DistributedCacheConnectionProvider` | IHostedService | Connects at start | `Infrastructure/Caching/Distributed/DistributedCacheConnectionProvider.cs` |

Every job reports to `IJobStatusRegistry` (`Register`, `Started`, `Succeeded`, `Failed`, `Skipped`), and the UI shows
it (`Application/Shared/Jobs/*`). `Application/Alerts/Internals/SingleBucketTimedHostedService.cs` and
`MultiBucketTimedHostedService.cs` are random-alert demo generators (`async void` timer callbacks) that nothing
registers (`Composition/Alerts/AlertsServiceRegistrationExtensions.cs:5-12`); they are dead code.

## 10. Redis / Valkey layer

| Piece | Role | Evidence |
|-------|------|----------|
| `DistributedCacheConnectionProvider` | One `ConnectionMultiplexer` | `Infrastructure/Caching/Distributed/DistributedCacheConnectionProvider.cs` |
| `DistributedCacheExecutor.ExecuteAsync(db => ...)` | Retries connection and timeout errors with decorrelated jitter; other errors pass through | `DistributedCacheExecutor.cs:20-80` |
| `DistributedCachePrimitives` | Hash and timestamp helpers, a `SCAN` iterator, delete by pattern | `DistributedCachePrimitives.cs:236-320` |
| `ICacheEntityCodecFactory` | The codec by name, read from each stored entry | `Infrastructure/Caching/CacheEntityCodec/Factories/CacheEntityCodecFactory.cs` |
| Stores | `DistributedCacheVulnerabilityReportsHistoryStore` (762 lines), `DistributedCacheFixedVersionHistoryStore` (433), `DistributedCacheOnDemandScanStore` | `Infrastructure/History/Stores/*`; `Infrastructure/ScanOnDemand/Stores/*` |
| Migrator | `IPersistenceMigration { Order, Name, RunAsync }`, a runner, a history store | `Infrastructure/History/Migrations/Migrator/*` |

The key layout is in the map's Data stores section and in [architecture.md](architecture.md) §8. The
`Migrator/mini-doc.md` usage example refers to `RedisPersistenceMigrationHistory` and `RunAsync`, names that no
longer exist (the runner's method is `RunMigrationsAsync`).

## 11. Outbound integrations

| Client | Kind | Notes | Evidence |
|--------|------|-------|----------|
| `GitHubClient` | typed `HttpClient` | Releases of the dashboard and of Trivy Operator | `Composition/GitHub/ReleasesServiceRegistrationExtensions.cs:52-56` |
| `EndOfLifeClient` | typed `HttpClient` | endoflife.date v1 | `Composition/EndOfLife/EndOfLifeServiceRegistrationExtensions.cs:70-74` |
| `KevClient`, `EpssClient`, `EuvdClient` | typed `HttpClient` | Per-source timeout | `Composition/CveEnrichment/CveEnrichmentServiceRegistrationExtensions.cs:75-95` |
| `CveOrgClient`, `NvdClient` | named `HttpClient` | NVD has a local fail-fast `NvdRateLimiter` | `Composition/CveDetails/CveDetailsServiceRegistrationExtensions.cs:104-123`; `Infrastructure/Nvd/Services/NvdRateLimiter.cs` |

- **User-Agent:** every client sends `Constants.UserAgentName` (`TrivyOperator.Dashboard/2.0`) (`Constants.cs:5`, used
  in the four registration files above).
- **No resilience handlers:** failures are cached as errors for `ErrorTtlInMinutes` and retried on the next
  processing tick.

## 12. Security components

| Component | Role | Evidence |
|-----------|------|----------|
| `AuthenticationServiceRegistrationExtensions` | OIDC + cookie setup, fail-closed validation, fallback authorization policy | `Composition/Authentication/*` |
| `InMemoryTicketStore`, `SessionCookieEvents`, `OidcEvents` | Server-side sessions, expiry and audit; 401 instead of redirects for API calls and hubs; redirect URIs from `PublicAddress` | `Infrastructure/Authentication/*` |
| `OidcPresetResolver`, `OidcClaimSettings` | Claim mapping per provider (Generic, Entra, ADFS, Keycloak) | `Infrastructure/Authentication/OidcPresetResolver.cs` |
| `ICurrentUser` (`AnonymousCurrentUser`, `HttpContextCurrentUser`), `ICurrentUserService` | The user abstraction for the authorization to come; `GET /api/auth/me` | `Application/Authentication/*`; `Infrastructure/Authentication/*` |
| `SecurityHeadersMiddleware`, `SameOriginRequestMiddleware`, `AllowedOriginsPolicy`, `PublicAddress` | Web hardening; the app's own origin and path base | `Infrastructure/WebSecurity/*` |
| `ScanRequestValidator`, `ScanPodSpecBuilder` | Scan input validation, scan pod isolation | `Application/ScanOnDemand/Services/ScanRequestValidator.cs`; `Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs` |

## 13. Extension points (observed touchpoints, not a mandated procedure)

Inferred from how the existing features are wired; please verify against a real change.

**A new Trivy report kind:**

1. CR schema + `*Crd` under `Infrastructure/Trivy/Schema/<Kind>s`, and a case in `TrivyReportCrdFactory`.
2. Domain entity (+ slim) under `Domain/Trivy/Entities`, implementing `ITrivyReport<TSelf, TId>` and the matching
   marker interfaces.
3. Mapper under `Infrastructure/Trivy/Mappers/ToDomain`; cache entry builder (+ persistence models).
4. Cases in `TrivyReportServiceRegistrationExtensions`: `AddReportMapper`, `AddCacheEntryBuilder`,
   `AddReportInMemoryCache`, `AddReportKubernetesPipelineServices`, `AddTrivyQueryRelatedServices`,
   `AddTrivyQueryRelatedNullServices`, `AddAggregatorServices`, plus the call in `AddTrivyReportRelatedServices`.
5. Query service, DTOs, and mappers under `Application/Trivy/Queries/Trivy`; controller and JSON context under
   `Api/Trivy`; the context registered in `ApiServiceRegistrationExtensions.ConfigureJson`.
6. `EnabledTrivyReports:<Kind>` in `appsettings.json`, `EnabledTrivyReportsOptions`, and the Helm chart; the
   `*CrSubpath` for the file repository.
7. RBAC is already `aquasecurity.github.io/*`.
8. Frontend: regenerate the client, add a page, add a menu entry with its `reportId`.

**A new endpoint:** controller action with `Name =` and `[ProducesResponseType]`; a DTO in `Application/<Feature>/Queries/Models`;
the type in the area's `JsonSerializerContext`; then `npm run update-endpoints:local && npm run prebuild`
(`.claude/CLAUDE.md`).

**A new background job:** a hosted service registered in the feature's composition; `IJobStatusRegistry.Register`
with a `JobDefinition`; options under `Application/<Feature>/Options` bound in the composition.

**A new setting:** an options property with its default, a key in `appsettings.json`, an env var or Helm value. Keep
the code and the shipped defaults equal; [configuration.md](configuration.md) §3 lists where they differ today.

## 14. Backend debt pointers

All of these are detailed in the map's Risks section:

- the unbounded history retry (risk 1);
- history metric coverage and `lastSeenAt` (risks 2-3);
- phantom occurrences (risk 7);
- implicit processor ordering (risk 8);
- the ambient context in stores (risk 9);
- the readiness stub (risk 10);
- `SCAN` per event (risk 15);
- full decode in data health (risk 16);
- the unused Polly package, the large registration files, the dispatcher restart check, and partial cancellation-token
  use (risk 19 and §7 above);
- no test project (risk 13).
