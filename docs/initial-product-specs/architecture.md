# Architecture

- **Commit:** d69abcc070be3e1a0b2a193f57d6730e97614e34 (branch `release/2.0.0`)
- **Date:** 2026-11-29
- **Status:** describes what exists. This is input data, not a spec, and it authorizes no work. Evidence, risks, and open
  questions are in [existing-system-map.md](existing-system-map.md). Paths are relative to
  `src/backend/TrivyOperator.Dashboard/` unless they start with `src/`, `deploy/`, `docs/`, or `build/`.

---

## 1. System context

```mermaid
flowchart LR
    user(["User (browser)"])
    idp(["OIDC identity provider<br/>(optional)"])
    prom(["Prometheus / OTLP collector<br/>(optional)"])

    subgraph cluster["Kubernetes cluster"]
        ingress["Ingress controller"]
        subgraph pod["Dashboard pod (1 replica)"]
            app["trivy-operator-dashboard<br/>ASP.NET Core + Angular SPA"]
            valkey[("Valkey sidecar<br/>127.0.0.1:6379")]
        end
        api["Kubernetes API server"]
        to["Trivy Operator"]
        crs[("aquasecurity.github.io<br/>report CRs")]
        scanns["Scan namespace<br/>(scan pods)"]
    end

    ext(["Public feeds:<br/>GitHub, endoflife.date, CISA KEV,<br/>FIRST EPSS, ENISA EUVD, CVE.org / NVD"])

    user -- HTTPS --> ingress --> app
    user -. sign-in redirects .-> idp
    app -. code exchange .-> idp
    app -- "list / watch" --> api
    api --- crs
    to -- writes --> crs
    to -- scans pods --> scanns
    app -- "create / delete pods<br/>(Scan on Demand)" --> api
    app <--> valkey
    app -- HTTPS --> ext
    prom -- "scrape :8901/metrics" --> app
```

What each element is, and the evidence:

| Element | What it is | Evidence |
|---------|------------|----------|
| The dashboard | Reads the Trivy Operator report CRs through the API server; it never talks to Trivy Operator directly | `deploy/helm/trivy-operator-dashboard/templates/clusterrole.yaml:6-12` |
| Valkey | Holds history, scan state, and the migration records only | `Composition/DistributedCache/DistributedCacheCompositionResolver.cs:9-11` |
| Scan on Demand | Creates pods whose image Trivy Operator then scans | `Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs:7-11` |
| Metrics port | Separate port 8901 | `Composition/TrivyOperatorDashboard/TrivyOperatorDashboardHostConfiguration.cs:28-39` |

---

## 2. Building blocks

```mermaid
flowchart TB
    subgraph spa["Angular SPA (src/frontend) - served from wwwroot"]
        pages["features/*<br/>report pages, home, history, scan on demand"]
        coreui["core/*<br/>init, interceptors, signalr, logging, state"]
        gen["src/api (generated from backend-api.yaml)"]
        pages --> coreui --> gen
    end

    subgraph backend["TrivyOperator.Dashboard (one .NET project)"]
        apil["Api<br/>controllers, hubs, health checks, JSON contexts"]
        appl["Application<br/>query services, event processors,<br/>hosted services, options"]
        doml["Domain<br/>reports, value objects, history,<br/>store abstractions"]
        infl["Infrastructure<br/>K8s watch, caches, Redis stores,<br/>HTTP clients, auth, web security"]
        comp["Composition<br/>composition root: mode resolvers,<br/>DI registration, startup checks"]
        apil --> appl --> doml
        infl --> appl
        infl --> doml
        comp -.registers.-> apil & appl & infl
    end

    gen -- "HTTP /api/*, SignalR /*-hub" --> apil
```

| Layer | Responsibility | Notes |
|-------|----------------|-------|
| Api | HTTP shape: routes, status codes, DTO serialization (source-generated JSON contexts), SignalR hubs, health checks | `Composition/Api/ApiServiceRegistrationExtensions.cs:159-193` |
| Application | Use cases: query services that build DTOs; event processors on the Kubernetes pipeline; background jobs; options | Depends on Domain abstractions |
| Domain | Immutable records for the 12 report kinds; image-centric merge rules; history snapshot model; store interfaces | `Domain/Trivy/Entities/*`, `Domain/Shared/Stores/Abstractions/*` |
| Infrastructure | Everything that touches the outside: Kubernetes client, watch sessions, in-memory and Redis stores, codecs, HTTP clients, OIDC, middleware | — |
| Composition | Reads configuration once, picks a mode per feature, registers real or `*Null*` implementations | `Composition/*/*CompositionResolver.cs` |

The layers are folders in one assembly, so their dependency direction is a convention; the compiler does not enforce it
(`TrivyOperator.Dashboard.csproj`).

---

## 3. Operating modes (composition)

Configuration picks the mode at startup:

```mermaid
flowchart TD
    start([startup: configuration read]) --> fr{"FileRepository:BasePath set?"}
    fr -- yes --> FRM["File repository mode<br/>reports read from JSON files on request<br/>expiring cache"]
    fr -- no --> dc{"Kubernetes:UseDefaultContext?"}
    dc -- "true (default)" --> DCM["Default-context mode<br/>watchers + event pipeline<br/>in-memory stores"]
    dc -- false --> MCM["Multi-context mode<br/>listed on request per X-Kubernetes-Context<br/>expiring cache"]

    DCM --> f1["Home, watcher state"]
    DCM --> f2{"History:Enabled and<br/>VulnerabilityReport enabled?"}
    f2 -- yes --> H["History (Redis)"]
    DCM --> f3{"ScanOnDemand:Enabled<br/>and startup checks pass?"}
    f3 -- yes --> S["Scan on Demand (Redis + pods)"]
    H & S --> R[("Redis/Valkey required<br/>startup waits up to ~60 s")]

    FRM & MCM --> none["No Home, History,<br/>Scan on Demand, watcher state"]
```

| Decision | Evidence |
|----------|----------|
| File repository vs Kubernetes | `Composition/Kubernetes/KubernetesCompositionResolver.cs:7-17` |
| Per-report mode, and per-report off switch (`EnabledTrivyReports:<Kind>`) | `Composition/Trivy/TrivyReportCompositionResolver.cs:7-36` |
| History | `Composition/History/HistoryCompositionResolver.cs:8-21` |
| Scan on Demand | `Composition/ScanOnDemand/ScanOnDemandCompositionResolver.cs:8-11`; `ScanOnDemandStartupChecks.cs:25` |
| Home | `Composition/Home/HomeServiceRegistrationExtensions.cs:24-31` |
| Redis required | `Composition/DistributedCache/DistributedCacheCompositionResolver.cs:9-11`; `DistributedCacheStartupChecks.cs:8-88` |

---

## 4. Startup sequence

```mermaid
sequenceDiagram
    autonumber
    participant P as Program.cs
    participant C as Configuration
    participant R as Redis/Valkey
    participant DI as Service container
    participant K as Kubernetes API
    participant H as Hosted services

    P->>C: appsettings.json, appsettings.{env}.json, serilog.config.json,<br/>env vars, endoflife.config.json (+ override file)
    P->>P: Serilog, then Kestrel (8900, 8901 in Production)
    opt History or Scan on Demand on
        P->>R: connect + PING, retry up to ~60 s (else startup fails)
    end
    P->>DI: API, auth (fail closed if misconfigured), OpenTelemetry,<br/>health, all feature services (by mode)
    P->>P: Build
    opt Scan on Demand on
        P->>K: reserve scan namespace, load pod template,<br/>SelfSubjectAccessReview (failure turns the feature off)
    end
    P->>R: run persistence migrations (failure stops startup)
    P->>P: middleware pipeline + endpoints
    P->>H: RunAsync - hosted services start
    H->>K: event pipelines start, then watchers:<br/>paged initial list, then watch
    H->>H: housekeeping, retention, enrichment, end-of-life, GitHub, scan runner timers
```

Evidence: `Program.cs:26-89`; `Composition/Configuration/TrivyDashboardConfigurationReader.cs:16-61`;
`Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:1-60`; `Composition/History/HistoryMigrationExtensions.cs:18-23`.

---

## 5. The default-context event pipeline

This is the core of the system: how a report CR becomes data that the UI can query.

```mermaid
flowchart LR
    subgraph watch["per report type x scope (cluster-wide or per namespace)"]
        ws["KubernetesWatchSession<br/>paged initial list, then watch<br/>(resourceVersion resume, jittered timeout)"]
    end
    ws --> pub["KubernetesEventPublisher<br/>namespace policy guard;<br/>CR -> domain report"]
    pub --> q[["Bounded channel<br/>Queues:Capacity = 100<br/>FullMode = Wait"]]
    q --> d["EventDispatcher<br/>one event at a time;<br/>Task.WhenAll over processors"]

    d --> dc["DetailsCollector<br/>(shared details)"]
    d --> sp["SlimProjectionProcessor<br/>-> ResourceStoreUpdater"]
    d --> m["EventPipelineMetricsProcessor"]
    d --> wsp["WatcherStateEventProcessor<br/>(watcher status, alerts)"]
    d --> hist["VulnerabilityReportsHistoryRefresher<br/>(VR only, Redis)"]
    d --> fv["FixedVersionHistoryCollector<br/>(VR, CVR - Redis)"]
    d --> eol["EolSubjectCollector, CVE subjects"]

    dc --> det[("Detail stores<br/>(in memory)")]
    sp --> slim[("Slim report store<br/>Brotli + MemoryPack<br/>(in memory)")]
    hist --> hq[["History queue"]] --> hm["History metrics processor"]

    slim & det --> hyd["HydratingResourceProvider<br/>slim + details -> full report"]
    hyd --> qs["Query services"] --> ctl["Controllers"]
```

The rules, with their evidence:

- **When data is cleared.** Data is dropped only on 410 Gone (re-list) or on stop. Any other failure keeps the data
  and the resourceVersion and retries with backoff. A failure in the middle of a paged list retries the same page
  when that is safe (`Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSession.cs:17-21,101-196,235-272`).
- **Backpressure.** A slow processor fills the channel, and the watcher then waits on `WriteAsync`
  (`Infrastructure/BackgroundQueues/BackgroundQueue.cs:14-49`).
- **Error isolation.** The dispatcher logs and drops processor exceptions per event (no retry, no dead letter);
  `VulnerabilityReportsHistoryRefresher` instead retries internally without a limit (map, risk 1)
  (`Application/Shared/EventPipeline/EventDispatchers/EventDispatcher.cs:57-85`).
- **Ordering.** The details must be stored before the slim report. That holds only because the in-memory processors
  complete synchronously (`Application/Shared/Details/KubernetesEventProcessors/DetailsCollector.cs:12`).
- **Watch scope.** There is one cluster-wide watcher per namespaced type, or one per type and namespace when
  `Kubernetes:NamespaceList` is set. Excluded and reserved namespaces are filtered on the server (field selector) and
  again in the publisher. The policy is fixed at startup
  (`Application/Kubernetes/EventPipeline/EventPipelineStarters/NamespacedWatchersStarter.cs`,
  `Application/Kubernetes/Namespaces/NamespacePolicy.cs:14-51`).
- **Initial-list throttle.** At most `Watchers:MaxConcurrentInitialLists` (2) initial lists run at once, across all
  types (`appsettings.json:69`).

### Memory model

```mermaid
flowchart TB
    cr["CR (e.g. VulnerabilityReport for workload W, container C, namespace N)"]
    cr --> dom["Domain report keyed by IMAGE DIGEST<br/>(vulnerability, SBOM, exposed secret)<br/>or by UID (the other kinds)"]
    dom -->|"MergeFrom: union of Occurrences<br/>newer scan wins"| entry
    subgraph entry["CacheEntry in ConcurrentDictionary&lt;ContextName, ConcurrentDictionary&lt;Key, CacheEntry&gt;&gt;"]
        sum["Entry: slim summary<br/>(occurrences, counters, refs)"]
        enc["EncodedDetails: byte[]<br/>Brotli + MemoryPack"]
    end
    dom -->|"vulnerability definitions,<br/>package vulnerabilities, checks"| dets[("Detail stores<br/>one copy per id,<br/>TouchedAt for housekeeping")]
```

Evidence: `Domain/Trivy/Entities/VulnerabilityReport.cs:22-59`;
`Infrastructure/Caching/InMemory/TrivyReports/InMemoryEntityCache.cs:37-41`; `InMemoryTrivyReportCache.cs:20-75`;
`Infrastructure/Caching/InMemory/Details/InMemoryDetailRepository.cs`;
`Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:119,193-251`.

- **Delete.** A delete removes one occurrence (by CR uid). The report is removed when its last occurrence goes
  (`InMemoryImageReportCache.cs:53-134`).
- **Detail housekeeping.** It removes a detail when no stored report references it and it has not been touched for
  `Details:GraceInHours` (default 1) (`Application/Shared/Details/Services/DetailsHousekeepingHostedService.cs`).

---

## 6. Request path (HTTP)

```mermaid
sequenceDiagram
    participant B as Browser (SPA)
    participant M as Middleware pipeline
    participant E as Endpoint
    participant Q as Query service
    participant S as Store / provider

    B->>M: GET ./api/vulnerability-reports<br/>(+ X-Kubernetes-Context in multi-context)
    Note over M: 1 SecurityHeaders<br/>2 ForwardedHeaders, PublicPathBase<br/>3 ExceptionHandler + HSTS (Production)<br/>4 StaticFiles (not index.html), MapStaticAssets<br/>5 Routing, CORS, SameOriginRequest (POST/PUT/PATCH/DELETE, WebSocket)<br/>6 Serilog request logging<br/>7 /metrics (Production: port 8901 only), Swagger (non-Production)<br/>8 Authentication, user log context, Authorization (only when enabled)
    M->>E: controller / hub / fallback index.html / healthz
    E->>Q: service call (scoped)
    Q->>S: GetResources / GetResourceSummaries
    S-->>Q: hydrated domain reports
    Q-->>E: DTOs
    E-->>B: JSON (ProblemDetails on error)
```

Evidence: `Composition/Api/ApiApplicationPipelineExtensions.cs:10-63`; `Program.cs:76-84`;
`Composition/Authentication/AuthenticationPipelineExtensions.cs:11-38`; `Composition/Api/ApiEndpointExtensions.cs:8-21`.

- `index.html` is served only by the fallback endpoint, so when authentication is on it needs a signed-in user. The
  JS and CSS bundles stay public (`ApiApplicationPipelineExtensions.cs:29-35`).
- In multi-context mode the provider lists the CRs for the requested context on a cache miss and caches them under a
  sliding expiry (`docs/work/feature-multi-context-notes.md:35-45`).

---

## 7. Real-time updates

```mermaid
sequenceDiagram
    participant W as Watcher state processor / scan runner
    participant A as AlertPublisher / ScanOnDemandHubNotifier
    participant HB as SignalR hub
    participant B as Browser (ResilientHubConnection)

    B->>HB: connect /alerts-hub (cookie if auth on)
    HB-->>B: ReceiveAddedAlert x N (replay of current alerts)
    W->>A: alert raised / cleared, scans changed
    A->>HB: Clients.All.SendAsync(...)
    HB-->>B: ReceiveAddedAlert / removal / ScansChanged
    Note over B,HB: session expiry closes the connection<br/>(CloseOnAuthenticationExpiration).<br/>401 on reconnect: stop, then redirect to sign-in
```

Evidence: `Api/Alerts/Hubs/AlertsHub.cs:3-16`; `Application/Alerts/Queries/Services/AlertPublisher.cs:20,35`;
`Api/ScanOnDemand/Hubs/ScanOnDemandHubNotifier.cs:16`; `Composition/Api/ApiEndpointExtensions.cs:11-18`;
`src/frontend/src/app/core/signalr/resilient-hub-connection.ts:8-20`.

---

## 8. Vulnerability report history

### Placement of a snapshot

```mermaid
flowchart TD
    ev["VR event (InitialAdded / Added / Modified)"] --> snap["ToSnapshot:<br/>CvesHash = SHA-256(CVE id | severity)<br/>VulnerabilitiesHash = SHA-256(fixed version, package, modified, score)"]
    snap --> idx["GetSnapshotIndexes(digest)<br/>(SCAN vr:{digest}:*)"]
    idx --> e{"no snapshots?"}
    e -- yes --> up1["Upsert as first snapshot (deltas 0)"]
    e -- no --> same{"latest has same CvesHash<br/>and VulnerabilitiesHash?"}
    same -- yes --> noop["nothing written"]
    same -- no --> place["SnapshotTimeline.Place by LastSeenAt"]
    place --> isnew{"new CvesHash?"}
    isnew -- yes --> ins["deltas vs previous;<br/>next neighbour recomputed;<br/>upsert"]
    isnew -- no --> moved{"position changed?"}
    moved -- no --> upd["recompute vs previous; upsert"]
    moved -- yes --> mv["old next recomputed vs old previous;<br/>moved snapshot rewritten at new position;<br/>new next recomputed"]
    ins & mv --> pub["publish recomputed or moved snapshots<br/>-> history metrics"]
```

Evidence: `Application/History/VulnerabilityReportsHistory/KubernetesEventProcessors/VulnerabilityReportsHistoryRefresher.cs:72-310`;
`Domain/History/VulnerabilityReportsHistory/Hashes/VulnerabilityHashExtensions.cs`;
`Domain/History/VulnerabilityReportsHistory/Services/SnapshotTimeline.cs`. The written rules are in
`docs/main-doc.md:87-160`; the map lists where the code and the doc differ (risks 2-6).

### Redis layout

```mermaid
flowchart LR
    subgraph keys["Redis keyspace"]
        vr["vr:{digest}:cvesHash<br/>HASH: metadata, firstSeenAt, lastSeenAt,<br/>cvesDeltas, vulnerabilities, codec"]
        dg["vr:digests<br/>SET"]
        fs["vr:digests:firstSeenAt<br/>HASH digest -> time"]
        fv["fv:{vulnId,package}<br/>HASH fixedVersion, at, touchedAt, entries"]
        fvc["fv:changes<br/>ZSET"]
        sod["sod:*<br/>scans + results (TTL)"]
        mig["persistence:migrations"]
    end
```

Evidence: `Infrastructure/History/Stores/DistributedCacheKeyExtensions.cs:17-43`;
`DistributedCacheFixedVersionHistoryStore.cs:29-38`; `Infrastructure/ScanOnDemand/Stores/ScanOnDemandKeys.cs:12`;
`Infrastructure/History/Migrations/Migrator/PersistenceMigrationHistoryStore.cs:13`.

- **Retention:** a timer (`History:Retention:RunIntervalInMinutes`) applies `KeepDays` and `KeepLast` per digest,
  four digests in parallel
  (`Application/History/VulnerabilityReportsHistory/Retention/VulnerabilityReportsHistoryRetentionTimedHostedService.cs:80-127`).
- **Migration V2:** moved history from a per-namespace layout to the per-digest layout above. It runs in three
  phases: discover, merge, then delete the old keys
  (`Infrastructure/History/Migrations/VulnerabilityReportsHistoryV2Migration.cs:44-155`).

---

## 9. Scan on Demand

```mermaid
stateDiagram-v2
    [*] --> Pending: POST /api/scan-on-demand/scans<br/>(validated, stored, runner woken)
    Pending --> Running: pod created<br/>(while running < MaxConcurrentScans)
    Pending --> Failed: pod creation refused
    Pending --> Cancelled: cancel requested
    Running --> Completed: all requested reports arrived<br/>or grace period after the first one
    Running --> Failed: pod gone or failed
    Running --> TimedOut: nothing after ScanTimeoutSeconds
    Running --> Cancelled: cancel requested (pod deleted)
    Completed --> [*]: result stored per digest (TTL ResultTtlHours)
    Failed --> [*]
    TimedOut --> [*]
    Cancelled --> [*]
```

```mermaid
sequenceDiagram
    participant U as User
    participant API as ScanOnDemandController
    participant St as Redis (sod:*)
    participant Run as OnDemandScanRunner (hosted)
    participant K as Kubernetes API
    participant TO as Trivy Operator

    U->>API: POST scans {image, reportTypes}
    API->>API: ScanRequestValidator (parse image, registry allow/deny, report types)
    API->>St: save Pending, wake runner
    Run->>St: read scans (every PollIntervalSeconds or on wake)
    Run->>K: create pod in scan namespace:<br/>init container "pause" (never ends), target = image,<br/>no SA token, activeDeadlineSeconds
    TO->>K: scans the pod's image, writes report CRs
    Run->>K: read reports labelled for the pod
    Run->>St: save result per digest, mark Completed
    Run->>K: delete pod
    Run-->>U: ScansChanged (SignalR)
```

Evidence: `Domain/ScanOnDemand/Entities/OnDemandScan.cs`;
`Application/ScanOnDemand/HostedServices/OnDemandScanRunnerHostedService.cs:17-26`;
`Application/ScanOnDemand/Services/ScanRequestValidator.cs`; `Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs`;
`docs/work/scan-on-demand.md:5-28`.

A cleanup step at startup and every 10 minutes deletes scan pods whose scan is no longer running
(`OnDemandScanRunnerHostedService.cs:25`).

---

## 10. Authentication (when enabled)

```mermaid
sequenceDiagram
    participant B as Browser
    participant D as Dashboard
    participant I as Identity provider

    B->>D: GET ./api/... (no cookie)
    D-->>B: 401 (API calls are never redirected)
    B->>D: GET auth/login?returnUrl=~/page (SessionRedirectService)
    D-->>B: 302 to IdP (code + PKCE, state, nonce)
    B->>I: authenticate
    I-->>B: form_post (Production) / query (dev) to /signin-oidc
    B->>D: POST /signin-oidc (exempt from same-origin check, exact path)
    D->>I: token request (client secret)
    I-->>D: id token
    D->>D: ticket -> InMemoryTicketStore (key = random 256-bit)<br/>idle 60 min sliding, absolute 12 h
    D-->>B: Set-Cookie __Host-tod-auth (HttpOnly, Lax, Secure), 302 to returnUrl (local only)
```

Evidence: `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:26-223`;
`Api/Authentication/Controllers/AuthenticationController.cs:22-37`; `Infrastructure/Authentication/InMemoryTicketStore.cs:12-21`;
`Infrastructure/WebSecurity/SameOriginRequestMiddleware.cs:1-15`; `src/frontend/src/app/core/services/session-redirect.service.ts`.

There is no authorization beyond "signed in" (`docs/work/oidc-authentication.md:468`).

---

## 11. Deployment view (Helm defaults)

```mermaid
flowchart TB
    subgraph ns["release namespace"]
        ing["Ingress (className nginx)<br/>host chart-example.local"]
        svc["Service ClusterIP<br/>8900 http (+ 8901 metrics if set)"]
        subgraph dep["Deployment - replicas 1, strategy Recreate"]
            subgraph p["Pod (fsGroup 1000)"]
                c1["dashboard container<br/>uid 1000, read-only root, drop ALL"]
                c2["distributed-cache (valkey 7.2)<br/>--bind 127.0.0.1 --save 60 100"]
            end
        end
        v1[("emptyDir /tmp 1Gi")]
        v2[("emptyDir /data-protection-keys 10Mi")]
        v3[("PVC dc-data 10Gi<br/>storageClass managed-csi-premium")]
        sec["Secret: DC_CONN_STRING,<br/>OIDC_CLIENT_SECRET"]
        sa["ServiceAccount"]
    end
    cr["ClusterRole + Binding:<br/>namespaces, aquasecurity.github.io/* get/watch/list"]

    ing --> svc --> c1
    c1 --- v1 & v2
    c2 --- v3
    c1 -. env .- sec
    p -. uses .- sa
    sa -. bound .- cr
```

Evidence: `deploy/helm/trivy-operator-dashboard/templates/deployment.yaml:1-300`; `values.yaml:45-72,128-185`;
`templates/clusterrole.yaml`; `templates/secret.yaml`. Deployment details are in [kubernetes.md](kubernetes.md).

---

## 12. Cross-cutting concerns

| Concern | How | Evidence |
|---------|-----|----------|
| Configuration | `IConfiguration`, then strongly typed options (`Configure<T>` / `AddOptions<T>().Bind`); some features validate at startup | [configuration.md](configuration.md) |
| Logging | Serilog to the console; request logging enriched with the authenticated user | `Composition/Configuration/TrivyOperatorDashboardLogging.cs`; `ApiApplicationPipelineExtensions.cs:44-62` |
| Metrics and traces | OpenTelemetry (ASP.NET Core, HTTP, runtime); Prometheus pull or OTLP push | `Composition/Observability/ObservabilityServiceRegistrationExtensions.cs` |
| Health | Liveness: watcher staleness. Readiness: always healthy (stub) | `Api/Kubernetes/HealthChecks/*` |
| Job status | Each background job registers, then reports Started, Succeeded, Failed, or Skipped; the UI shows it on watcher status | `Application/Shared/Jobs/*` |
| Resilience | Kubernetes: classified failures, backoff, Red state, recreation. Redis: 5 retries with jitter. HTTP: per-feed error TTLs; no Polly | `Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/Failures/*`; `Infrastructure/Caching/Distributed/DistributedCacheExecutor.cs` |
| Serialization | System.Text.Json source-generated contexts per API area; MemoryPack and JSON codecs for caches | `ApiServiceRegistrationExtensions.cs:159-193`; `Infrastructure/Caching/CacheEntityCodec/*` |
| Concurrency | Lock-free compare-and-swap on concurrent dictionaries; one table build at a time on Home; optimistic Redis transactions | `InMemoryTrivyReportCache.cs`; `ActiveVulnerabilityTableCache.cs`; `DistributedCacheVulnerabilityReportsHistoryStore.cs:221-259` |
| Single instance | Assumed by sessions, the scan runner, the migrator, and all in-memory state | map, Components |
