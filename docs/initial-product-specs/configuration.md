# Configuration

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25
- **Status:** describes what exists; it authorizes no work. Evidence, risks, and open questions are in
  [existing-system-map.md](existing-system-map.md). The short paths are explained in [README.md](README.md).

---

## 1. Sources and precedence

The app builds its own `IConfiguration` and clears the ASP.NET defaults, so command-line arguments are not read
(`Composition/Program.cs:26-29`, `Composition/Configuration/TrivyDashboardConfigurationReader.cs:12-64`). Later sources
win:

| # | Source | Reloaded | Notes |
|---|--------|:--------:|-------|
| 1 | `appsettings.json` | no | Shipped in the image; holds the defaults below |
| 2 | `appsettings.{Environment}.json` | no | The `Development` one is git-ignored and never published (`Composition/TrivyOperator.Dashboard.Composition.csproj:40-44`) |
| 3 | `serilog.config.json` | no | Only the `Serilog` section |
| 4 | Environment variables | no | `Section__Key` (double underscore) |
| 5 | `endoflife.config.json` | yes | The shipped OS mappings |
| 6 | The file named by `EndOfLife:ProductMappingsFile` | yes | Merged over #5 per key |
| 7 | The file named by `ImageUpdates:MappingsFile` | yes | The chart always sets it, to a file from its ConfigMap (`templates/configmap-registries.yaml:7-10`) |
| 8 | In memory: `FileExport:TempFolder` = the OS temp path | — | Only when it is not set |

All files are optional. Two consequences:

- **Files 5 to 7 beat the environment variables,** because they are added later. Any key in them does so, not only
  mappings.
- **Everything else needs a restart.** Many services read their options through `IOptionsMonitor<T>`, but only files 5
  to 7 are watched. The registry credentials are the other exception: the folder is read again when the copy in memory
  is more than 60 seconds old (`Infrastructure/ImageUpdates/Credentials/DockerConfigFolderCredentialProvider.cs:10-26`).
  In a pod, the file watching needs `DOTNET_USE_POLLING_FILE_WATCHER=true`; the chart sets it
  (`templates/deployment.yaml:394-396`).

**Environment:** `ASPNETCORE_ENVIRONMENT`, else `DOTNET_ENVIRONMENT`, else `Production`
(`TrivyDashboardConfigurationReader.cs:16-17`). It changes behaviour:

| Behaviour | Production | Other (e.g. Development) | Evidence |
|-----------|------------|--------------------------|----------|
| Kestrel endpoints | `MainAppPort` (8900) and `OpenTelemetry:PrometheusExporterPort` (8901), all interfaces | Not configured: `ASPNETCORE_URLS` or `launchSettings.json` (`http://localhost:5032`) | `Composition/TrivyOperatorDashboard/TrivyOperatorDashboardHostConfiguration.cs:11-39`; `Composition/Properties/launchSettings.json:6` |
| `/metrics` | Only on the metrics port | On the main port | `Composition/Observability/ObservabilityEndpointExtensions.cs:14-34` |
| Swagger | Off | On (`/swagger`) | `Composition/Api/ApiServiceRegistrationExtensions.cs:68-77` |
| Errors | `UseExceptionHandler` and HSTS | Developer exception page | `Composition/Api/ApiApplicationPipelineExtensions.cs:20-28` |
| Auth cookie | `__Host-tod-auth`, always Secure | `tod-auth`, Secure if the request is | `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:151-156` |
| OIDC response mode | `form_post` (SameSite=None correlation cookies) | `query` (Lax) | `AuthenticationServiceRegistrationExtensions.cs:208-225` |
| `PublicBaseUrl` | Must be HTTPS | HTTP allowed | `TrivyDashboardConfigurationReader.cs:118-120` |

**Names of environment variables:**

| Kind | Example |
|------|---------|
| Nested key | `History__DistributedCache__ConnectionString` |
| Dictionary entry | `Watchers__ResourceListPageSizes__SbomReport=20` |
| Array item | `ScanOnDemand__InitContainerCommand__0=tail`, `__1=-f` |

The Helm chart writes the names in capitals (`HISTORY__ENABLED`). .NET compares keys without regard to case, so this
works, with one exception: the `FileRepository` subpaths (§4, item 1).

---

## 2. Reference

Columns:

- **appsettings:** the value shipped in `appsettings.json`.
- **Code default:** the value used when the key is absent; "same" or a dash means no difference.
- **Helm:** the chart value that sets the key (`values.yaml`). "none" means only `extraEnvValues` can set it.

### Host, web, and network

| Key | appsettings | Code default | Helm | Meaning |
|-----|-------------|--------------|------|---------|
| `MainAppPort` | 8900 | 8900 | `service.port` | Main HTTP port (Production only). Outside 1024-65535 the app uses 8900 and does not say so (`TrivyDashboardConfigurationReader.cs:165-170`) |
| `PublicBaseUrl` | "" | — | `publicBaseUrl` | The address the browser uses. Drives the OIDC redirect URIs, the app's own origin, and the path base. Invalid stops startup (`Application/Hosting/Options/PublicAddressOptions.cs`) |
| `Cors:AllowedOrigins` | "" | "" | `cors.allowedOrigins` | Extra origins allowed to call the API, comma-delimited. Never "any" (`Application/Hosting/Options/CrossOriginOptions.cs`) |
| `ForwardedHeaders:KnownNetworks` | "" | "" | `forwardedHeaders.knownNetworks` | CIDRs allowed to set `X-Forwarded-*`. Both lists empty means anybody may. Invalid stops startup (`ApiServiceRegistrationExtensions.cs:83-134`) |
| `ForwardedHeaders:KnownProxies` | "" | "" | `forwardedHeaders.knownProxies` | IP addresses, same rules |
| `AllowedHosts` | `*` | — | none | ASP.NET host filtering |
| `FileExport:TempFolder` | null | OS temp path | `fileExport.tempFolder` | Where SBOM export zips are written (deleted on close) |

### Authentication

Evidence: `Application/Authentication/Options/`; validation in `AuthenticationServiceRegistrationExtensions.cs:90-120`.
When `Enabled` is true, a bad `Authority`, an empty `ClientId` or `ClientSecret`, or bad timeouts stop startup. The
chart checks the first three when it is rendered (`templates/deployment.yaml:140-146`).

| Key | appsettings | Helm | Meaning |
|-----|-------------|------|---------|
| `Authentication:Enabled` | false | `authentication.enabled` | Off: everything is anonymous |
| `Authentication:Oidc:Preset` | Generic | `authentication.oidc.preset` | `Generic`, `Entra`, `Adfs`, or `Keycloak`: the claim defaults |
| `Authentication:Oidc:Authority` | "" | `authentication.oidc.authority` | The issuer; discovery comes from `/.well-known/openid-configuration` |
| `Authentication:Oidc:ClientId` | "" | `authentication.oidc.clientId` | — |
| `Authentication:Oidc:ClientSecret` | "" | `authentication.oidc.clientSecret`, or `existingSecret` and `existingSecretKey` | From a Secret in Helm |
| `Authentication:Oidc:Scopes` | `openid profile email` | `authentication.oidc.scopes` | Space-delimited; `openid` is always added |
| `Authentication:Oidc:NameClaimType`, `RoleClaimType`, `GroupsClaimType` | "" | same names | Empty: from the preset |
| `Authentication:Oidc:GetClaimsFromUserInfoEndpoint` | (absent) | `authentication.oidc.getClaimsFromUserInfoEndpoint` | Empty: from the preset |
| `Authentication:Oidc:RequireHttpsMetadata` | true | `authentication.oidc.requireHttpsMetadata` | Requires an HTTPS discovery document |
| `Authentication:Session:IdleTimeoutMinutes` | 60 | `authentication.session.idleTimeoutMinutes` | Sliding |
| `Authentication:Session:AbsoluteTimeoutHours` | 12 | `authentication.session.absoluteTimeoutHours` | Counted from sign-in |
| `Authentication:DataProtection:KeysPath` | "" | fixed: `/data-protection-keys` (emptyDir) | Empty: in memory, so a restart signs everybody out |

### Kubernetes, report kinds, and watchers

| Key | appsettings | Code default | Helm | Meaning |
|-----|-------------|--------------|------|---------|
| `Kubernetes:KubeConfigFileName` | "" | "" | `kubernetes.kubeConfigPath`, `kubeConfigFileName`, `kubeConfigSecretName` (broken, §4 item 2) | Kubeconfig path. Empty or missing: the in-cluster account, else `~/.kube/config` (`Infrastructure/Kubernetes/ClientFactory/KubernetesClientFactory.cs:64-133`) |
| `Kubernetes:UseDefaultContext` | true | true, but **false** in the composition | `kubernetes.useDefaultContext` | true: watchers and every feature. false: multi-context ([architecture.md](architecture.md) §3) |
| `Kubernetes:NamespaceList` | "" | "" | `kubernetes.namespaceList` | Comma-delimited. Set: one watcher per kind and namespace; empty: cluster-wide |
| `Kubernetes:ExcludedNamespaceList` | "" | "" | `kubernetes.excludedNamespaceList` | Comma-delimited; never reaches the pipeline |
| `EnabledTrivyReports:<Kind>` | true (all 12) | true, but **false** in the composition | `enabledTrivyReports.<kind>` | Turns a report kind on or off. The kinds are listed in `Composition/appsettings.json:46-59` |
| `Queues:Capacity` | 100 | 100 | `queues.capacity` | Bounded channel size per report kind; writers wait when it is full |
| `Watchers:WatchTimeoutInSeconds` | 600 | **300** | `watchers.watchTimeoutInSeconds` | Watch timeout, jittered up to 1.1 times. Also drives the recreate limit (×1.1 + 60 s) and the liveness limit (×1.1 + 120 s) |
| `Watchers:FilterWatchersWithNoActivity` | true | true | `watchers.filterWatchersWithNoActivity` | Watcher status view filter |
| `Watchers:MaxConcurrentInitialLists` | 2 | 2 | `watchers.maxConcurrentInitialLists` | Throttle on initial lists, across all kinds |
| `Watchers:ResourceListPageSize` | 100 | 100 | `watchers.resourceListPageSize` | List page size |
| `Watchers:ResourceListPageSizes:<Kind>` | `SbomReport`: 20 | {} | `watchers.resourceListPageSizes` | Page size per kind; the name is compared without regard to case (`KubernetesWatchSession.cs:367-395`) |
| `Watchers:RetryBaseDelaySeconds`, `RetryMaxDelaySeconds` | 1, 60 | same | same names | Exponential backoff with jitter for transient failures; `Retry-After` is the minimum |
| `Watchers:PermanentFailureRetrySeconds` | 300 | 300 | same name | Retry interval for 403 and 404 |
| `Watchers:RedAfterConsecutiveFailures`, `RedAfterSeconds` | 5, 300 | same | same names | When a failing watcher turns Red |

Evidence: `Application/Kubernetes/Options/KubernetesOptions.cs`,
`Application/Kubernetes/WatcherState/Options/WatchersOptions.cs`,
`Infrastructure/BackgroundQueues/BackgroundQueueOptions.cs`.

### Caches and shared details

| Key | appsettings | Code default | Helm | Meaning |
|-----|-------------|--------------|------|---------|
| `InMemoryCache:<Slice>:ExpireInMinutes` | 10 | 10 | none | Idle expiry: the whole slice is cleared when nobody reads it for this long |
| `InMemoryCache:<Slice>:MaxAgeInMinutes` | per slice, below | same | none | Max age: the slice is cleared this long after its first read since the last clear, even while in use; 0 turns it off |
| `Details:HousekeepingIntervalInSeconds` | (absent) | 600 | none | Detail-store sweep interval |
| `Details:GraceInHours` | (absent) | 1 | none | Untouched and unreferenced details are removed after this |
| `Details:FixedVersionHistoryGraceInHours` | (absent) | 72 | none | Same, for the fixed-version history; a removed pair starts again as new |
| `Details:TouchRefreshInSeconds` | (absent) | 60 | none | Minimum interval between touches of one detail |

| Slice | Content | Max age |
|-------|---------|--------:|
| `Namespaces` | Namespaces listed on request | 30 min |
| `MultiContextReports` | Reports listed on request, in multi-context mode | 30 min |
| `FileRepositoryReports` | Reports read from files | 60 min |
| `CveDetails` | Answers of CVE.org or NVD | 1440 min |
| `AdvisoryDetails` | Answers of OSV.dev | 1440 min |

Evidence: `Infrastructure/Caching/ConcurrentCache/InMemoryCacheOptions.cs:4-20`,
`Infrastructure/Caching/ConcurrentCache/CacheExpirationSettings.cs:3-10`,
`Application/Shared/Details/Options/DetailsOptions.cs:9-15`.

### File repository

Setting `FileRepository:BasePath` turns the mode on. A report kind is read only when its `*CrSubpath` is non-empty
(`TrivyDashboardConfigurationReader.cs:80-99,104-105`).

| Key | appsettings | Code default | Helm |
|-----|-------------|--------------|------|
| `FileRepository:BasePath` | "" | "" | `fileRepository.basePath`, when `enabled`, `pvcName`, and `basePath` are all set |
| `FileRepository:ClusterSbomReportCrSubpath` | `cluster_sbom_reports` | same | same value |
| `FileRepository:ClusterVulnerabilityReportCrSubpath` | `cluster_vulnerability_reports` | same | same value |
| `FileRepository:ExposedSecretReportCrSubpath` | `secret_reports` | same | same value |
| `FileRepository:SbomReportCrSubpath` | `sbom_reports` | same | same value |
| `FileRepository:VulnerabilityReportCrSubpath` | `vulnerability_reports` | same | same value |
| `FileRepository:ClusterInfraAssessmentReportCrSubpath` | "" | **`cluster_infra_assessment_reports`** | "" |
| `FileRepository:ClusterComplianceReportCrSubpath` | "" | "" | **`cluster_compliance_report`** |
| The other five `*CrSubpath` keys | "" | "" | "" |

The chart notes that only kinds with a non-empty subpath work, and points to issue #7 (`values.yaml:29-47`). Through the
chart, not even those are read reliably: see §4, item 1.

### History, digest lifetimes, and Redis/Valkey

| Key | appsettings | Code default | Helm | Meaning |
|-----|-------------|--------------|------|---------|
| `History:Enabled` | true | true, but **false** in the composition | `history.enabled` | Also needs default-context mode, no file repository, and `VulnerabilityReport` enabled |
| `History:Retention:RunIntervalInMinutes` | 60 | **360** | `history.retention.runIntervalInMinutes` (**360**) | The first run comes one interval after start |
| `History:Retention:KeepDays` | 60 | **14** | `history.retention.keepDays` (**14**) | Minimum 1. Also sent to the UI, as `vrHistoryMaxAgeDays` (`Application/BackendSettings/Queries/Services/BackendSettingsService.cs:138`) |
| `History:Retention:KeepLast` | 2 | 2 | `history.retention.keepLast` | Snapshots always kept. Below 2 the retention never runs (map, risk 18) |
| `History:Retention:DeleteStaleImagesAfterDays` | 3 | 3 | `history.retention.deleteStaleImagesAfterDays` | A digest without a report loses its history after this; clamped to 0…`KeepDays` |
| `History:DistributedCache:ConnectionString` | `localhost:6379,ssl=False,abortConnect=False` | same | `history.distributedCache.connectionString`, through a Secret; only when `history.enabled` | StackExchange.Redis connection string, for everything stored in Redis |
| `History:DistributedCache:RetryOptions:MaxRetries` | 5 | 5 | `…retryOptions.maxRetries` | Only connection and timeout errors are retried |
| `History:DistributedCache:RetryOptions:InitialDelay`, `MaxDelay` | `50ms`, `1s` | same | `…retryOptions.initialDelay`, `maxDelay` | `50ms`, `1s`, `2m`, `1h`, or a TimeSpan; anything else stops startup (`Composition/DistributedCache/DistributedCacheServiceRegistrationExtensions.cs:59-91`) |
| `DigestLifetimes:RetentionInDays` | 60 | 60 | `digestLifetimes.retentionInDays` | How long a digest that no longer runs is remembered; 0 keeps it for ever |
| `DigestLifetimes:RetentionRunIntervalInMinutes` | 60 | 60 | `digestLifetimes.retentionRunIntervalInMinutes` | — |

Evidence: `Application/History/VulnerabilityReportsHistory/Retention/RetentionOptions.cs:5-13`,
`Domain/History/VulnerabilityReportsHistory/ValueObjects/RetentionPolicy.cs:5-26`,
`Application/DigestLifetimes/Options/DigestLifetimeOptions.cs`.

### Scan on Demand

All keys are under `ScanOnDemand:`, and the chart values under `scanOnDemand` have the same names. The code defaults
equal `appsettings.json`. Evidence: `Application/ScanOnDemand/Options/ScanOnDemandOptions.cs:6-51`,
`values.yaml:210-229`.

| Key | Default | Meaning |
|-----|---------|---------|
| `Enabled` | false | Needs default-context mode, no file repository, and Redis. A failed startup check turns the feature off and records a reason |
| `NamespaceName` | `trivy-scans` | Created by the admin, not by the chart; reserved, so it never reaches the main pipeline |
| `ServiceAccountName` | "" | The scan pods' service account; empty means the namespace default |
| `ImagePullSecretName` | "" | Referenced by name, never read |
| `InitContainerImage`, `InitContainerCommand` | `registry.k8s.io/pause:3.10`, [] | Must block for ever, otherwise the scanned image runs |
| `PodTemplateFile` | "" | Optional bare Pod YAML, read once. No chart value |
| `AllowedReportTypes` | `VulnerabilityReport,ExposedSecretReport,SbomReport` | The ceiling for what a user can request |
| `RegistryAllowList`, `RegistryDenyList` | "", "" | Exact hosts or `*.suffix` patterns. An empty allow list allows every registry; the deny list wins |
| `ScanTimeoutSeconds`, `ReportsGracePeriodSeconds` | 900, 30 | No report by then: timed out. The wait for the other reports after the first one |
| `ResultTtlHours` | 168 | How long results are kept |
| `MaxConcurrentScans`, `MaxQueuedScans` | 3, 20 | A submit beyond the second is refused |
| `PollIntervalSeconds` | 5 | How often the runner looks; a submit wakes it earlier |

### Image updates

All keys are under `ImageUpdates:`, and the chart values under `imageUpdates` have the same names. The code defaults
equal `appsettings.json`, except the mapping `elastic`, which only `appsettings.json` has. Evidence:
`Application/ImageUpdates/Options/ImageUpdatesOptions.cs:6-62`, `values.yaml:127-146`.

| Key | Default | Meaning |
|-----|---------|---------|
| `Enabled` | true | Needs default-context mode, no file repository, and `VulnerabilityReport` enabled |
| `ProcessingIntervalInSeconds` | 60 | How often the due checks run |
| `TagDigestTtlInMinutes`, `FloatingTagDigestTtlInMinutes` | 360, 60 | How often a tag's digest is asked again; the second is for tags that are not versions (`latest`) |
| `TagListTtlInMinutes`, `ErrorTtlInMinutes` | 1440, 30 | The same for the tag list, and after an error |
| `RequestTimeoutInSeconds` | 30 | Per request |
| `MaxConcurrentRequests`, `MaxConcurrentRequestsPerRegistry` | 4, 2 | — |
| `MaxRequestsPerTick`, `MaxTagsPerRepository` | 200, 10000 | The request budget of one tick, and the cap on one tag list |
| `SubjectGraceInMinutes` | 120 | How long an image no longer seen keeps its result |
| `RegistryAllowList`, `RegistryDenyList` | "", "" | As for Scan on Demand; an empty allow list asks every registry the cluster uses |
| `CredentialsFolder` | "" | Docker config files with registry credentials. The chart sets `/opt/tod/creds` and mounts the secret `regcred` there, if it exists (`credentialsPath`, `credentialsSecretName`) |
| `MappingsFile` | "" | The mapping file, reloaded on change. The chart sets it from `registriesPath` |
| `RegistryMappings:<source>` | {} | Registry to ask instead, as `host[/path prefix]` |
| `RepositoryMappings:<name>:{Source,Target}` | `elastic`: `docker.elastic.co/*/*` → `docker.io/elastic/{2}` | Repository to ask instead, with wildcards; the most specific one wins |

### Enrichment, CVE and advisory details, end of life, GitHub

| Key | appsettings | Helm | Meaning |
|-----|-------------|------|---------|
| `CveEnrichment:Enabled` | true | `cveEnrichment.enabled` | Also needs default-context mode, no file repository, and a vulnerability report kind enabled |
| `CveEnrichment:HousekeepingIntervalInSeconds` | 300 | same name | — |
| `CveEnrichment:Kev:{Enabled,Url,ProcessingIntervalInSeconds,RefreshIntervalInMinutes,ErrorTtlInMinutes,RequestTimeoutInSeconds}` | true, CISA feed URL, 60, 360, 15, 60 | `cveEnrichment.kev.*` | Downloads the whole catalogue |
| `CveEnrichment:Epss:{Enabled,BaseUrl,ProcessingIntervalInSeconds,EntryTtlInMinutes,BatchSize,ErrorTtlInMinutes,RequestTimeoutInSeconds}` | true, `https://api.first.org/data/v1`, 60, 1440, 100, 15, 30 | `cveEnrichment.epss.*` | Per CVE, in batches |
| `CveEnrichment:Euvd:{Enabled,BaseUrl,ProcessingIntervalInSeconds,RefreshIntervalInMinutes,PageSize,ErrorTtlInMinutes,RequestTimeoutInSeconds}` | true, `https://euvdservices.enisa.europa.eu/api`, 60, 360, 100, 15, 30 | `cveEnrichment.euvd.*` | Page by page |
| `CveDetails:Enabled` | true | `cveDetails.enabled` | — |
| `CveDetails:Provider` | `CveOrg` | `cveDetails.provider` | `CveOrg` or `Nvd`; anything else stops startup (`Composition/CveDetails/CveDetailsServiceRegistrationExtensions.cs:150-152`) |
| `CveDetails:AllowAnyCve` | false | `cveDetails.allowAnyCve` (**true**) | true: any CVE id is proxied to the provider, not only those in the reports |
| `CveDetails:CveOrg:{BaseUrl,RequestTimeoutInSeconds}` | `https://cveawg.mitre.org/api/cve`, 30 | `cveDetails.cveOrg.*` | No API key |
| `CveDetails:Nvd:{BaseUrl,ApiKey,RequestTimeoutInSeconds}` | NVD 2.0 URL, "", 30 | `cveDetails.nvd.*`, with `existingSecret` and `existingSecretKey` for the key | Local rate limit: 5 requests per 30 s without a key, 50 with one |
| `AdvisoryDetails:Enabled` | true | `advisoryDetails.enabled` | Ids that are not CVEs, looked up at OSV.dev |
| `AdvisoryDetails:AllowAnyId` | false | `advisoryDetails.allowAnyId` | As `AllowAnyCve` |
| `AdvisoryDetails:Osv:{BaseUrl,RequestTimeoutInSeconds}` | `https://api.osv.dev/v1/vulns`, 30 | `advisoryDetails.osv.*` | — |
| `EndOfLife:Enabled` | true | `endOfLife.enabled` | Needs a vulnerability report kind enabled; has data only in default-context mode |
| `EndOfLife:{BaseUrl,ProcessingIntervalInSeconds,ProductTtlInMinutes,NotFoundTtlInMinutes,ErrorTtlInMinutes,RequestTimeoutInSeconds}` | `https://endoflife.date/api/v1`, 60, 1440, 1440, 15, 30 | `endOfLife.*` | — |
| `EndOfLife:ProductMappingsFile` | "" | none | Optional mapping file, reloaded on change |
| `EndOfLife:ProductMappings:<trivyOsFamily>` | in `endoflife.config.json` | none | Trivy OS family → endoflife.date product id |
| `GitHub:BaseTrivyDashboardRepoUrl`, `BaseTrivyOperatorRepoUrl` | GitHub API URLs | none | — |
| `GitHub:ServerCheckForUpdates` | true | `gitHub.serverCheckForUpdates` | In the composition the default is false |
| `GitHub:CheckForUpdatesIntervalInMinutes` | 360 | `gitHub.checkForUpdatesIntervalInMinutes` | — |

The other code defaults equal `appsettings.json`. Evidence: `Application/CveEnrichment/Options/CveEnrichmentOptions.cs`,
`Application/CveDetails/Options/`, `Application/AdvisoryDetails/Options/`,
`Application/EndOfLife/Options/EndOfLifeOptions.cs`, `Application/Releases/Options/ReleaseOptions.cs`.

### Observability and logging

| Key | appsettings | Code default | Helm | Meaning |
|-----|-------------|--------------|------|---------|
| `OpenTelemetry:Enabled` | **true** | **false** | `openTelemetry.enabled` (false) | Traces and metrics |
| `OpenTelemetry:OtelEndpoint` | "" | — | `openTelemetry.otelEndpoint` | OTLP export of both, when set |
| `OpenTelemetry:OtelProtocol` | `grpc` | `grpc` | `openTelemetry.otelProtocol` | Anything but `grpc` means HTTP (§4, item 4) |
| `OpenTelemetry:ConsoleEnabled` | false | false | `openTelemetry.consoleEnabled` | Console exporter |
| `OpenTelemetry:AspNetCoreInstrumentationEnabled`, `RuntimeInstrumentationEnabled` | true, true | false, false | same names | HTTP server and .NET runtime instruments |
| `OpenTelemetry:HistogramBoundsInMs` | [200,500,1000,5000] | same | none | Bucket bounds of **every** histogram (§4, item 5) |
| `OpenTelemetry:PrometheusExporterPort` | 8901 | no exporter | `openTelemetry.prometheusExporterPort` (**empty**) | Metrics port in Production; in Helm also the Service port and the scrape annotations |
| `Serilog:*` | `serilog.config.json` | — | `logging.level` sets `Serilog:MinimumLevel:Default`; the rest none | Console sink; a file sink is present but disabled (`Composition/serilog.config.json:17-26`) |
| `Logging:LogLevel:*` | Information, Warning | — | none | Inferred: no effect, because Serilog replaces the logger factory (`Composition/Program.cs:33-35`) |

Evidence: `Composition/Observability/ObservabilityServiceRegistrationExtensions.cs:31-153`.

---

## 3. Defaults that differ

The same key can have three defaults: in the code, in `appsettings.json`, and in the chart. The last two were compared
by script, on the rendered chart; the code was read. Every other key agrees.

| Key | Code | `appsettings.json` | Chart |
|-----|------|--------------------|-------|
| `Watchers:WatchTimeoutInSeconds` | 300 | 600 | 600 |
| `History:Retention:RunIntervalInMinutes` | 360 | 60 | 360 |
| `History:Retention:KeepDays` | 14 | 60 | 14 |
| `CveDetails:AllowAnyCve` | false | false | **true** |
| `OpenTelemetry:Enabled` | false | true | false |
| `OpenTelemetry:PrometheusExporterPort` | none | 8901 | empty |
| `OpenTelemetry:AspNetCoreInstrumentationEnabled`, `RuntimeInstrumentationEnabled` | false | true | true |
| `Watchers:ResourceListPageSizes:SbomReport` | none (100) | 20 | 20 |
| `ImageUpdates:RepositoryMappings:elastic` | none | set | from `appsettings.json` |
| `FileRepository:ClusterInfraAssessmentReportCrSubpath` | `cluster_infra_assessment_reports` | "" | "" |
| `FileRepository:ClusterComplianceReportCrSubpath` | "" | "" | `cluster_compliance_report` |
| `EnabledTrivyReports:<Kind>`, `Kubernetes:UseDefaultContext`, `History:Enabled`, `GitHub:ServerCheckForUpdates` | options class true, composition false | true | true |

The last row matters only without `appsettings.json`: the composition reads these keys with `GetValue<bool>`, which
answers false when a key is absent (`TrivyDashboardConfigurationReader.cs:66-78,101-102,110,122-123`).

---

## 4. Traps and inconsistencies

Listed for review; nothing here has been changed. Numbers in brackets are the risks of the
[map](existing-system-map.md).

1. **File repository through the chart: a random part of the report kinds is read** (risk 4). The key names in capitals
   fail a case-sensitive test, `EndsWith("Subpath", StringComparison.Ordinal)`
   (`TrivyDashboardConfigurationReader.cs:88`).
2. **A kubeconfig set through the chart is not found** (risk 2). The app logs a warning and uses its own pod's account.
3. **`openTelemetry.enabled: true` without a Prometheus port stops the app** (risk 1).
4. **OTLP over HTTP cannot work for both signals** (risk 18; inferred from the documented behaviour of the exporter).
   Traces and metrics get the same address (`ObservabilityServiceRegistrationExtensions.cs:76-88,117-129`). Over HTTP
   the exporter uses an address set in code as it is, without adding `/v1/traces` or `/v1/metrics`. *Failure:* a
   collector refuses one of the two, or both. gRPC is not affected.
5. **The histogram bounds make the HTTP durations useless.** The bounds 200, 500, 1000, and 5000 are meant as
   milliseconds, and are applied to every histogram
   (`ObservabilityServiceRegistrationExtensions.cs:50-53,108-115`). The app has no histogram of its own, and
   ASP.NET Core records durations in seconds (reproduced: a 300 ms request is recorded as 0.3). *Failure:* every
   request falls in the first bucket, so no percentile can be computed; only averages work (risk 18).
6. **`service.port` below 1024 breaks the deployment** (risk 5). The chart gives the same number to the container port
   and to `MAINAPPPORT` (rendered with 80). The app refuses it without a message and listens on 8900, so the probes on
   port 80 fail and the pod restarts for ever.
7. **`inMemoryCache.expireInMinutes` has no effect** (risk 5): it sets `InMemoryCache:ExpireInMinutes`, which 2.0 no
   longer reads.
8. **`Details` is supported but absent from `appsettings.json` and the chart** (risk 18).
9. **The static manifest still sets the 1.9 report switches**, `KUBERNETES__TRIVYUSE…`, which 2.0 ignores (risk 5).
10. **`EndOfLife` stays on but empty outside the default context** (risk 18).
