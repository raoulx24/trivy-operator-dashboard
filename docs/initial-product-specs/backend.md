# Backend (ASP.NET Core)

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25
- **Status:** describes what exists; it authorizes no work. The short paths are explained in [README.md](README.md).
- **Diagrams** are in [architecture.md](architecture.md); risks and embedded decisions are in
  [existing-system-map.md](existing-system-map.md). This document is the code-level companion of
  [frontend.md](frontend.md).
- **Not read in detail:** the Home query logic (`Application/Home/Queries/Services/`), the enrichment and end-of-life
  clients, the file-repository readers, the multi-context provider, the second half of the image-updates service, and
  the V2 migration body.

---

## 1. Stack

| Concern | Choice | Evidence |
|---------|--------|----------|
| Runtime | .NET 10 (`net10.0`), nullable on, implicit usings; RIDs win-x64, linux-x64, linux-arm64 | `src/backend/Directory.Build.props:2-8`; `Composition/TrivyOperator.Dashboard.Composition.csproj:5`; `src/backend/global.json` |
| Web | ASP.NET Core MVC controllers, SignalR, minimal health endpoints, static files | `Composition/Api/ApiServiceRegistrationExtensions.cs:30-77`; `Composition/Api/ApiEndpointExtensions.cs:8-19` |
| Kubernetes | KubernetesClient 21 (typed core API, and `CustomResource` for the Trivy CRDs) | `Infrastructure/TrivyOperator.Dashboard.Infrastructure.csproj:22` |
| Persistence | StackExchange.Redis 3.6 (Redis/Valkey); MemoryPack 1.22 with its source generator | `TrivyOperator.Dashboard.Infrastructure.csproj:25-29,34` |
| Auth | `Microsoft.AspNetCore.Authentication.OpenIdConnect`, and cookies | `TrivyOperator.Dashboard.Infrastructure.csproj:30-32` |
| Telemetry | OpenTelemetry (hosting, ASP.NET Core, HTTP, runtime; console, OTLP, Prometheus exporters) | `TrivyOperator.Dashboard.Composition.csproj:9-15` |
| Logging | Serilog (console, file, expressions, environment and thread enrichers) | `TrivyOperator.Dashboard.Composition.csproj:16-25` |
| API docs | Swashbuckle (non-Production only) | `TrivyOperator.Dashboard.Composition.csproj:26` |
| Unused | `Microsoft.Extensions.Http.Polly` | `TrivyOperator.Dashboard.Infrastructure.csproj:33`; no usage in code |

## 2. Project layout

Five projects in `src/backend/TrivyOperator.Dashboard.sln`, one per layer, with one folder per feature inside each. The
reference directions are in [architecture.md](architecture.md) §2.

```text
src/backend/
  TrivyOperator.Dashboard.Api/              68 files   controllers, hubs, health checks, JSON contexts
  TrivyOperator.Dashboard.Application/     354 files   query services, event processors, hosted services, options
  TrivyOperator.Dashboard.Domain/          196 files   entities, value objects, domain services, store interfaces
  TrivyOperator.Dashboard.Infrastructure/  316 files   Kubernetes, caches, Redis, HTTP clients, auth, web security
  TrivyOperator.Dashboard.Composition/      63 files   the executable: Program.cs, composition root, appsettings.json,
                                                       serilog.config.json, endoflife.config.json, wwwroot (favicon;
                                                       the SPA is copied in at image build)
```

### Features across layers

| Feature | Api | Application | Domain | Infrastructure | Composition |
|---------|:---:|:-----------:|:------:|:--------------:|:-----------:|
| Trivy reports (12 kinds) | `Trivy` | `Trivy` | `Trivy` | `Trivy`, `Kubernetes`, `Caching`, `FileRepository` | `Trivy` |
| Kubernetes (contexts, namespaces, watchers) | `Kubernetes` | `Kubernetes` | `Kubernetes` | `Kubernetes` | `Kubernetes`, `WatcherStates` |
| History (VR snapshots, fixed versions) | `History` | `History` | `History` | `History` | `History`, `DistributedCache` |
| Digest lifetimes | — | `DigestLifetimes` | `DigestLifetimes` | `DigestLifetimes` | `DigestLifetimes` |
| Image updates | `ImageUpdates` | `ImageUpdates` | `ImageUpdates` | `ImageUpdates` | `ImageUpdates` |
| Home | `Home` | `Home` | — | — | `Home` |
| Image and vulnerability overview | `ImageOverview`, `VulnerabilityOverview` | same | — | — | same |
| Scan on Demand | `ScanOnDemand` | `ScanOnDemand` | `ScanOnDemand` | `ScanOnDemand` | `ScanOnDemand` |
| CVE enrichment (KEV, EPSS, EUVD) | `CveEnrichment` | `CveEnrichment` | `CveEnrichment` | `CveEnrichment` | `CveEnrichment`, `CveSubjects` |
| CVE details (CVE.org, NVD) | `CveDetails` | `CveDetails` | `CveDetails` | `CveOrg`, `Nvd` | `CveDetails` |
| Advisory details (OSV.dev) | `AdvisoryDetails` | `AdvisoryDetails` | `AdvisoryDetails` | `Osv` | `AdvisoryDetails` |
| End of life | `EndOfLife` | `EndOfLife` | `EndOfLife` | `EndOfLife` | `EndOfLife` |
| Releases (GitHub) | `AppVersions` | `Releases`, `AppVersions` | `Releases` | `GitHub` | `GitHub` |
| Alerts | `Alerts` | `Alerts` | — | `Kubernetes/WatcherStates/Refresher` | `Alerts` |
| Authentication, web security | `Authentication` | `Authentication` | — | `Authentication`, `WebSecurity` | `Authentication` |
| Backend settings | `BackendSettings` | `BackendSettings` | — | — | `BackendSettings` |
| Observability | — | `Metrics` | — | `Metrics` | `Observability`, `Health` |

Inside a feature, `Abstractions/` holds interfaces, `Models/` DTOs, `Options/` settings, `Mappers/` mapping extensions,
and `Serializations/` JSON contexts.

## 3. Host bootstrap and composition root

`Composition/Program.cs:26-88` runs these steps in order; the sequence diagram is in
[architecture.md](architecture.md) §4:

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
13. persistence migrations;
14. the middleware pipeline;
15. endpoints;
16. run.

`AddTrivyOperatorDashboardServices` registers the features in this order: job status, alerts, backend settings, GitHub,
end of life, image updates, CVE subjects, CVE enrichment, CVE details, advisory details, Kubernetes, namespaces, Trivy
reports, image overview, vulnerability overview, watcher state, history, Scan on Demand, digest lifetimes, home, and
last the null migration runner
(`Composition/TrivyOperatorDashboard/TrivyOperatorDashboardServiceRegistrationExtensions.cs:26-50`).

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
  (`Composition/History/HistoryServiceRegistrationExtensions.cs:43-77`). Null query services report
  `IsEnabled = false`; real ones derive from `QueryService` (`IsEnabled => true`)
  (`Application/Shared/Queries/Services/QueryService.cs`).
- **Raw configuration helpers.** The resolvers read raw configuration through extension methods (`LoadUseHistory`,
  `LoadUseDefaultContext`, ...; `Composition/Configuration/TrivyDashboardConfigurationReader.cs:66-170`). Some of their
  defaults differ from the options classes ([configuration.md](configuration.md) §3).
- **Composition log.** `CompositionLogger` is a static logger available before the container is built. It logs every
  decision ("Adding ... services", "... disabled") (`Composition/Shared/CompositionLogger.cs`).
- **Keyed services** separate the detail families: `DetailFamilies.Vulnerability` and `.Sbom`, and the plain strings
  "ConfigAudit", "InfraAssessment", and "RbacAssessment" (`Composition/Trivy/DetailFamilies.cs`;
  `Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:412-455`).

**Trivy report wiring.** `Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs` has 1426 lines. It is generic
over `<TReportCr, TReport, TId>` and calls `AddTrivyReportServices` once per kind (lines 129-153). What each mode
registers:

| Mode | Registered per kind | Lines |
|------|---------------------|-------|
| DefaultContext | mapper; slim services or a cache entry builder; `ResourceDictionaryCache`; in-memory store and provider; Kubernetes resource service, pipeline starter, and watcher registry; background queue; dispatcher; processors; query services | 211-269 |
| MultiContext | mapper; aggregators; Kubernetes infra services; cache entry builder (slim for the vulnerability kinds); `ExpiringResourceDictionaryCache`; `KubernetesResourceProvider`; query services | 271-310 |
| FileRepository | mapper; aggregators; `FileTrivyReportService`; cache entry builder; expiring cache; `FileTrivyReportProvider`; query services | 312-349 |
| Disabled | null query services and `NullResourceRepository` | 192-201 |

The kind-specific choices are 11 `switch` blocks over the type name: null services, slim services, mapper, cache entry
builder, in-memory cache type, pipeline (cluster-scoped or namespaced), query services, aggregators (lines 353-1358).

## 4. Domain model

### Report entities

| Kind | Id type | Shape | Evidence |
|------|---------|-------|----------|
| `VulnerabilityReport`, `SbomReport`, `ExposedSecretReport` | `Digest` | Image report (`IImageReport`): one per image digest, with `Occurrences` (one per CR: workload, container, namespace, uid). The vulnerability report has a `*Slim` twin | `Domain/Trivy/Entities/VulnerabilityReport.cs:9-61` |
| `ConfigAuditReport`, `RbacAssessmentReport`, `InfraAssessmentReport` | `Uid` | Namespaced security assessment (`ISecurityAssessmentReport`) with a `*Slim` twin | `Domain/Trivy/Entities/ConfigAuditReportSlim.cs` |
| `ClusterConfigAuditReport`, `ClusterRbacAssessmentReport`, `ClusterInfraAssessmentReport` | `Uid` | Cluster-scoped assessment with a `*Slim` twin | `Domain/Trivy/Entities/ClusterConfigAuditReportSlim.cs` |
| `ClusterVulnerabilityReport` | `Uid` | Cluster-scoped vulnerabilities with a `*Slim` twin | `Domain/Trivy/Entities/ClusterVulnerabilityReportSlim.cs` |
| `ClusterSbomReport`, `ClusterComplianceReport` | `Uid` | Cluster-scoped | `Domain/Trivy/Entities/ClusterSbomReport.cs` |

**Report contracts** (`Domain/Trivy/Entities/Abstracts/`, 13 files; `Domain/Shared/Abstractions/IEntity.cs`):

| Interface | Role |
|-----------|------|
| `IEntity<TId>` | `Id`, `LastSeenAt`, `HasNamespaceName` |
| `ITrivyReport<TSelf, TId>` | `MergeFrom`, `IsOtherNewer` |
| `IImageReport<TSelf>`, `IResourceReport<TSelf>` | Reports keyed by digest, and by uid |
| `ISlimmable<TSlim>`, `IHydratable<TReport, TDetail>` | `ToSlim()`, and back with `Hydrate(details)` |
| `INamespacedTrivyReport`, `IClusterScopedTrivyReport` | Empty markers |
| `IHasSeverityCounters` | Severity counters, used to filter without decoding |
| `IVulnerabilityReport`, `IVulnerabilitySlimReport`, `ISecurityAssessmentReport`, `ISecurityAssessmentSlimReport`, `ISbomReport` | One per payload family |

**Merge rule** (`Domain/Trivy/Entities/VulnerabilityReport.cs:30-51`): occurrences are unioned. The scan payload
(scanner, OS, counters, vulnerabilities) comes from the newer report by `LastSeenAt`, and ties go to the incoming
report.

**Value objects** are `readonly record struct`s or records with validation. Two styles exist, and the difference
matters: some turn bad input into a sentinel (`CveId`, `Digest`: `IsValid` is false), others throw (`Severity`,
`VulnerabilityScore`, `Uid`), see risk 6 in the map
(`Domain/Shared/ValueObjects/CveId.cs:5-23`, `Domain/Trivy/ValueObjects/Shared/Severity.cs:26-42`). Grouped by area:
`Domain/Kubernetes/ValueObjects` (11 files), `Domain/Trivy/ValueObjects` (57), `Domain/Shared/ValueObjects` (6).

### Store abstractions

Evidence: `Domain/Shared/Stores/Abstractions/`, `Domain/Shared/Details/Abstractions/`.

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
| History | `Snapshot` (key, vulnerabilities, metadata, `ModifyMoment`, deltas), `SnapshotKey(Digest, CvesHash)`, the `SnapshotTimeline` placement service, the retention service, hashes, and the fixed-version history entities | `Domain/History/` |
| Digest lifetimes | `DigestLifetime`: when a digest and each of its tags were seen in the cluster and in the registry; `TagTimelineBuilder` | `Domain/DigestLifetimes/` |
| Image updates | `ImageUpdateSubject` (repository, tag, digest), version parsing and comparison of tags | `Domain/ImageUpdates/` |
| Scan on Demand | `OnDemandScan`, an immutable state machine with `EnsureState` guards; `OnDemandScanResult`; `ImageReference` (normalization as container runtimes do it: `docker.io`, `library/`, `latest`) | `Domain/ScanOnDemand/Entities/OnDemandScan.cs:9-112`; `Domain/Trivy/ValueObjects/Shared/ImageReference.cs` |
| End of life | `EolProduct`, `EolRelease`, `EolCycleMatcher` | `Domain/EndOfLife/` |
| CVE enrichment, CVE and advisory details | `CveInfo`, `KevEntry`, `EpssScore`, `EuvdEntry`; the details of one CVE or advisory | `Domain/CveEnrichment/`, `Domain/CveDetails/`, `Domain/AdvisoryDetails/` |

## 5. Kubernetes integration

| Component | Responsibility | Evidence |
|-----------|----------------|----------|
| `KubernetesClientFactory` | One client per kubeconfig context. The configuration comes from `Kubernetes:KubeConfigFileName`; when that is empty or missing (a warning), in-cluster; else `~/.kube/config`. Also the `IContextProvider` for multi-context | `Infrastructure/Kubernetes/ClientFactory/KubernetesClientFactory.cs:24-201` |
| `TrivyReportCrdFactory` and the `*Crd` classes | Group `aquasecurity.github.io`, version `v1alpha1`, plural names per kind | `Infrastructure/Trivy/Factories/TrivyReportCrdFactory.cs:22-37`; `Infrastructure/Trivy/Schema/VulnerabilityReports/Crds/VulnerabilityReportCrd.cs` |
| `*CustomResourceService` | Paged list, and watch with bookmarks, cluster-scoped or namespaced. A page that cannot be deserialized is read again item by item, so one malformed CR is skipped instead of failing the page | `Infrastructure/Kubernetes/Services/NamespacedCustomResourceService.cs:47-145`; `ClusterScopedCustomResourceService.cs:42` |
| `KubernetesWatchSession` | The list and watch loop per type and scope | `Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSession.cs:18-403` |
| `WatchFailureClassifier`, `WatchRetryPolicy` | Exception → category (`Gone`, `Throttled`, `ServerTransient`, `Transport`, `Unauthorized`, `Forbidden`, `NotFound`, `Unknown`) → delay; the Red rule | `Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/Failures/WatchFailureClassifier.cs:18-52`; `WatchRetryPolicy.cs:10-59` |
| `KubernetesWatchSessionThrottle` | Shared semaphore for initial lists | `Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSessionThrottle.cs` |
| Watcher registries and starters | Create, track, and recreate sessions per `WatcherScope`; the cluster-scoped starter per kind; `NamespacedWatchersStarter` for the namespaced kinds | `Infrastructure/Kubernetes/EventPipeline/Services/WatcherRegistries/`; `Application/Kubernetes/EventPipeline/EventPipelineStarters/NamespacedWatchersStarter.cs:10-58` |
| `NamespacePolicyProvider` | Included, excluded, and reserved namespaces, fixed at startup; the field selector | `Application/Kubernetes/Namespaces/NamespacePolicy.cs:14-50` |
| Watcher state | `WatcherStateEventProcessor` (status per watcher), the timed recreate service, and `WatcherStateAlertRefresh` (the only alert emitter; it alerts only on Red) | `Infrastructure/Kubernetes/WatcherStates/Services/WatcherStateEventProcessor.cs:22-77`; `Infrastructure/Kubernetes/WatcherStates/Refresher/WatcherStateAlertRefresh.cs:24-55` |

## 6. Data path: CR → domain → cache → DTO

```text
Infrastructure/Trivy/Schema/             CR models (CustomResource + report schema types)
  │  IResourceMapper<TCr, TReport>       Infrastructure/Trivy/Mappers/ToDomain/  (+ IResourceKeyProvider)
  ▼
ResourceMaterializer                     Infrastructure/Kubernetes/ResourceMaterializer/ResourceMaterializer.cs
  ▼  domain report (immutable record)
ICacheEntryBuilder<TReport, TId>         Infrastructure/Trivy/CacheEntryBuilders/
  │  heavy parts -> PersistenceModels    Infrastructure/Trivy/PersistenceModels/ ([MemoryPackable])
  │  -> ICacheEntityCodec.Encode         BrotliMemoryPackCacheEntityCodec (registered once)
  ▼
CacheEntry { Entry = summary/slim, EncodedDetails = byte[] }   in ResourceDictionaryCache
  ▼  read: ToEntity (decode + map back) / HydratingResourceProvider (slim + details stores)
Query service -> Application/Trivy/Queries/Trivy/Mappers/  (ToDtos, ToDenormalizedDtos, ToDto)
  ▼
DTO (Application/*/Queries/Models) -> controller -> System.Text.Json (reflection, see §7)
```

Evidence: `Infrastructure/Trivy/CacheEntryBuilders/VulnerabilityReportCacheEntryBuilder.cs:12-58`;
`Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:120,775-985`.

- **Summaries first.** `TrivyQuerySupport.GetResources` filters on the cheap summaries (namespaces, severities) and
  decodes only the matching ids. Without a filter it decodes everything
  (`Application/Trivy/Queries/Trivy/Shared/TrivyQuerySupport.cs:10-62`).
- **Error envelope.** `QueryResponse<T>(Payload, Error)` carries a non-fatal error with partial data
  (`Application/Shared/Queries/QueryResponse.cs`).
- **Stable row ids.** `DeterministicId.Create(...)` builds GUIDs by hashing field values, so table rows have the same
  id across requests (`Application/Shared/Queries/Identity/DeterministicId.cs`).
- **Commented-out profiling code** (`PerfTimers`) is left in `VulnerabilityReportCacheEntryBuilder.cs:36-84`.

## 7. HTTP API conventions

| Convention | Detail | Evidence |
|------------|--------|----------|
| Controllers | `[ApiController]`, `[Route("api/<kebab-name>")]`, primary-constructor injection of one or more query services, thin actions | `Api/Trivy/Controllers/VulnerabilityReportsController.cs:9-43` |
| OpenAPI | Actions have `Name = "<OperationId>"`, which becomes the generated client's method name, and `[ProducesResponseType]` with `application/json` or `application/problem+json` | same |
| Errors | `Problem(statusCode, title, detail)` for 400 and 404; unhandled exceptions go to `UseExceptionHandler` and `AddProblemDetails` (Production) | `Composition/Api/ApiServiceRegistrationExtensions.cs:61`; `Composition/Api/ApiApplicationPipelineExtensions.cs:20-28` |
| Status semantics | Some lookups answer 200 with an error status in the body (for example CVE details when the provider failed) | `Api/CveDetails/Controllers/CveDetailsController.cs:11-13` |
| Cancellation | 109 of the 127 async actions take a `CancellationToken`. The other 18 include the lists of vulnerability, exposed-secret, and compliance reports, so a client that leaves does not stop their work | `VulnerabilityReportsController.cs:15-16`; counted by script |
| Content negotiation | `RespectBrowserAcceptHeader`, an XML output formatter, a global `Produces("application/json")` filter | `Composition/Api/ApiServiceRegistrationExtensions.cs:206-211` |
| Serialization | System.Text.Json through reflection, plus custom `DateTime` and `DateTime?` converters. Enums go out as numbers. A `JsonSerializerContext` per area (30 contexts) is appended to `TypeInfoResolverChain`, behind the default resolver, which answers first: the contexts are never used (reproduced; map, risk 18) | `Composition/Api/ApiServiceRegistrationExtensions.cs:168-204`; `Infrastructure/Shared/JsonConverters/` |
| Browser-only endpoints | `/auth/login` and `/auth/logout`: no `[ApiController]`, hidden from Swagger, redirects | `Api/Authentication/Controllers/AuthenticationController.cs:11-61` |
| Hubs | `Hub` subclasses with server-to-client methods only. The client methods are string constants (`ReceiveAddedAlert`, `ScanOnDemandHub.ScansChangedMethod`) | `Api/Alerts/Hubs/AlertsHub.cs:9-19`; `Api/ScanOnDemand/Hubs/ScanOnDemandHubNotifier.cs:16` |
| Health | `IHealthCheck` implementations in `Api/Kubernetes/HealthChecks`, mapped anonymously | `Composition/Health/HealthEndpointExtensions.cs:9-25` |

## 8. Event pipelines

Two pipelines share one generic engine (`Application/Shared/EventPipeline/`,
`Infrastructure/BackgroundQueues/BackgroundQueue.cs`):

| Pipeline | Event | Queue | Processors |
|----------|-------|-------|------------|
| Kubernetes, per report kind | `KubernetesEvent<TResource, TKey>` (scope, location, type, resource, uid, failure, malformed) | `KubernetesBackgroundQueue<TResource, TKey>` | `IKubernetesEventProcessor<TResource, TKey>`: all registrations for the type |
| History | `HistoryEvent<Snapshot>` | `HistoryBackgroundQueue<Snapshot>` | `IHistoryEventProcessor<Snapshot>`: today only `VulnerabilityReportsHistoryMetricsProcessor` |

Evidence: `Application/Kubernetes/Models/KubernetesEvent.cs`;
`Composition/History/HistoryServiceRegistrationExtensions.cs:137-150`.

**Event types** (`PipelineEventType`): `InitialAdded`, `Added`, `Modified`, `Deleted`, `Initialized`, `Flushed`,
`Error`, `Throttled`, `Skipped`, `Bookmark`, `WatcherConnected`, `Unknown`. The processors switch over them explicitly
and log a warning on `Unknown`
(`Application/Kubernetes/EventPipeline/EventProcessors/ResourceStoreUpdater.cs:16-50`).

**Processors per kind** in default-context mode:

| Stage | Processor | Kinds | Evidence |
|-------|-----------|-------|----------|
| 10 | `VulnerabilityDetailsCollector`, `SecurityAssessmentDetailsCollector`, `PurlDetailsCollector` | the slim kinds; SBOM | `Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:496-504,670-681,719-726` |
| 50 | `ResourceStoreUpdater`, or `SlimProjectionProcessor` → `ResourceStoreUpdater<Slim>` | all | `Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:257-262,505-509,682-686` |
| 50 | `EventPipelineMetricsProcessor` | all | `Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:264-265` |
| 50 | `WatcherStateEventProcessor`, `WatcherStateAlertRefresh` | all | `Composition/WatcherStates/WatcherStateServiceRegistrationExtensions.cs:71-207` |
| 50 | `VulnerabilityReportsHistoryRefresher` | VR | `Composition/History/HistoryServiceRegistrationExtensions.cs:96-98` |
| 50 | `FixedVersionHistoryCollector` | VR, CVR | `Composition/History/HistoryServiceRegistrationExtensions.cs:115-121` |
| 50 | `DigestLifetimeCollector` | VR | `Composition/DigestLifetimes/DigestLifetimeServiceRegistrationExtensions.cs:58` |
| 50 | `EolSubjectCollector` | VR, CVR | `Composition/EndOfLife/EndOfLifeServiceRegistrationExtensions.cs:107-120` |

The subjects of CVE enrichment and CVE details have no processor of their own: they are read from the vulnerability
definitions store (`Composition/CveSubjects/CveSubjectsServiceRegistrationExtensions.cs:49-58`).

**Execution semantics:**

- **Concurrency:** one dequeue loop per type. For each event, the stages run one after the other, and the processors of
  a stage in parallel; the next event waits for all of them
  (`Application/Shared/EventPipeline/EventDispatchers/EventDispatcher.cs:14-17,61-124`).
- **Errors:** every processor exception is logged, and the event is dropped for that processor. The next stage still
  runs.
- **A fault of the loop itself** is logged as critical; the loop is not restarted, so that kind stops updating
  (lines 48-58).
- **Backpressure:** the bounded channel uses `FullMode.Wait`, so a slow processor slows the watcher.

## 9. Background services

16 registrations; the details housekeeping repeats per detail type.

| Service | Schedule | Evidence |
|---------|----------|----------|
| `EventPipelineHostedService` | Starts all `IEventPipelineStarter`s, then the watchers | `Application/Shared/EventPipeline/HostedServices/EventPipelineHostedService.cs` |
| `WatcherStateCacheTimedHostedService` | Every minute; recreates stale watchers | `Infrastructure/Kubernetes/WatcherStates/HostedServices/WatcherStateCacheTimedHostedService.cs:33-135` |
| `DetailsHousekeepingHostedService` (per detail type) | `Details:HousekeepingIntervalInSeconds` | `Application/Shared/Details/Services/DetailsHousekeepingHostedService.cs:14-51` |
| `FixedVersionHistoryHousekeepingHostedService` | Same interval, longer grace | `Application/History/FixedVersionHistory/Housekeeping/FixedVersionHistoryHousekeepingHostedService.cs` |
| `VulnerabilityReportsHistoryRetentionTimedHostedService` | `History:Retention:RunIntervalInMinutes`; skips a tick while the previous run is still going | `Application/History/VulnerabilityReportsHistory/Retention/VulnerabilityReportsHistoryRetentionTimedHostedService.cs:55-198` |
| `DigestLifetimeRetentionTimedHostedService` | `DigestLifetimes:RetentionRunIntervalInMinutes` | `Application/DigestLifetimes/Services/DigestLifetimeRetentionTimedHostedService.cs:14-110` |
| `ImageUpdatesTimedHostedService` | `ImageUpdates:ProcessingIntervalInSeconds`, or woken by a rebuild | `Application/ImageUpdates/Services/ImageUpdatesTimedHostedService.cs:19-157` |
| `ImageUpdatesMappingsFileWatcher` | Logs the loads and reloads of the mappings file | `Infrastructure/ImageUpdates/Configuration/ImageUpdatesMappingsFileWatcher.cs` |
| `OnDemandScanRunnerHostedService` | `ScanOnDemand:PollIntervalSeconds`, or woken by a submit; cleanup every 10 min | `Application/ScanOnDemand/HostedServices/OnDemandScanRunnerHostedService.cs:17-26` |
| `KevTimedHostedService`, `EpssTimedHostedService`, `EuvdTimedHostedService`, `CveEnrichmentHousekeepingHostedService` | `CveEnrichment:*` | `Composition/CveEnrichment/CveEnrichmentServiceRegistrationExtensions.cs:67-98` |
| `EndOfLifeTimedHostedService` | `EndOfLife:ProcessingIntervalInSeconds` | `Application/EndOfLife/Services/EndOfLifeTimedHostedService.cs` |
| `GitHubReleaseCacheTimedHostedService` | `GitHub:CheckForUpdatesIntervalInMinutes` | `Composition/GitHub/ReleasesServiceRegistrationExtensions.cs:58` |
| `DistributedCacheConnectionProvider` | Connects at start | `Composition/DistributedCache/DistributedCacheServiceRegistrationExtensions.cs:49-50` |

The jobs report to `IJobStatusRegistry` (`Register`, `Started`, `Succeeded`, `Failed`, `Skipped`), and the home page
shows it (`Application/Shared/Jobs/JobStatusRegistry.cs`).

`Application/Alerts/Internals/SingleBucketTimedHostedService.cs` and `MultiBucketTimedHostedService.cs` are random-alert
generators (`async void` timer callbacks) that nothing registers; they are dead code.

## 10. Redis / Valkey layer

| Piece | Role | Evidence |
|-------|------|----------|
| `DistributedCacheConnectionProvider` | One `ConnectionMultiplexer` | `Infrastructure/Caching/Distributed/DistributedCacheConnectionProvider.cs` |
| `DistributedCacheExecutor.ExecuteAsync(db => ...)` | Retries connection and timeout errors with decorrelated jitter; other errors pass through. The whole delegate runs again, so a write that failed after it was applied is repeated | `Infrastructure/Caching/Distributed/DistributedCacheExecutor.cs:20-77` |
| `DistributedCachePrimitives` | Hash and timestamp helpers, a `SCAN` iterator, delete by pattern | `Infrastructure/Caching/Distributed/DistributedCachePrimitives.cs:277-368` |
| `ICacheEntityCodecFactory` | The codec by name, read from each stored entry | `Infrastructure/Caching/CacheEntityCodec/Factories/CacheEntityCodecFactory.cs` |
| Stores | History (852 lines), fixed-version history (490), scans (371), digest lifetimes (243) | `Infrastructure/History/Stores/`; `Infrastructure/ScanOnDemand/Stores/`; `Infrastructure/DigestLifetimes/Stores/` |
| Migrator | `IPersistenceMigration` (order, name, run), a runner, a history store | `Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:12-104` |

The key layout is in the map's Data stores section and in [architecture.md](architecture.md) §8. The usage example in
`Infrastructure/History/Migrations/Migrator/mini-doc.md` names types and a method that no longer exist.

## 11. Outbound integrations

| Client | Notes | Evidence |
|--------|-------|----------|
| `GitHubClient` | Releases of the dashboard and of Trivy Operator; default timeout only | `Composition/GitHub/ReleasesServiceRegistrationExtensions.cs:52-56` |
| `EndOfLifeClient` | endoflife.date v1 | `Composition/EndOfLife/EndOfLifeServiceRegistrationExtensions.cs:77-81` |
| `RegistryClient` | The OCI distribution API over HTTPS: tag digests, indexes, tag lists. Anonymous, or with the credentials of a mounted docker config; tokens are kept in memory. Redirects of the paging link to another host are refused | `Composition/ImageUpdates/ImageUpdatesServiceRegistrationExtensions.cs:106-115`; `Infrastructure/ImageUpdates/Services/RegistryClient.cs:18-22,345-402,464-495` |
| `KevClient`, `EpssClient`, `EuvdClient` | Exploited and scored vulnerabilities; one timeout per source | `Composition/CveEnrichment/CveEnrichmentServiceRegistrationExtensions.cs:73-104` |
| `CveOrgClient`, `NvdClient` | One of the two, by setting; NVD has a local fail-fast `NvdRateLimiter` | `Composition/CveDetails/CveDetailsServiceRegistrationExtensions.cs:113-153` |
| `OsvClient` | OSV.dev, for the ids that are not CVEs | `Composition/AdvisoryDetails/AdvisoryDetailsServiceRegistrationExtensions.cs:108-116` |

- **User-Agent:** every client sends `TrivyOperator.Dashboard/2.0` (`Composition/Constants.cs:5`).
- **No resilience handlers:** failures are cached as errors for `ErrorTtlInMinutes` and retried on a later tick.

## 12. Security components

| Component | Role | Evidence |
|-----------|------|----------|
| `AuthenticationServiceRegistrationExtensions` | OIDC and cookie setup, fail-closed validation, fallback authorization policy | `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:25-229` |
| `InMemoryTicketStore`, `SessionCookieEvents`, `OidcEvents` | Server-side sessions, expiry and audit; 401 instead of redirects for API calls and hubs | `Infrastructure/Authentication/InMemoryTicketStore.cs:12-22`; `SessionCookieEvents.cs:12-34`; `OidcEvents.cs:15-64` |
| `OidcPresetResolver`, `OidcClaimSettings` | Claim mapping per provider (Generic, Entra, ADFS, Keycloak) | `Infrastructure/Authentication/OidcPresetResolver.cs:32-60` |
| `ICurrentUser`, `ICurrentUserService` | The user abstraction for the authorization to come; `GET /api/auth/me` | `Application/Authentication/`; `Api/Authentication/Controllers/CurrentUserController.cs:8-18` |
| `SecurityHeadersMiddleware`, `SameOriginRequestMiddleware`, `PublicAddress` | Web hardening; the app's own origin and path base | `Infrastructure/WebSecurity/SecurityHeadersMiddleware.cs:9-27`; `SameOriginRequestMiddleware.cs:8-101` |
| `ScanRequestValidator`, `ScanPodSpecBuilder` | Scan input validation, scan pod isolation | `Application/ScanOnDemand/Services/ScanRequestValidator.cs:45-88`; `Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs:8-136` |

## 13. Extension points (observed touchpoints, not a mandated procedure)

Inferred from how the existing features are wired; please verify against a real change.

**A new Trivy report kind:**

1. CR schema and `*Crd` under `Infrastructure/Trivy/Schema/`, and a case in `TrivyReportCrdFactory`.
2. Domain entity (and slim) under `Domain/Trivy/Entities`, implementing `ITrivyReport<TSelf, TId>` and the matching
   marker interfaces.
3. Mapper under `Infrastructure/Trivy/Mappers/ToDomain`; cache entry builder (and persistence models).
4. Cases in the switches of `TrivyReportServiceRegistrationExtensions` (§3), plus the call in
   `AddTrivyReportRelatedServices`; the watcher-state processors in `WatcherStateServiceRegistrationExtensions`.
5. Query service, DTOs, and mappers under `Application/Trivy/Queries/Trivy`; controller and JSON context under
   `Api/Trivy`; the context registered in `ApiServiceRegistrationExtensions.ConfigureJson`.
6. `EnabledTrivyReports:<Kind>` in `appsettings.json` and the Helm chart; the `*CrSubpath` for the file repository.
7. RBAC is already `aquasecurity.github.io/*`.
8. Frontend: regenerate the client, add a page, add a menu entry with its `reportId`.

**A new endpoint:** controller action with `Name =` and `[ProducesResponseType]`; a DTO in
`Application/<Feature>/Queries/Models`; by convention, the type in the area's `JsonSerializerContext` (nothing fails
without it, see §7); then `npm run update-endpoints:local && npm run prebuild` ([development.md](development.md)).

**A new background job:** a hosted service registered in the feature's composition; `IJobStatusRegistry.Register` with a
`JobDefinition`; options under `Application/<Feature>/Options` bound in the composition.

**A new setting:** an options property with its default, a key in `appsettings.json`, and a Helm value with its
environment variable. Keep the code and the shipped defaults equal; [configuration.md](configuration.md) §3 lists where
they differ today.

## 14. Backend debt pointers

All of these are in the map's Risks section:

- mapping outside the publisher's error handling (risk 6);
- the unlimited history retry, and Redis as a hard dependency (risk 7);
- namespaces missing from the history (risk 8);
- `SCAN` per event and per digest (risk 9);
- one shared key for reports without a digest (risk 10);
- the ambient context in stores (risk 12);
- the readiness stub (risk 13);
- no test project (risk 14);
- dead code, the unused Polly package, and the large registration file (risk 18).

Not in the map: 18 async actions without a cancellation token (§7).
