# Backend tests plan

Status: all slices (0 to 7) are done, slice 7 waiting for review. Open: the findings of section 8.

Paths are relative to `src/backend/TrivyOperator.Dashboard.<project>`: `Domain/History` means `TrivyOperator.Dashboard.Domain/History`. `...` shortens a long path; class names are unique, so a search finds them.

The backend has 983 C# files and about 54,800 lines. This plan covers the classes that hold rules, not all of them.

## 1. Stack

| Need | Recommendation | Why | Not chosen |
|---|---|---|---|
| Test framework | **xUnit v3** | current version of the most common choice; supported by `dotnet test` on .NET 10 | NUnit, MSTest: would work too, no advantage here |
| Fakes | **NSubstitute** for small interfaces, hand-written in-memory fakes for the stores | a store fake with real behaviour is reused by many tests | Moq: would work too |
| Asserts | **xUnit's own** | no extra package | FluentAssertions 8+: paid licence for commercial use |
| Time | **`TimeProvider`** + `FakeTimeProvider` (`Microsoft.Extensions.TimeProvider.Testing`) | timed jobs without real waiting | own clock interface |
| HTTP | a stub `HttpMessageHandler` | enough for all our clients | WireMock: a server we do not need |
| Redis stores | **a real Redis or Valkey** | conditional transactions, scans and hash commands are the logic under test; a fake would test only itself | mocks of `IDatabase` |
| Whole app | the services put together as in `Program.cs`, not started | needs no cluster, Redis or network | `WebApplicationFactory`: `Program.cs` checks Redis and runs migrations at start |

## 2. Setup (slice 0)

1. Three projects under `src/backend`, added to the solution: `TrivyOperator.Dashboard.Domain.Tests`, `...Application.Tests`, `...Infrastructure.Tests`. A fourth one, `...Composition.Tests`, was added in slice 7 for the few Api and Composition tests.
2. `global.json`: set the test runner to Microsoft.Testing.Platform, as xUnit v3 needs for `dotnet test` on the .NET 10 SDK.
3. `InternalsVisibleTo` in the tested projects. Some classes with real rules are `internal` (`ScanPodSpecBuilder`, `RepositoryMappingPattern`, `CacheExpiration`).
4. Shared builders for the domain objects, so a test shows only the values it is about. They are in a small library, `TrivyOperator.Dashboard.Testing` (`TestReports`), because all three test projects use them.
5. CI: the job `test-backend` in `tests.yml` runs `dotnet test`, started by hand. The image build (`docker-publish.yml`) does not run the tests. The image itself is not affected: the Dockerfile copies `src/backend` but publishes only the Composition project.

Done locally: the first 18 cases, about digests and their stand-in ids (8.3). **Not verified yet:** the CI job, which runs only when the workflow is started by hand.

**Two traps on the development machine:**

- The installed .NET is arm64. The `x64` build output does not load in it (tried: "could not load file or assembly"), the `Any CPU` one does. Run the tests as **Any CPU**.
- Docker is not installed, so Testcontainers cannot run; the tests ran here against Valkey 7.2.12 (the version line of the deployment files) in WSL. The Redis tests take a connection string from an environment variable and are **skipped** when it is missing; CI provides a service container. They must never use the development server, and refuse a database with data they did not write: the keys are fixed (`vr:digests`, `fv:*`, `persistence:migrations`...), so a test would overwrite real data.

### Time

The code calls `DateTime.UtcNow` / `DateTimeOffset.UtcNow` on 70 lines in 43 files, and `Timestamp.Now()` on 35. Do not replace them all. Inject `TimeProvider` only in the class whose tests are being written; most domain classes already receive the moment as a parameter. Each such change is production code, so it is reviewed together with its slice.

### Conventions

- `XTests` in the same folder structure as `X`; method names say the rule: `Older_report_never_undoes_a_fix`.
- Test through public members; use `InternalsVisibleTo` for internal classes, not for private methods.
- No real waiting, no network, no order between tests.
- Test data uses made-up names only: the repository is public.
- Kubernetes reports as small JSON files, cut down from the real shape and anonymized.

## 3. How to read the tables

- **Priority**: P0 = a mistake loses user data, shows wrong security data, opens a security hole, or stops the whole app. P1 = logic with real rules, a wrong result is visible on one page. P2 = useful, but costlier to set up or less harmful when wrong.
- **Cases**: estimated number of test cases.
- **Effort**: S = plain calls, no setup. M = fakes, JSON files or a fake clock. L = many collaborators, background work or a real Redis, or the class must be changed a little first.

| Priority | Cases | Share |
|---|---|---|
| P0 | ~359 | 33% |
| P1 | ~549 | 50% |
| P2 | ~181 | 17% |
| **Total** | **~1089** | |

If Claude writes them, the writing itself is about 8 minutes for P0 and 24 minutes for everything (assuming ~180 tokens per case), plus test runs, fixes and the small changes to the code, which cannot be estimated before slice 0. Your review will take longer than the writing, so the slices below are sized for review.

## 4. P0

### 4.1 Plain rules (done)

252 cases, more than estimated because each input line of a table counts as one. Differences from the plan:

- `NamespacePolicy` has no "changes" to test: it is fixed at startup, and the tests check that.
- `ScanRequestValidator` checks the image, the registry and the report types. It has no platform; the limits are in `OnDemandScanService` (4.2 or later).
- `ScanPodSpecBuilder` handles no secret values, only the name of the pull secret, so there is nothing to leak into the arguments.
- `SnapshotTimeline` with two snapshots at the same moment has no test yet, see 8.10.

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `Snapshot` (`ProcessDeltas`) | `Domain/History/VulnerabilityReportsHistory` | added and dropped; no previous snapshot; a severity change counts on both sides; order of the lists | 10 | S |
| `SnapshotTimeline` | `Domain/History/...` | new, moved and unchanged snapshot; old and new neighbours; two at the same moment | 9 | S |
| `VulnerabilityReportsHistoryRetentionService`, `RetentionPolicy` | `Domain/History/...` | each rule alone and combined; the "keep last" floor always wins; stale digest; **deletes nothing else** | 14 | M |
| `VulnerabilityHashExtensions` | `Domain/History/...` | order does not matter; fixed expected values, because the hashes are stored | 6 | S |
| `FixedVersionRecorder`, `FixedVersionTimeline` | `Domain/History/FixedVersionHistory` | baseline, change, touch, nothing; an older report never undoes a fix; "fix since" | 12 | S |
| `DigestLifetime`, `TagSighting` | `Domain/DigestLifetimes` | merging keeps the earliest first and latest last date; tags are not lost | 8 | S |
| `ImageReference` | `Domain/Trivy/ValueObjects/Shared` | Docker Hub short names, ports, tag with digest, invalid input | 20 | S |
| `RegistryPatternList` | `Domain/Trivy/ValueObjects/Shared` | allow and deny; a wildcard matches subdomains only, never `evil-example.com`; ports | 10 | S |
| `Severity`, `SeverityCounters` | `Domain/Trivy/ValueObjects/Shared` | order (see 8.6), invalid value, counting, missing counters | 10 | S |
| `NamespacePolicy`, `NamespacePolicyProvider` | `Application/Kubernetes/Namespaces` | a namespace outside the policy is never visible; empty configuration; changes | 12 | M |
| `ScanRequestValidator` | `Application/ScanOnDemand/Services` | invalid image, denied registry, platform, limits | 10 | S |
| `ScanPodSpecBuilder` | `Infrastructure/ScanOnDemand/Kubernetes` | **the scanned image is never a container that runs**; the template cannot override it; secrets are not in arguments | 10 | S |
| `PublicAddress`, `AllowedOriginsPolicy` | `Infrastructure/WebSecurity` | default ports, path base, wildcard, invalid value | 10 | S |
| `WatchFailureClassifier`, `WatchRetryPolicy` | `Infrastructure/Kubernetes/EventPipeline/...` | 401, 403, 404, 410, timeout, broken connection; delay stays within its limits | 12 | S |

### 4.2 With fakes (done)

212 cases (each input line of a table counts as one). Notes:

- **Changed in the app:** `VulnerabilityReportsHistoryRefresher` and `DockerConfigFolderCredentialProvider` get the clock as a `TimeProvider`, so their waits (retry, reload after 60 s) are tested without waiting. Registered as `TimeProvider.System`.
- The CVE-changes counter: tested up to the published event. The counter itself on `/metrics` still has to be seen in the running app.
- `ResourceStoreUpdater` has no "reconcile after a list": a new list after a lost version is preceded by a flush. The tests check the flush.
- `InMemoryVulnerabilityReportsHistoryStore` (in `Testing`) copies the write rules of the real store. Slice 3 must check that the real one behaves the same.
- The report JSON is written in the tests, with the shape of a real report and made-up values. No recorded report was used.

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `VulnerabilityReportsHistoryRefresher` | `Application/History/VulnerabilityReportsHistory/...` | same report twice writes nothing; a report without a digest is not kept (see 8.3); older report; new snapshot in the middle; unreadable neighbour; conflict and retry; the CVE-changes counter (fixed but never run, see `to-be-tested.md`) | 16 | L |
| `EventDispatcher` | `Application/Shared/EventPipeline` | order of the stages; a processor that throws or fails to start does not stop the others | 8 | M |
| `ResourceStoreUpdater` | `Application/Kubernetes/EventPipeline` | flush of one namespace leaves the others; an error keeps the data; reconcile after a list | 9 | M |
| `KubernetesWatchSession` | `Infrastructure/Kubernetes/EventPipeline/...` | list then watch; bookmark; 410 lists again; an incomplete list; cancel; a malformed object | 14 | L |
| `KubernetesEventPublisher`, `CustomResourceJson` | `Infrastructure/Kubernetes` | one malformed object does not lose the others | 10 | M |
| `InMemoryTrivyReportCache`, `InMemoryImageReportCache`, `ReportImageOccurrence` | `Infrastructure/Caching/InMemory/TrivyReports`, `Domain/Trivy/ValueObjects/Shared` | the same digest in several namespaces; removing the last one; newest report wins; images without a digest stay apart (see 8.3) | 14 | M |
| `VulnerabilityMappingExtensions`, `TrivySharedMappingExtensions` | `Infrastructure/Trivy/Mappers/ToDomain/Extensions` | real report JSON; fields the CRD marks optional left out; scores; dates in UTC | 14 | M |
| `SameOriginRequestMiddleware`, `SecurityHeadersMiddleware` | `Infrastructure/WebSecurity` | other origin blocked on writes and hubs; no `Origin` header; behind a proxy; headers present | 13 | M |
| `InMemoryTicketStore` | `Infrastructure/Authentication` | idle and absolute expiry; renewing never passes the absolute limit; unknown key means signed out | 9 | M |
| `RegistryClient` | `Infrastructure/ImageUpdates/Services` | **credentials go only to an https realm; a next page on another host is refused**; paging; 401, 404, 429; no secret in errors | 18 | M |
| `DockerConfigFolderCredentialProvider` | `Infrastructure/ImageUpdates/Credentials` | the most specific entry wins; no credentials for another host; a broken file keeps the previous ones; file changed or removed | 16 | M |
| `PersistenceMigrationRunner` | `Infrastructure/History/Migrations/Migrator` | order; each one runs once; a failure is not recorded as done | 6 | M |

### 4.3 With a real Redis (done)

63 cases (each input line of a table counts as one). Notes:

- **No app code changed.** CI got a Valkey service (`tests.yml`); how to run the tests locally is in `DEV_NOTES.md`.
- The input of the history migration is written as the code of the tag `v1.9.0` wrote it (keys, JSON, compression), not copied from a real 1.9 database. A try with a copy of a real one is still worth it before the release.
- Both migrations are stopped before each of their Redis commands in turn and run again; the end result is always the same.
- The in-memory store of slice 2 is compared with the real one. One difference was found and fixed in the fake: a newer report with the same vulnerabilities gives `Unchanged`, not `Updated` (no code uses that result).
- The lifetime store has no expiry of its own: it only deletes the digests it is given. The retention that chooses them is not tested here.
- Two processes writing the same history snapshot or fixed version at the same moment are not tested: those writes are not protected against each other, only the lifetimes are. Fine with one replica.

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `VulnerabilityReportsHistoryV2Migration` | `Infrastructure/History/Migrations` | history as written by 1.9 brought to 2.0; interrupted and started again (it deletes the old layout at the end); unreadable entries; empty database | 14 | L |
| `DigestLifetimeV1Migration` | `Infrastructure/DigestLifetimes/Migrations` | same, smaller | 5 | M |
| `DistributedCacheVulnerabilityReportsHistoryStore` | `Infrastructure/History/Stores` | write and read back; two writers at once; delete; indexes stay in step with the data; batches | 20 | L |
| `DistributedCacheFixedVersionHistoryStore` | `Infrastructure/History/Stores` | write and read back; two writers; housekeeping | 12 | L |
| `DistributedCacheDigestLifetimeStore` | `Infrastructure/DigestLifetimes/Stores` | merge on write; two writers; expiry | 8 | M |

## 5. P1

### 5.1 Domain (done)

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `TagTimelineBuilder` | `Domain/DigestLifetimes/Services` | tag moved; several digests running; index and manifest digests; waiting for a rescan; registry ahead | 16 | S |
| `TagVersion`, `NewerTagSelector` | `Domain/ImageUpdates` | versions and suffixes (`-alpine`), pre-releases, dates as tags, very large numbers; only the same shape is compared | 22 | S |
| `Purl`, `PurlDetail` | `Domain/Trivy/ValueObjects` | namespace, qualifiers, encoding, invalid input | 12 | S |
| `PackageKey`, `VulnerabilityScoreExtensions`, `VulnerabilitySlimExtensions` | `Domain/Trivy/ValueObjects/Vulnerabilities` | equality, highest score, missing details | 10 | S |
| `VulnerabilityReport` (`MergeFrom`) and the other reports that merge | `Domain/Trivy/Entities` | newer wins; same moment (see 8.4) | 8 | S |
| `OnDemandScan` | `Domain/ScanOnDemand/Entities` | allowed and refused state changes | 10 | S |
| `EolCycleMatcher`, `EolLifecycle`, `EolSubject` | `Domain/EndOfLife` | the longest matching cycle; date or yes/no; unknown | 14 | S |
| `CveId`, `Timestamp`, `ResourceUrl` | `Domain/Shared/ValueObjects` | parsing, order, UTC, invalid input | 12 | S |
| `VulnerabilityReportsHistoryMapperExtensions` | `Domain/History/.../Mappers` | report to snapshot | 5 | S |

Done: 176 cases; more than planned, because each row of a table counts as one. Notes:

- `ReportMergeTests` covers the merge of all 20 report types (slim forms included) and compares whole reports, so a new field that a merge forgets is found, if the test gives it a different value in each report.
- Not covered on purpose, because of an open finding: which of two scans of the same moment wins (8.4).

### 5.2 Application (done)

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `HomeScope`, `HomeImageRelations`, `HomeNames` | `Application/Home` | namespace filter; an image shared by namespaces is counted once | 12 | S |
| `ActiveVulnerabilityTableBuilder` | `Application/Home/Services` | what counts as one row; distinct images and CVEs | 14 | M |
| `HomeService` | `Application/Home/Queries/Services` | each widget on **one shared data set with totals worked out by hand**; filters; empty cluster | 40 | L |
| `HomeSearchService` | `Application/Home/Queries/Services` | CVE, package with version, image, check id (`KSV014` = `AVD-KSV-0014`); limits; no result | 24 | L |
| `HomeTimelineService` | `Application/Home/Queries/Services` | limits of the window; first snapshot is not a change; grouping | 14 | L |
| `VulnerabilityReportsHistoryService`, `VulnerabilityReportsHistoryMappings`, `HistoryQuerySupport` | `Application/History/Queries/History` | window, deltas, severities left out | 12 | M |
| `FixedVersionHistoryCollector` | `Application/History/FixedVersionHistory/...` | the same package in several reports; metric only on a real change | 8 | M |
| `ImageUpdateResolver` | `Application/ImageUpdates/Services` | tag moved, newer tag, both, excluded, unknown | 14 | S |
| `RepositoryMappingPattern`, `RegistryEndpointResolver` | `Application/ImageUpdates/Services` | mirrors, wildcards, the most specific rule, invalid rule | 16 | S |
| `ImageUpdatesTimedHostedService` | `Application/ImageUpdates/Services` | request budget; a failing host is left alone; results expire; removed images | 16 | L |
| `OnDemandScanService` | `Application/ScanOnDemand/Services` | the same image twice, queue full, cancel, delete | 8 | M |
| `OnDemandScanRunnerHostedService` | `Application/ScanOnDemand/HostedServices` | success, timeout, cancel, pod gone, **restart in the middle of a scan**, clean-up | 14 | L |
| `TrivyReportFilter`, `TrivyQuerySupport` | `Application/Trivy/Queries/Trivy/Shared` | namespaces, severities, excluded severity is not zero | 10 | S |
| `VulnerabilityReportMappings`, `ExposedSecretReportMappings`, `CycloneDxBomMappings`, `SpdxBomMappings` | `Application/Trivy/Queries/Trivy/Mappers` | severity filter and counters; valid CycloneDX and SPDX output | 18 | M |
| `LicenseLabels`, `DeterministicId` | `Application/Shared/Queries` | known licences; the same input gives the same id | 10 | S |
| `DigestLifetimeCollector`, `DigestLifetimeRegistryProcessor` | `Application/DigestLifetimes` | invalid digest skipped; first and last seen | 8 | M |
| `CveInfoCacheExtensions` | `Application/CveEnrichment/Services` | one source updates only its part | 6 | S |
| `VulnerabilityOverviewService` | `Application/VulnerabilityOverview/Queries/Services` | sources merged; one missing; unknown CVE | 10 | M |
| `ImageOverviewService`, `ImageOverviewMappings` | `Application/ImageOverview/Queries` | layers, base image, counts for each box | 12 | M |

Done: 320 cases; more than planned, because each row of a table counts as one. Notes:

- **No app code changed.** The two hosted services did not need `TimeProvider`: the tests drive them one run at a time and use stored moments in the past.
- The home services share one small made-up cluster, `Home/TestCluster`. Its content is in a table at the top of the file, and the totals in the tests are worked out by hand from it.
- The home services read the clock themselves, so a run that crosses midnight UTC could fail once. Accepted: the tests take about a second.

### 5.3 Infrastructure (done)

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `OidcPresetResolver`, `AuthenticationRequestClassifier`, `OidcEvents`, `SessionCookieEvents` | `Infrastructure/Authentication` | each preset; an API call gets 401, a page gets a redirect; sign-in errors | 16 | M |
| `HttpContextCurrentUser`, `AuthenticatedUserDescriber` | `Infrastructure/Authentication` | which claim gives the name; nothing present | 6 | S |
| `KubernetesWatcherRegistry`, `NamespacedWatcherRegistry` | `Infrastructure/Kubernetes/EventPipeline/...` | namespace added and removed; start twice; stop | 14 | M |
| `WatcherStateEventProcessor`, `WatcherStateAlertRefresh` | `Infrastructure/Kubernetes/WatcherStates` | state after each event; the alert appears and goes away | 10 | M |
| `CustomResourcePageReader` | `Infrastructure/Kubernetes/CustomResources` | several pages; expired continue token | 6 | M |
| `InMemoryEntityCache`, `InMemoryDetailRepository`, `CacheExpiration` | `Infrastructure/Caching` | references counted; unused details removed; expiry | 18 | M |
| The four `*CacheEntityCodec` classes | `Infrastructure/Caching/CacheEntityCodec` | write and read back; damaged data | 8 | S |
| `SbomMappingExtensions` | `Infrastructure/Trivy/Mappers/ToDomain/Extensions` | root, dependencies, layers, licences, cycles | 14 | M |
| `ExposedSecretMappingExtensions`, `SecurityAssessmentMappingExtensions`, `ClusterComplianceMappingExtensions` | `Infrastructure/Trivy/Mappers/ToDomain/Extensions` | real report JSON; missing fields | 10 | M |
| The six `*PersistenceMapper` classes | `Infrastructure/Trivy/Mappers/ToPersistence` | there and back loses nothing | 8 | S |
| `NvdMapper`, `OsvMapper`, `CveOrgMapper`, `EpssMapper`, `EuvdMapper`, `KevMapper`, `EndOfLifeProductMapper`, `CvssSeverities` | `Infrastructure/...` | a real answer from each source, shortened; missing parts; CVSS limits | 18 | S |
| `WwwAuthenticateChallenge`, `RegistryTokenCache` | `Infrastructure/ImageUpdates/Services` | quoted values, several scopes; expiry | 12 | S |
| `DateTimeJsonConverter`, `DateTimeNullableJsonConverter` | `Infrastructure/Shared/JsonConverters` | write and read back; null; invalid value (see 8.2) | 6 | S |
| `ScanPodTemplateProvider`, `ScanPodClient`, `ScanReportReader` | `Infrastructure/ScanOnDemand/Kubernetes` | invalid template; pod status to scan status; cut or invalid result | 14 | M |
| `DistributedCacheOnDemandScanStore` | `Infrastructure/ScanOnDemand/Stores` | with a real Redis: queue order, two instances, expiry | 14 | L |

Done: 265 cases; more than planned, because each row of a table counts as one. Notes:

- **One small app change:** `CacheExpiration` (internal) gets a `TimeProvider`; its two callers pass `TimeProvider.System`, so the app behaves as before. See point 3 of section 10.
- The scan pod classes use the real Kubernetes client with a made-up API server behind it (`ScanOnDemand/FakeApiServer`), so the addresses and the JSON are checked too.
- The answers of the enrichment sources are written by hand in the shape of the real ones, shortened. They are not recorded answers.
- `DistributedCacheOnDemandScanStore` has no queue, so there is no queue order to test. Its tests need Redis, like those of 4.3.
- Not covered: in `InMemoryDetailRepository`, the refresh of the "touched" moment of an unchanged detail (it needs a wait of at least one second).
- Not covered on purpose, because of an open finding: a repeated `bom-ref` (8.33).

## 6. P2 (done)

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `NvdClient`, `OsvClient`, `CveOrgClient`, `EpssClient`, `EuvdClient`, `KevClient`, `EndOfLifeClient`, `GitHubClient` | `Infrastructure/...` | address called; not found; limit reached; invalid answer | 24 | M |
| `NvdRateLimiter`, `KubernetesWatchSessionThrottle` | `Infrastructure/...` | limit with and without a key; cancel while waiting | 8 | M |
| `CveCatalogTimedHostedService`, `EpssTimedHostedService`, `EndOfLifeTimedHostedService`, `GitHubReleaseCacheTimedHostedService` | `Application/...` | a failed run keeps the old data and tries again; next run time. Need `TimeProvider` | 18 | L |
| `VulnerabilityReportsHistoryRetentionTimedHostedService`, `DigestLifetimeRetentionTimedHostedService`, `FixedVersionHistoryHousekeepingHostedService`, `DetailsHousekeepingHostedService`, `CveEnrichmentHousekeepingHostedService` | `Application/...` | **no clean-up before the reports are loaded**; otherwise the rule is already tested in the domain. Need `TimeProvider` | 18 | L |
| `DetailsCollector`, `PurlDetailsCollector`, `SecurityAssessmentDetailsCollector`, `VulnerabilityDetailsCollector`, `HydratingResourceProvider` | `Application/...` | details stored once and put back complete | 12 | M |
| `TagTimelineReader`, `ActiveVulnerabilityTableCache`, `JobStatusRegistry` | `Application/...` | expiry; one build at a time; state of the jobs | 12 | M |
| The report `*CacheEntryBuilder` classes | `Infrastructure/Trivy/CacheEntryBuilders` | slim entry plus details gives back the report | 8 | S |
| `DistributedCacheExecutor`, `BackgroundQueue` | `Infrastructure/...` | which errors are tried again; full queue; cancel | 11 | M |
| `PrecompressedStaticFilesMiddleware` | `Infrastructure/StaticFiles` | brotli, gzip or none; content type; no path outside the folder | 8 | M |
| `FileTrivyReportService` | `Infrastructure/FileRepository/Services` | file changed, removed, invalid; in a temporary folder | 10 | M |
| `HomeController`, `ScanOnDemandController` | `Api` | filter values, invalid input, status codes | 14 | M |
| `WatchersLivenessHealthCheck`, `WatcherStateCacheTimedHostedService` | `Api`, `Infrastructure` | healthy, stuck and failing watcher | 10 | M |
| The `*CompositionResolver` classes, `TrivyDashboardConfigurationReader` | `Composition` | one table: configuration in, features on or off out | 24 | S |
| Start of the whole app | `Composition` | every service can be created, in 4 modes: default, file repository, several contexts, history off | 4 | L |

Done: 221 cases; more than planned, because each row of a table counts as one. Notes:

- **App change:** five clean-up jobs get a `TimeProvider` (`VulnerabilityReportsHistoryRetentionTimedHostedService`, `DigestLifetimeRetentionTimedHostedService`, `FixedVersionHistoryHousekeepingHostedService`, `DetailsHousekeepingHostedService`, `CveEnrichmentHousekeepingHostedService`), registered as `TimeProvider.System`, so the app behaves as before. See point 3 of section 10.
- The start of the app is tested in 8 settings instead of 4: also without the cluster vulnerability reports, scan on demand on, a fixed namespace list, and authentication on. Every service of ours, every controller and every health check is created; nothing is started, so what a job does at its start is not covered. **It found 35** (fixed).
- The settings tests read the shipped `appsettings.json`. `TrivyDashboardConfigurationReader.CreateConfiguration` is not covered: it reads the environment variables and the settings of the developer.
- The web clients get made-up answers, not recorded ones.
- "No clean-up before the reports are loaded" was true only for the history retention; since the fix of 36 also for the digest lifetimes and the fixed version history. The fixes of 35 and 36 added 8 cases, not counted here.

## 7. Not worth it (low priority)

| What | Why |
|---|---|
| DTOs, options, enums, records without rules | nothing to break; the compiler checks them |
| `*JsonContext` classes and the Trivy `Schema` classes (`*Cr`, `*Crd`) | generated code or plain shape; the mapper tests read real JSON through them |
| The `*Null*` services and stores (about 30) | they do nothing, on purpose |
| Thin controllers (all except the two in P2) | one call to a service |
| Mapper classes that only call an extension method | the extension is what gets tested |
| Registration extensions in `Composition` (one has 1,426 lines) | a test would repeat the list. The start test in P2 finds a missing service |
| Metrics classes and gauges | names and counters; the few rules are tested where the counter is raised |
| Hubs, hub publishers, refresh triggers, wake-up signals | pass a message on |
| `KubernetesClientFactory`, the `*ResourceService` classes | thin layer over the Kubernetes client; only a real cluster would prove something |
| `DistributedCacheConnectionProvider`, `DistributedCacheStartupChecks`, `ScanOnDemandStartupChecks` | depend on a real server or cluster; a mistake shows at the first start |
| `AppVersionsService`, `BackendSettingsService`, `StaticNamespaceService`, `AnonymousCurrentUser`, `GitHubReleaseMapper` | simple copying of values |
| `WatchersReadinessHealthCheck` | always healthy, by design (see 8.5) |
| Simple JSON converters, except the two date ones | one line each, used by the mapper tests |
| Speed and memory | worth measuring because of the memory budget, but with a benchmark or a real cluster, not with unit tests |

## 8. Found while reading the code

Decide on the open ones before their tests are written, so the tests do not record a bug as expected behaviour. Points 1, 2, 3 and 5 are closed after review.

1. **Closed, not a problem: a report with a null list.** The mapper does throw on `"vulnerabilities": null`, but such a report cannot exist: the CRDs mark `vulnerabilities`, `secrets` and `checks` as required and not nullable, and the operator always builds a list for the vulnerabilities and secrets, empty if there is nothing. Tests follow the CRDs: only optional fields may be missing.
2. **Closed, no effect today: `DateTimeJsonConverter` trusts its input.** It writes the letter `Z` without converting to UTC, so a local time would come out shifted. No DTO was found that carries one: they come from `Timestamp`, which always holds UTC, or from `HomeController.ToSince`, which converts to UTC. Optional safety: `value.ToUniversalTime().ToString(Format, CultureInfo.InvariantCulture)`; note that this shifts a value of unspecified kind.
3. **Fixed: reports without a digest shared one id.** `artifact.digest` is optional in the CRDs of vulnerability, exposed secret and SBOM reports, and the operator leaves it out when the image has no repository digest and is not referenced by digest (likely for an image loaded straight onto a node). All such images had the id `n/a` and would have been merged into one entry. Now `Digest.StandInFor` gives each one an id made from registry, repository and tag (`no-digest:<hash>`). A stand-in is not a valid digest, so digest lifetimes, image updates and history leave it out. Known limit: two builds of the same tag still share an id. Completed in slice 1: `ImageReference` now refuses a stand-in given as a digest (`nginx@no-digest:<hash>`); before, a scan request with one was accepted and would have scanned `docker.io/library/nginx`, without tag or digest, which means `latest`.
4. **Fixed with 41: two reports with the same digest and the same moment.** The cache took the header and counters from the new one, but kept the details of the old one. It was not harmless: it is what lost the root of an SBOM.
5. **Closed, by design: `WatchersReadinessHealthCheck` always returns healthy.** Until the reports are loaded, the pages show empty lists. The TODO in the class can go.
6. **Closed, by design: `Severity` has two opposite orders.** `CompareTo` puts Critical first, for sorting, while `>` says Critical is greater. No code was found that mixes them up; a comment in the class says it.
7. **Fixed:** the commented-out block (`ComputeVulnerabilitiesHash`) in `DistributedCacheVulnerabilityReportsHistoryStore` is deleted.
8. **Fixed: `new Digest()` and `new Digest(null)` were not equal.** A missing digest keeps no text now, so all its forms are equal, `default` too.
9. **Fixed, security: some registry deny patterns never matched, without a warning.** It concerned `RegistryDenyList` of the scans on demand and of the image updates. Now:
   - all addresses of Docker Hub (`index.docker.io`, `registry-1.docker.io`, `registry.hub.docker.com`, also with `:443`) are read as `docker.io`, in the images, the patterns, the mappings and the credentials; `*.docker.io` stands for Docker Hub too.
   - a wildcard with a port (`*.example.com:5000`) works.
   - an invalid pattern (a scheme, a path, `*` alone) is refused. For the image updates it stops the start, and if the list changes later, every run fails until it is corrected. For the scans on demand it turns the feature off, with the reason, as every failed check there does (this line in `ScanOnDemandStartupChecks` has no test; the refusal of the images has).
10. **Closed, accepted: two snapshots of one digest at the same moment.** `SnapshotTimeline` treats the other one neither as previous nor as next, so both get their deltas against the one before them. It needs two reports of the same digest with different CVEs and the same timestamp; none in a real cluster (205 vulnerability reports).
11. **Fixed: one report that cannot be mapped blocked its whole type.** The watcher listed everything again, forever. Now `KubernetesEventPublisher` publishes such an object as `Skipped`, like a malformed one, with a warning in the log. Known limit, the same as for malformed objects: if the last change of a report cannot be mapped, its previous version stays, also after a deletion, until the next full list.
12. **Fixed, security, small: a sign-out could be undone.** `InMemoryTicketStore.RenewAsync` now renews only a session that still exists. Tested with the real cookie handler too: signing in again with the cookie of a session that is gone still works.
13. **Fixed: a refused next page of tags looked like a complete list.** The list is now `Truncated`, so the image shows **Incomplete** when nothing newer was found, and the message names this reason too.
14. **Fixed: the history could miss a namespace.** An older report of a known snapshot, from another namespace, now adds its namespace; nothing else of the snapshot changes.
15. **Fixed: one unreadable 1.9 history entry stopped the app from starting.** Such an entry is now left out, with an error in the log, and its key is kept; the kept keys are listed in the set `vr:migration:unreadable`, so they also survive an interrupted migration. If the same snapshot can be read in another namespace, that copy is used. Not tried on real 1.9 data.
16. **Fixed: a snapshot deleted while it was updated stayed broken.** The update is now one transaction that needs the snapshot to be still there; otherwise the whole snapshot is written again. An entry without `firstSeenAt`, left by an earlier version, is written again completely by the next report of the same CVEs. One that never gets such a report stays in Redis, unused.
17. **Fixed: a fixed version change could be stored twice.** A change equal to the last stored one is not added again. Doubles that are already stored stay.
18. **Fixed: exposed secrets and SBOM could show an old tag.** After a rollout to another tag of the same digest, the report that arrives last now gives the tag, as `VulnerabilityReport` already did.
19. **Fixed: a date could be offered as a newer major version.** A tag with one number is compared only with its own kind: dates (`yyyyMMdd`) with dates, other numbers with other numbers. Tags with more numbers are compared as before (`3.1` with `20250108.1`).
20. **Fixed: an index rebuilt for another platform could be listed before the old one.** Builds with the same first moment are now in the order the registry had them. `FirstSeenAt` itself is unchanged: both still have the first cluster moment of the manifest they share.
21. **Fixed: `a/**` won over `a/*` in the repository mappings.** With the same number of literal segments, a source without `**` now comes first.
22. **Fixed: the image overview could show the tag of another namespace.** Name, tag and registry now come from the newest workload in the namespace filter. The exposed secrets widget of the home page and the SPDX export took the first workload too, and are fixed the same way. `ActiveVulnerabilityTableBuilder` now takes the newest workload, but of the whole cluster: its table is shared by all the filters, so with a namespace filter the home widgets that use it can still show the tag of another namespace.
23. **Fixed: two matches of one secret rule in the same file had the same id.** From the second match on, the `Id` also has its number. The `MatchKey` stays the same on purpose: the comparison page counts the rows that share it. The matched text could not be used, because it is masked.
24. **Fixed: details of the SBOM exports.** A CycloneDX licence has the id, or the name when there is no id; a component without a package URL has no `purl`; the SPDX file says that it `DESCRIBES` the image. The files of a real cluster (377 images) were then checked against the official schemas: every SPDX file is valid, 195 of the CycloneDX ones were not, see 40 to 42. After those fixes all are valid (376 images; CycloneDX as XML on 63 of them).
25. **Fixed: the first moment of a digest was not moved back.** `DigestLifetimeCollector` keeps the first and the last moment it wrote, and skips only the reports between them.
26. **Fixed with 9: a registry mapping to `index.docker.io/prefix` was not read as Docker Hub.**
27. **Fixed: a package or license search did not say that cluster-scoped images are left out.** With SBOM reports, the images of the cluster-scoped reports (nodes) are not searched, because they have no digest; the search of a vulnerability does find them. The note of the result and the wiki now say it. To search them too would be a new feature.
28. **Fixed: a compliance result without its control stopped all compliance reports.** The control is now made from the result itself (id, name, severity; no description or checks), and if the specification has the same id twice, the first one is used.
29. **Fixed: an empty pod template file stopped the app at startup.** It is now an invalid template, which turns the scans on demand off with the reason.
30. **Fixed: a busy API server made a scan fail.** 401, 408 and 429 are now tried again at the next step, as the errors of the server, until the scan is older than `ScanTimeoutSeconds` (900). So a token that stays wrong fails the scan only then.
31. **Fixed: a missing published or modified date became 0001-01-01.** It is now missing in the API too. The stored form and the stored hashes did not change, and old data is read the same way.
32. **Fixed: a damaged scan result gave an error instead of "not found".** A cut body is now caught, for each codec.
33. **Closed, accepted: two components with the same `bom-ref` get the same id.** CycloneDX does not allow it, so only a wrong SBOM has it; none in a real cluster (609 SBOM reports). Reproduced in a test.
34. **Fixed: dates in the API followed the culture of the server.** Both converters write with `InvariantCulture`.
35. **Fixed: with several contexts, the liveness check could not be created.** With `Kubernetes:UseDefaultContext=false` the watcher states were not registered, but `WatchersLivenessHealthCheck` needs them, so `/healthz/live`, the liveness probe of the Helm chart and of the static manifest, would fail and Kubernetes would restart the pod again and again (the restart was not tried in a cluster). Now the states and their options are registered in every mode; without watchers they are empty and the check answers healthy. `ApplicationTests` checks it.
36. **Fixed: two clean-ups did not wait until the reports are loaded.** The fixed version history housekeeping and the digest lifetime retention could delete entries whose images still run, for example when the API server was not reachable after more than three days off. Now both skip the run, and say so in the data health, unless every watcher of the vulnerability reports is Green; the fixed versions also wait for the cluster vulnerability reports, if these are enabled. The rule is the one of the history retention, now shared (`WatcherStateCacheExtensions.AreAllGreen`). Known limits: a watcher that stays Red (one namespace without rights is enough) stops these clean-ups until it is repaired; and while the watcher of one namespace is started again, that namespace has no state for a moment, so the others alone decide.
37. **Fixed: `History:Retention:KeepLast` 1 stopped the history retention without a sign.** With the history enabled, `KeepLast` under 2 or `KeepDays` under 1 now stops the start of the app, with the name of the setting. They are not corrected silently: a `KeepDays` of 0 read as 1 would delete almost the whole history. The policy is also built inside the `try`, so a wrong one would be a failed run in the data health.
38. **Fixed: an interval of 0 minutes ran a job only once, and a negative one stopped the start.** The history retention now runs at most every minute, as the other jobs. The check for a new release uses its default (360) for a value under 1: every minute would use up the 60 anonymous requests that GitHub allows in an hour.
39. **Fixed: every 409 at the creation of a scan pod was read as "the pod already exists".** Only the reason `AlreadyExists` is; any other conflict, such as one on the resource quota, is tried again like the errors of 30. The conflict itself was not reproduced in a cluster.
40. **Fixed: licence ids that are not SPDX ids made a CycloneDX export invalid.** Seen in 194 of 377 images, with two ids: `SMAIL-GPL` and `Artistic-dist`. An id that is not in the SPDX list (version 3.23, the one of the CycloneDX 1.6 schema, in `SpdxLicenseIds.txt`) is now written as a name, and a known one in the case of the list. The SPDX export writes such an id as `LicenseRef-...` and declares it in `hasExtractedLicensingInfos`; its schema does not check this.
41. **Fixed: an SBOM could lose its root component.** The raw reports were right. When two reports of one image have the same moment, `MergeFrom` took the head (root, layers) of the new one, but `InMemoryTrivyReportCache` kept the components of the old one, whose ids are others. Both now take the new one. In a real cluster, all 4 images whose two newest reports have the same moment had it. A report that is sent again after a reconnect has the same moment too, so the number should have grown with time (read in the code). A missing root is also left out of the CycloneDX file.
42. **Fixed: a dependency could be listed twice**, which is not valid in CycloneDX (1 of 377 images). Each one is now kept once when the report is read.
43. **Fixed: the creation date of every SBOM export was 0001-01-01.** The report has the date of the SBOM (`metadata.timestamp`), and it is now used; without it, the moment of the report.

## 9. Order of work

Each slice ends with all tests green and a stop for review.

| Slice | Content | Cases |
|---|---|---|
| 0 | projects, CI, builders, sample tests: **done** | 18 |
| 1 | P0, plain rules (4.1): **done** | 252 |
| 2 | P0, with fakes (4.2): **done** | 212 |
| 3 | P0, with a real Redis (4.3): **done** | 63 |
| 4 | P1, domain (5.1): **done** | 176 |
| 5 | P1, application (5.2), the three home services as a part of their own: **done** | 320 |
| 6 | P1, infrastructure (5.3): **done** | 265 |
| 7 | P2: **done** | 221 |

Suggested minimum before the 2.0.0 release: **slices 0 to 3**. In slice 3 the migration comes first: it runs once, on the history of every user who kept it in 1.9 (the only released version that has it), and deletes the old layout at the end, so a mistake cannot be undone.

If that is too much, the smallest useful set is 4.1 plus `VulnerabilityReportsHistoryV2Migration`.

No coverage target at first. Later, one for `Domain` alone would make sense; one for the whole backend would push towards the tests of section 7.

## 10. To decide

1. ~~The stack of section 1~~: agreed.
2. ~~Redis tests: only in CI, or also locally~~: both; locally with a throwaway Valkey.
3. `TimeProvider` added class by class, as proposed? Done so for two classes in slice 2, one in slice 6 and five in slice 7, to be reviewed.
4. ~~In CI, does a failing test block the image build~~: no, the tests are in a separate workflow.
5. The minimum before 2.0.0: slices 0 to 3?
6. ~~The open findings of section 8~~: all are fixed or closed.

## Sources

- [xUnit v3: getting started](https://xunit.net/docs/getting-started/v3/getting-started), [Microsoft Testing Platform support](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform)
- [Microsoft: from VSTest to Microsoft.Testing.Platform](https://learn.microsoft.com/en-us/dotnet/core/testing/migrating-vstest-microsoft-testing-platform)
- Trivy Operator, `main` of 2026-12-07: [CRDs](https://github.com/aquasecurity/trivy-operator/tree/main/deploy/helm/crds), [`plugin.go`](https://github.com/aquasecurity/trivy-operator/blob/main/pkg/plugins/trivy/plugin.go)
- [FluentAssertions 8 licence](https://www.infoq.com/news/2025/01/fluent-assertions-v8-license)
