# Configuration

- **Commit:** d69abcc070be3e1a0b2a193f57d6730e97614e34 (branch `release/2.0.0`)
- **Date:** 2026-11-29
- **Status:** describes what exists. This is input data, not a spec. Paths are relative to
  `src/backend/TrivyOperator.Dashboard/` unless they start with `src/`, `deploy/`, or `docs/`.

---

## 1. Sources and precedence

The app builds its own `IConfiguration`. It clears the ASP.NET defaults, so command-line arguments are not read
(`Program.cs:27-30`, `Composition/Configuration/TrivyDashboardConfigurationReader.cs:16-61`). Later sources win:

| # | Source | Optional | Notes |
|---|--------|----------|-------|
| 1 | `appsettings.json` | yes | Shipped in the image; holds all the defaults below |
| 2 | `appsettings.{Environment}.json` | yes | `appsettings.Development.json` is git-ignored and never published (`TrivyOperator.Dashboard.csproj:56-59`) |
| 3 | `serilog.config.json` | yes | Serilog section |
| 4 | Environment variables | — | `Section__Key` (double underscore), case-insensitive |
| 5 | `endoflife.config.json` | yes | Reloaded on change |
| 6 | The file named by `EndOfLife:ProductMappingsFile` | yes | Reloaded on change; merged over #5 per key |
| 7 | In memory: `FileExport:TempFolder` = the OS temp path | — | Only when it is not set |

Sources 5 and 6 come after the environment variables. Inferred: `EndOfLife:ProductMappings:*` values in those files
override environment variables with the same key.

**Environment:** `ASPNETCORE_ENVIRONMENT`, else `DOTNET_ENVIRONMENT`, else `Production`
(`TrivyDashboardConfigurationReader.cs:20-22`). Whether it is Production changes behaviour:

| Behaviour | Production | Other (e.g. Development) | Evidence |
|-----------|------------|--------------------------|----------|
| Kestrel endpoints | `MainAppPort` (8900) and `OpenTelemetry:PrometheusExporterPort` (8901), all interfaces | Not configured: `ASPNETCORE_URLS` or `launchSettings.json` (`http://localhost:5032`) | `Composition/TrivyOperatorDashboard/TrivyOperatorDashboardHostConfiguration.cs:14-41`; `Properties/launchSettings.json:6` |
| `/metrics` | Only on the metrics port | On the main port | `Composition/Observability/ObservabilityEndpointExtensions.cs:11-30` |
| Swagger | Off | On (`/swagger`) | `Composition/Api/ApiServiceRegistrationExtensions.cs:61-69` |
| Errors | `UseExceptionHandler` + HSTS | Developer exception page | `Composition/Api/ApiApplicationPipelineExtensions.cs:19-27` |
| Auth cookie | `__Host-tod-auth`, always Secure | `tod-auth`, Secure if the request is | `AuthenticationServiceRegistrationExtensions.cs:146-151` |
| OIDC response mode | `form_post` (SameSite=None correlation cookies) | `query` (Lax) | `AuthenticationServiceRegistrationExtensions.cs:202-219` |
| `PublicBaseUrl` | Must be HTTPS | HTTP allowed | `TrivyDashboardConfigurationReader.cs:116-118` |

**Naming examples** for environment variables:

| Kind | Example |
|------|---------|
| Nested key | `History__DistributedCache__ConnectionString` |
| Dictionary entry | `Watchers__ResourceListPageSizes__SbomReport=20` |
| Array item | `ScanOnDemand__InitContainerCommand__0=tail`, `__1=-f` |

The Helm chart writes the names in upper case (`HISTORY__ENABLED`), which works because keys are case-insensitive.

**When values are read.** Most options are read once at startup, by the composition resolvers or by `IOptions<T>`.
`IOptionsMonitor<T>` (for example `Details`) and the end-of-life mapping files pick up changes without a restart.

---

## 2. Reference

Columns:

- **appsettings:** the value shipped in `appsettings.json`.
- **Code default:** the value used when the key is absent; it is listed only when it differs.
- **Helm:** the chart value that sets the key, where one exists (`deploy/helm/trivy-operator-dashboard/values.yaml`).

`extraEnvValues` in Helm can set any key.

### Host, web, and network

| Key | appsettings | Code default | Helm | Meaning |
|-----|-------------|--------------|------|---------|
| `MainAppPort` | 8900 | 8900 | `service.port` | Main HTTP port (Production only). Must be 1024-65535, otherwise 8900 (`TrivyDashboardConfigurationReader.cs:156-163`) |
| `PublicBaseUrl` | "" | — | `publicBaseUrl` | The address the browser uses. Drives the OIDC redirect URIs, the app's own origin, and the path base. Invalid stops startup (`Application/Hosting/Options/PublicAddressOptions.cs`) |
| `Cors:AllowedOrigins` | "" | "" | `cors.allowedOrigins` | Extra origins allowed to call the API, comma-delimited. Never "any" (`Application/Hosting/Options/CrossOriginOptions.cs`) |
| `ForwardedHeaders:KnownNetworks` | "" | "" | `forwardedHeaders.knownNetworks` | CIDRs allowed to set `X-Forwarded-*`. Both lists empty means anybody may. Invalid stops startup (`ApiServiceRegistrationExtensions.cs:78-126`) |
| `ForwardedHeaders:KnownProxies` | "" | "" | `forwardedHeaders.knownProxies` | IP addresses, same rules |
| `AllowedHosts` | `*` | — | — | ASP.NET host filtering |
| `FileExport:TempFolder` | null | OS temp path | — | Where SBOM export zips are written (deleted on close) |

### Authentication

Evidence: `Application/Authentication/Options/*`; validation in `AuthenticationServiceRegistrationExtensions.cs:91-115`.
When `Enabled` is true, a bad `Authority`, an empty `ClientId` or `ClientSecret`, or bad timeouts stop startup.

| Key | appsettings | Helm | Meaning |
|-----|-------------|------|---------|
| `Authentication:Enabled` | false | `authentication.enabled` | Off: everything is anonymous |
| `Authentication:Oidc:Preset` | Generic | `authentication.oidc.preset` | `Generic`, `Entra`, `Adfs`, or `Keycloak`: the claim defaults |
| `Authentication:Oidc:Authority` | "" | `authentication.oidc.authority` | The issuer; discovery comes from `/.well-known/openid-configuration` |
| `Authentication:Oidc:ClientId` | "" | `authentication.oidc.clientId` | — |
| `Authentication:Oidc:ClientSecret` | "" | `authentication.oidc.clientSecret` or `existingSecret`/`existingSecretKey` | Taken from a Secret in Helm |
| `Authentication:Oidc:Scopes` | `openid profile email` | `authentication.oidc.scopes` | Space-delimited; `openid` is always added |
| `Authentication:Oidc:NameClaimType` / `RoleClaimType` / `GroupsClaimType` | "" | same names | Empty: from the preset |
| `Authentication:Oidc:GetClaimsFromUserInfoEndpoint` | (absent) | `authentication.oidc.getClaimsFromUserInfoEndpoint` | Empty: from the preset |
| `Authentication:Oidc:RequireHttpsMetadata` | true | `authentication.oidc.requireHttpsMetadata` | Requires an HTTPS discovery document |
| `Authentication:Session:IdleTimeoutMinutes` | 60 | `authentication.session.idleTimeoutMinutes` | Sliding |
| `Authentication:Session:AbsoluteTimeoutHours` | 12 | `authentication.session.absoluteTimeoutHours` | Counted from sign-in |
| `Authentication:DataProtection:KeysPath` | "" | fixed `/data-protection-keys` (emptyDir) | Empty: in memory, so a restart signs everybody out |

### Kubernetes and watchers

| Key | appsettings | Code default | Helm | Meaning |
|-----|-------------|--------------|------|---------|
| `Kubernetes:KubeConfigFileName` | "" | "" | `kubernetes.kubeConfigPath` + `kubeConfigFileName` (+ `kubeConfigSecretName`) | Kubeconfig path. Empty: in-cluster config if in cluster, else `~/.kube/config` (`Infrastructure/Kubernetes/ClientFactory/KubernetesClientFactory.cs:95-127`) |
| `Kubernetes:UseDefaultContext` | true | true | `kubernetes.useDefaultContext` | true: watchers and every feature. false: multi-context (see [architecture.md](architecture.md) §3) |
| `Kubernetes:NamespaceList` | "" | "" | `kubernetes.namespaceList` | Comma-delimited. Set: one watcher per type and namespace; empty: cluster-wide |
| `Kubernetes:ExcludedNamespaceList` | "" | "" | `kubernetes.excludedNamespaceList` | Comma-delimited; never reaches the pipeline |
| `EnabledTrivyReports:<Kind>` | true (all 12) | **false when absent** in the composition | **none** (see §3) | Turns a report kind on or off. The kinds are `ClusterComplianceReport`, `ClusterConfigAuditReport`, `ClusterInfraAssessmentReport`, `ClusterRbacAssessmentReport`, `ClusterSbomReport`, `ClusterVulnerabilityReport`, `ConfigAuditReport`, `ExposedSecretReport`, `InfraAssessmentReport`, `RbacAssessmentReport`, `SbomReport`, `VulnerabilityReport` (`Composition/Trivy/TrivyReportCompositionResolver.cs:9-16`) |
| `Queues:Capacity` | 100 | 100 | — | Bounded channel size per report type; writers wait when it is full |
| `Watchers:WatchTimeoutInSeconds` | 600 | **300** | — | Watch timeout, jittered to 1.1× that. Also drives the liveness window (×1.1 + 120 s) |
| `Watchers:FilterWatchersWithNoActivity` | true | true | — | Watcher status view filter |
| `Watchers:MaxConcurrentInitialLists` | 2 | 2 | — | Throttle on initial lists across all types |
| `Watchers:ResourceListPageSize` | 100 | 100 | — | List page size |
| `Watchers:ResourceListPageSizes:<Kind>` | `SbomReport`: 20 | {} | — | Page size per type |
| `Watchers:RetryBaseDelaySeconds` / `RetryMaxDelaySeconds` | 1 / 60 | same | — | Exponential backoff with jitter for transient failures; `Retry-After` is the minimum |
| `Watchers:PermanentFailureRetrySeconds` | 300 | 300 | — | Retry interval for 403 and 404 |
| `Watchers:RedAfterConsecutiveFailures` / `RedAfterSeconds` | 5 / 300 | same | — | When a failing watcher turns Red |
| `InMemoryCache:<Slice>:ExpireInMinutes` | 10 | 10 | — | Idle expiry: the whole slice cache is cleared when not read for this long. Slices: `Namespaces` (namespaces listed on request), `MultiContextReports` (reports of a non default context), `FileRepositoryReports`, `CveDetails` (cve.org / NVD lookups) |
| `InMemoryCache:<Slice>:MaxAgeInMinutes` | 30 / 30 / 60 / 1440 | same | — | Max age, in the slice order above: the slice cache is cleared this long after its first read since the last clear, even while in use, so it reloads; 0 turns it off. Replaces the 1.x `InMemoryCache:ExpireInMinutes`, which is no longer read |
| `Details:HousekeepingIntervalInSeconds` | (absent) | 600 | — | Detail-store sweep interval |
| `Details:GraceInHours` | (absent) | 1 | — | Untouched and unreferenced details are removed after this; 0 turns removal off |
| `Details:FixedVersionHistoryGraceInHours` | (absent) | 72 | — | Same, for fixed-version history |
| `Details:TouchRefreshInSeconds` | (absent) | 60 | — | Minimum interval between touches of one detail |

Evidence: `Application/Kubernetes/Options/KubernetesOptions.cs`, `Application/Kubernetes/WatcherState/Options/WatchersOptions.cs`,
`Application/Shared/Details/Options/DetailsOptions.cs`, `Infrastructure/BackgroundQueues/BackgroundQueueOptions.cs`,
`Infrastructure/Caching/ConcurrentCache/InMemoryCacheOptions.cs`.

### File repository

Setting `FileRepository:BasePath` turns the mode on. A report kind is read only when its `*CrSubpath` is non-empty
(`TrivyDashboardConfigurationReader.cs:77-96`).

| Key | appsettings | Code default | Helm |
|-----|-------------|--------------|------|
| `FileRepository:BasePath` | "" | "" | `fileRepository.basePath` (with `enabled` and `pvcName`) |
| `FileRepository:ClusterSbomReportCrSubpath` | `cluster_sbom_reports` | same | `fileRepository.clusterSbomReportCrSubpath` |
| `FileRepository:ClusterVulnerabilityReportCrSubpath` | `cluster_vulnerability_reports` | same | ... |
| `FileRepository:ExposedSecretReportCrSubpath` | `secret_reports` | same | ... |
| `FileRepository:SbomReportCrSubpath` | `sbom_reports` | same | ... |
| `FileRepository:VulnerabilityReportCrSubpath` | `vulnerability_reports` | same | ... |
| `FileRepository:ClusterInfraAssessmentReportCrSubpath` | "" | **`cluster_infra_assessment_reports`** | ... |
| `FileRepository:ClusterComplianceReportCrSubpath` | "" | "" | Helm sets `cluster_compliance_report` |
| The other `*CrSubpath` keys | "" | "" | ... |

Helm notes that only kinds with a non-empty subpath work, and points to issue #7 (`values.yaml:24-28`).

### History and Redis/Valkey

| Key | appsettings | Code default | Helm | Meaning |
|-----|-------------|--------------|------|---------|
| `History:Enabled` | true | true | `history.enabled` | Also needs default-context mode, no file repository, and `VulnerabilityReport` enabled |
| `History:Retention:RunIntervalInMinutes` | 60 | **360** | `history.retention.runIntervalInMinutes` (360) | — |
| `History:Retention:KeepDays` | 28 | **14** | `history.retention.keepDays` (14) | Also sent to the UI as `vrHistoryMaxAgeDays` (`Application/BackendSettings/Queries/Services/BackendSettingsService.cs:134`) |
| `History:Retention:KeepLast` | 2 | 2 | `history.retention.keepLast` | — |
| `History:DistributedCache:ConnectionString` | **`192.168.85.3:6379,ssl=False,abortConnect=False`** | `localhost:6379,ssl=False,abortConnect=False` | `history.distributedCache.connectionString`, through a Secret; set only when `history.enabled` | StackExchange.Redis connection string, shared with Scan on Demand |
| `History:DistributedCache:RetryOptions:MaxRetries` | 5 | 5 | `...retryOptions.maxRetries` | Only connection and timeout errors are retried |
| `History:DistributedCache:RetryOptions:InitialDelay` / `MaxDelay` | `50ms` / `1s` | 50 ms / 1 s | `...initialDelay` / `maxDelay` | Accepts `50ms`, `1s`, `2m`, `1h`, or a TimeSpan (`Composition/DistributedCache/DistributedCacheServiceRegistrationExtensions.cs:51-82`) |

`docs/work/scan-on-demand.md` says that without the Helm variable the app "falls back to `localhost:6379`". The image
ships `appsettings.json`, so the fallback is actually `192.168.85.3:6379` (map, risk 12).

### Scan on Demand

All keys are under `ScanOnDemand:`. Evidence: `Application/ScanOnDemand/Options/ScanOnDemandOptions.cs`. Helm has no
values for these; `docs/work/scan-on-demand.md:155-177` sets them through `extraEnvValues`.

| Key | Default | Meaning |
|-----|---------|---------|
| `Enabled` | false | Needs default-context mode, no file repository, and Redis. Failed startup checks turn it off and record a reason |
| `NamespaceName` | `trivy-scans` | Created by the admin; reserved, so it never reaches the main pipeline |
| `ServiceAccountName` | "" | The scan pods' service account; empty means the namespace default |
| `ImagePullSecretName` | "" | Referenced by name, never read |
| `InitContainerImage` / `InitContainerCommand` | `registry.k8s.io/pause:3.10` / [] | Must block forever, otherwise the scanned image runs |
| `PodTemplateFile` | "" | Optional bare Pod YAML, read once |
| `AllowedReportTypes` | `VulnerabilityReport,ExposedSecretReport,SbomReport` | The ceiling for what a user can request |
| `RegistryAllowList` / `RegistryDenyList` | "" / "" | Exact hosts or `*.suffix` patterns. An empty allow-list allows every registry; the deny-list wins |
| `ScanTimeoutSeconds` / `ReportsGracePeriodSeconds` | 900 / 30 | — |
| `ResultTtlHours` | 168 | — |
| `MaxConcurrentScans` / `MaxQueuedScans` | 3 / 20 | — |
| `PollIntervalSeconds` | 5 | — |

### Enrichment, CVE details, end of life, GitHub

| Key | appsettings | Code default | Meaning |
|-----|-------------|--------------|---------|
| `CveEnrichment:Enabled` | true | true | Master switch. Also needs a vulnerability report kind enabled |
| `CveEnrichment:HousekeepingIntervalInSeconds` | 300 | 300 | — |
| `CveEnrichment:Kev:{Enabled,Url,ProcessingIntervalInSeconds,RefreshIntervalInMinutes,ErrorTtlInMinutes,RequestTimeoutInSeconds}` | true, CISA feed URL, 60, 360, 15, 60 | same | Downloads the whole catalogue |
| `CveEnrichment:Epss:{Enabled,BaseUrl,ProcessingIntervalInSeconds,EntryTtlInMinutes,BatchSize,ErrorTtlInMinutes,RequestTimeoutInSeconds}` | true, `https://api.first.org/data/v1`, 60, 1440, 100, 15, 30 | same | Per CVE, in batches |
| `CveEnrichment:Euvd:{Enabled,BaseUrl,ProcessingIntervalInSeconds,RefreshIntervalInMinutes,PageSize,ErrorTtlInMinutes,RequestTimeoutInSeconds}` | true, `https://euvdservices.enisa.europa.eu/api`, 60, 360, 100, 15, 30 | same | Bulk, page by page |
| `CveDetails:Enabled` | true | true | — |
| `CveDetails:Provider` | `CveOrg` | `CveOrg` | `CveOrg` or `Nvd` |
| `CveDetails:AllowAnyCve` | **true** | **false** | true: any CVE id is proxied to the provider, not only the ones in the reports |
| `CveDetails:CveOrg:{BaseUrl,RequestTimeoutInSeconds}` | `https://cveawg.mitre.org/api/cve`, 30 | same | No API key |
| `CveDetails:Nvd:{BaseUrl,ApiKey,RequestTimeoutInSeconds}` | NVD 2.0 URL, "", 30 | same | Local rate limit: 5 requests per 30 s without a key, 50 with one |
| `EndOfLife:Enabled` | true | true | — |
| `EndOfLife:{BaseUrl,ProcessingIntervalInSeconds,ProductTtlInMinutes,NotFoundTtlInMinutes,ErrorTtlInMinutes,RequestTimeoutInSeconds}` | `https://endoflife.date/api/v1`, 60, 1440, 1440, 15, 30 | same | — |
| `EndOfLife:ProductMappingsFile` | "" | null | Optional override file, reloaded on change |
| `EndOfLife:ProductMappings:<trivyOsFamily>` | in `endoflife.config.json` | {} | Trivy OS family → endoflife.date product id |
| `GitHub:BaseTrivyDashboardRepoUrl` / `BaseTrivyOperatorRepoUrl` | GitHub API URLs | same | — |
| `GitHub:ServerCheckForUpdates` | true | true | Helm: `gitHub.serverCheckForUpdates` |
| `GitHub:CheckForUpdatesIntervalInMinutes` | 360 | 360 | Helm: `gitHub.checkForUpdatesIntervalInMinutes` |

Evidence: `Application/CveEnrichment/Options/CveEnrichmentOptions.cs`, `Application/CveDetails/Options/*`,
`Application/EndOfLife/Options/EndOfLifeOptions.cs`, `Application/Releases/Options/ReleaseOptions.cs`.

### Observability and logging

| Key | appsettings | Code default | Helm | Meaning |
|-----|-------------|--------------|------|---------|
| `OpenTelemetry:Enabled` | **true** | **false** | `openTelemetry.enabled` (false) | Tracing and metrics providers |
| `OpenTelemetry:OtelEndpoint` / `OtelProtocol` | "" / `grpc` | — | `openTelemetry.otelEndpoint` / `otelProtocol` | OTLP export when the endpoint is set |
| `OpenTelemetry:ConsoleEnabled` | false | — | `openTelemetry.consoleEnabled` | Console exporter |
| `OpenTelemetry:AspNetCoreInstrumentationEnabled` / `RuntimeInstrumentationEnabled` | true / true | — | same names | — |
| `OpenTelemetry:HistogramBoundsInMs` | [200,500,1000,5000] | same | — | — |
| `OpenTelemetry:PrometheusExporterPort` | 8901 | 8901 when set | `openTelemetry.prometheusExporterPort` (empty) | Metrics port in Production; also adds the Service port and annotations in Helm |
| `Serilog:*` | `serilog.config.json` | — | `logging.level` → `SERILOG__MINIMUMLEVEL__DEFAULT` | Console sink. The file sink is present but disabled (`"[disabled]File"`); `docs/install-doc.md:216-226` enables it through `extraEnvValues` |
| `Logging:LogLevel:*` | Information / Warning | — | — | Microsoft logging levels; Serilog replaces the providers |

Evidence: `Composition/Observability/ObservabilityServiceRegistrationExtensions.cs:19-46`; `serilog.config.json:1-60`.

Inferred: the Helm chart always renders `OPENTELEMETRY__PROMETHEUSEXPORTERPORT` (empty by default)
(`templates/deployment.yaml`). An empty value is not null, so the app would still listen on 8901
(`TrivyOperatorDashboardHostConfiguration.cs:28-40`) while the Service does not expose that port.

---

## 3. Known configuration inconsistencies

These are listed for review; nothing here has been changed.

1. **Report switches renamed in 2.0.** 1.9.0 used `Kubernetes:TrivyUse<Kind>Report`
   (`git show v1.9.0:src/TrivyOperator.Dashboard/appsettings.json`). 2.0 reads `EnabledTrivyReports:<Kind>`.
   Helm (`values.yaml:12-23`) and the static manifest still set the old names, so they are ignored.
   `ClusterConfigAuditReport` has no Helm switch. Workaround: `extraEnvValues` with
   `ENABLEDTRIVYREPORTS__<KIND>`.
2. **The code and `appsettings.json` disagree** on `Watchers:WatchTimeoutInSeconds` (300 vs 600),
   `History:Retention:*` (360/14 vs 60/28), `CveDetails:AllowAnyCve` (false vs true), `OpenTelemetry:Enabled`
   (false vs true), `FileRepository:ClusterInfraAssessmentReportCrSubpath`, and the Redis connection string.
   `EnabledTrivyReports:<Kind>` defaults to true in `EnabledTrivyReportsOptions` but to false in the composition
   (`GetValueOrDefault`). Without the shipped `appsettings.json`, behaviour changes silently.
3. **The default Redis connection string** points at a private IP (`appsettings.json:103`).
4. **Helm and appsettings retention defaults differ** (14 vs 28 days).
5. **No Helm values for `ScanOnDemand`, `Watchers`, `Details`, `CveEnrichment`, `CveDetails`, or `EndOfLife`.** They
   can only be set through `extraEnvValues`.
