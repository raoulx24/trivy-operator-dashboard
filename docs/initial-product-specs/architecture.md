# Architecture

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25
- **Status:** describes what exists; it authorizes no work. Evidence, risks, and open questions are in
  [existing-system-map.md](existing-system-map.md). The short paths are explained in [README.md](README.md).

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

    ext(["Public feeds:<br/>GitHub, endoflife.date, CISA KEV,<br/>FIRST EPSS, ENISA EUVD, CVE.org / NVD, OSV.dev"])
    reg(["Image registries<br/>of the running images"])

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
    app -- "HTTPS: tags, digests" --> reg
    prom -- "scrape :8901/metrics" --> app
```

| Element | What it is | Evidence |
|---------|------------|----------|
| The dashboard | Reads the Trivy Operator report CRs through the API server; it never talks to Trivy Operator directly | `templates/clusterrole.yaml:6-12` |
| Valkey | Holds the report history, the fixed-version history, the digest lifetimes, the on-demand scans, and the migration records. Required when History or Scan on Demand is on | `Composition/DistributedCache/DistributedCacheCompositionResolver.cs:8-11` |
| Scan on Demand | Creates pods whose image Trivy Operator then scans | `Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs:8-12` |
| Image registries | Asked whether a running tag moved, and which newer tags exist | `Application/ImageUpdates/Services/ImageUpdatesTimedHostedService.cs:19-36` |
| Metrics port | Separate port 8901, when a Prometheus port is set | `Composition/TrivyOperatorDashboard/TrivyOperatorDashboardHostConfiguration.cs:20-37` |

---

## 2. Building blocks

```mermaid
flowchart TB
    subgraph spa["Angular SPA (src/frontend) - served from wwwroot"]
        pages["features/*<br/>report pages, home, history,<br/>scan on demand, image updates"]
        coreui["core/*<br/>init, interceptors, signalr, logging, state, persistence"]
        gen["src/api (generated from backend-api.yaml)"]
        pages --> coreui --> gen
    end

    subgraph backend["src/backend - five projects, one executable"]
        apil["Api<br/>controllers, hubs, health checks, JSON contexts"]
        appl["Application<br/>query services, event processors,<br/>hosted services, options"]
        doml["Domain<br/>reports, value objects, history,<br/>store abstractions"]
        infl["Infrastructure<br/>K8s watch, caches, Redis stores,<br/>HTTP clients, auth, web security"]
        comp["Composition (the executable)<br/>composition root: mode resolvers,<br/>DI registration, startup checks"]
        apil --> appl --> doml
        infl --> appl
        infl --> doml
        comp -.registers.-> apil & appl & infl
    end

    gen -- "HTTP /api/*, SignalR /*-hub" --> apil
```

| Project | Responsibility | Notes |
|---------|----------------|-------|
| Api | HTTP shape: routes, status codes, SignalR hubs, health checks, source-generated JSON contexts | The 30 contexts are registered in `Composition/Api/ApiServiceRegistrationExtensions.cs:168-204`, but behind the default resolver, so they are never used (map, risk 18) |
| Application | Use cases: query services that build DTOs, event processors of the Kubernetes pipeline, background jobs, options | Depends on Domain only |
| Domain | Immutable records for the 12 report kinds, image-centric merge rules, the history snapshot model, store interfaces | References nothing |
| Infrastructure | Everything that touches the outside: Kubernetes client, watch sessions, in-memory and Redis stores, codecs, HTTP clients, OIDC, middleware | — |
| Composition | Reads the configuration once, picks a mode per feature, registers real or `*Null*` implementations | One `*CompositionResolver` per feature |

The projects reference each other only in the directions shown, so the compiler enforces the layering
(`src/backend/TrivyOperator.Dashboard.sln`). Until 2026-12-01 (commit `7bbc6e4b`) the layers were folders of one
project.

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

    DCM --> f1["Home, watcher state,<br/>vulnerability overview,<br/>CVE enrichment, end of life,<br/>image updates"]
    DCM --> f2{"History:Enabled and<br/>VulnerabilityReport enabled?"}
    f2 -- yes --> H["History,<br/>fixed-version history"]
    DCM --> f3{"ScanOnDemand:Enabled<br/>and startup checks pass?"}
    f3 -- yes --> S["Scan on Demand"]
    H & S --> R[("Redis/Valkey required<br/>startup waits up to ~60 s")]
    R --> D["Digest lifetimes<br/>(VulnerabilityReport enabled)"]

    FRM & MCM --> some["Report pages, image overview,<br/>CVE and advisory details"]
```

| Decision | Evidence |
|----------|----------|
| File repository or Kubernetes | `Composition/Kubernetes/KubernetesCompositionResolver.cs:7-16` |
| Per-report mode, and per-report off switch (`EnabledTrivyReports:<Kind>`) | `Composition/Trivy/TrivyReportCompositionResolver.cs:7-33` |
| History | `Composition/History/HistoryCompositionResolver.cs:8-21` |
| Digest lifetimes: only with a Redis that another feature already requires | `Composition/DigestLifetimes/DigestLifetimeCompositionResolver.cs:9-20` |
| Scan on Demand | `Composition/ScanOnDemand/ScanOnDemandCompositionResolver.cs:7-10`; `ScanOnDemandStartupChecks.cs:23-92` |
| Image updates, CVE enrichment | `Composition/ImageUpdates/ImageUpdatesCompositionResolver.cs:8-24`; `Composition/CveEnrichment/CveEnrichmentCompositionResolver.cs:7-24` |
| CVE and advisory details in every mode | `Composition/CveDetails/CveDetailsCompositionResolver.cs:7-30`; `Composition/AdvisoryDetails/AdvisoryDetailsCompositionResolver.cs:7-30` |
| End of life: on in every mode, but only the default context gives it data | `Composition/EndOfLife/EndOfLifeCompositionResolver.cs:7-17`; `Application/EndOfLife/KubernetesEventProcessors/EolSubjectCollector.cs:11-18` |
| Home, vulnerability overview | `Composition/Home/HomeServiceRegistrationExtensions.cs:19-35`; `Composition/VulnerabilityOverview/VulnerabilityOverviewServiceRegistrationExtensions.cs:24-42` |
| Redis required | `Composition/DistributedCache/DistributedCacheCompositionResolver.cs:8-11`; `DistributedCacheStartupChecks.cs:8-97` |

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

    P->>C: appsettings.json, appsettings.{env}.json, serilog.config.json,<br/>env vars, endoflife.config.json, optional mapping files
    P->>P: Serilog, then Kestrel (8900, and 8901 in Production)
    opt History or Scan on Demand on
        P->>R: connect + PING, retry up to ~60 s (else startup fails)
    end
    P->>DI: API, auth (fail closed if misconfigured), OpenTelemetry,<br/>health, all feature services (by mode)
    P->>P: Build
    opt Scan on Demand on
        P->>K: reserve scan namespace, load pod template,<br/>SelfSubjectAccessReview (failure turns the feature off)
    end
    opt Redis in use
        P->>R: run persistence migrations (failure stops startup)
    end
    P->>P: middleware pipeline + endpoints
    P->>H: RunAsync - hosted services start
    H->>K: event pipelines start, then watchers:<br/>paged initial list, then watch
    H->>H: housekeeping, retention, enrichment, end-of-life,<br/>image updates, GitHub, scan runner timers
```

Evidence: `Composition/Program.cs:26-88`; `Composition/Configuration/TrivyDashboardConfigurationReader.cs:12-64`;
`Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:23-92`;
`Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:12-80`.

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
    q --> d["EventDispatcher<br/>one event at a time;<br/>stage after stage"]

    subgraph s10["stage 10: details"]
        dc["DetailsCollector subclasses<br/>(vulnerability data, checks, SBOM purls)"]
    end
    subgraph s50["stage 50: everything else, in parallel"]
        sp["SlimProjectionProcessor<br/>-> ResourceStoreUpdater"]
        m["EventPipelineMetricsProcessor"]
        wsp["WatcherStateEventProcessor,<br/>WatcherStateAlertRefresh"]
        hist["VulnerabilityReportsHistoryRefresher<br/>(VR only, Redis)"]
        fv["FixedVersionHistoryCollector<br/>(VR, CVR - Redis)"]
        dl["DigestLifetimeCollector<br/>(VR only, Redis)"]
        eol["EolSubjectCollector<br/>(VR, CVR)"]
    end

    d --> s10 --> s50

    dc --> det[("Detail stores<br/>(in memory)")]
    sp --> slim[("Slim report store<br/>Brotli + MemoryPack<br/>(in memory)")]
    hist --> hq[["History queue"]] --> hm["History metrics processor"]

    slim & det --> hyd["HydratingResourceProvider<br/>slim + details -> full report"]
    hyd --> qs["Query services"] --> ctl["Controllers"]
```

The rules, with their evidence:

- **When data is cleared.** Only on 410 Gone (re-list) or on stop. Any other failure keeps the data and the
  resourceVersion, and retries with backoff. A failure in the middle of a paged list retries the same page when that is
  safe; otherwise the partial list is dropped first
  (`Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSession.cs:18-23,104-203,241-274`).
  In that last case the list can start again for ever (map, risk 6).
- **Backpressure.** A slow processor fills the channel, and the watcher then waits on `WriteAsync`
  (`Infrastructure/BackgroundQueues/BackgroundQueue.cs:14-46`).
- **Ordering.** Stages run one after the other, so the details are stored before the slim report that refers to them.
  Inside a stage the processors run in parallel
  (`Application/Shared/EventPipeline/EventProcessors/Abstractions/EventProcessorPriorities.cs:8-11`,
  `Application/Shared/EventPipeline/EventDispatchers/EventDispatcher.cs:14-17,82-94`).
- **Error isolation.** The dispatcher logs the exceptions of every processor and goes on: no retry, no dead letter
  (`EventDispatcher.cs:90-124`). `VulnerabilityReportsHistoryRefresher` retries inside, without a limit, and holds back
  the next events meanwhile (map, risk 7).
- **Watch scope.** One cluster-wide watcher per namespaced type, or one per type and namespace when
  `Kubernetes:NamespaceList` is set. Excluded and reserved namespaces are filtered on the server (field selector) and
  again in the publisher. The policy is fixed at startup
  (`Application/Kubernetes/EventPipeline/EventPipelineStarters/NamespacedWatchersStarter.cs:10-58`,
  `Application/Kubernetes/Namespaces/NamespacePolicy.cs:14-50`).
- **Initial-list throttle.** At most `Watchers:MaxConcurrentInitialLists` (2) initial lists run at once, across all
  types (`Composition/appsettings.json:69`).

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

Evidence: `Domain/Trivy/Entities/VulnerabilityReport.cs:20-51`;
`Infrastructure/Caching/InMemory/TrivyReports/InMemoryEntityCache.cs:26-41`; `InMemoryTrivyReportCache.cs:20-80`;
`Infrastructure/Caching/InMemory/Details/InMemoryDetailRepository.cs`;
`Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:120,211-269`.

- **Moved report.** Trivy Operator can overwrite a report in place when an image changes. The CR then keeps its uid but
  has another digest; the store removes that uid from every other digest before it adds the report
  (`Infrastructure/Caching/InMemory/TrivyReports/InMemoryImageReportCache.cs:20-46`).
- **Delete.** Removes one occurrence, by CR uid. The report goes when its last occurrence goes (lines 79-153).
- **Detail housekeeping.** Removes a detail when no stored report references it and it was not touched for
  `Details:GraceInHours` (default 1) (`Application/Shared/Details/Services/DetailsHousekeepingHostedService.cs:14-19`).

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
    Note over M: 1 SecurityHeaders<br/>2 ForwardedHeaders, PublicPathBase<br/>3 ExceptionHandler + HSTS (Production)<br/>4 PrecompressedStaticFiles, StaticFiles (not index.html)<br/>5 Routing, CORS, SameOriginRequest (POST/PUT/PATCH/DELETE, WebSocket)<br/>6 Serilog request logging<br/>7 /metrics (Production: metrics port only), Swagger (non-Production)<br/>8 Authentication, user log context, Authorization (only when enabled)
    M->>E: controller / hub / fallback index.html / healthz
    E->>Q: service call (scoped)
    Q->>S: GetResources / GetResourceSummaries
    S-->>Q: hydrated domain reports
    Q-->>E: DTOs
    E-->>B: JSON (ProblemDetails on error)
```

Evidence: `Composition/Api/ApiApplicationPipelineExtensions.cs:12-69`; `Composition/Program.cs:74-83`;
`Composition/Authentication/AuthenticationPipelineExtensions.cs:11-39`; `Composition/Api/ApiEndpointExtensions.cs:8-19`.

- **`index.html`** is served only by the fallback endpoint, so with authentication on it needs a signed-in user. The JS
  and CSS bundles stay public (`Composition/Api/ApiApplicationPipelineExtensions.cs:30-42`).
- **Bundles** are served from the `.br` and `.gz` copies made at build time. Hashed files are cached for 30 days, other
  assets are checked on each use, and the page itself is never stored (`ApiApplicationPipelineExtensions.cs:97-137`).
- **Swagger and metrics** are middleware in front of authentication, so they stay anonymous
  (`Composition/Program.cs:76-79`).
- **In multi-context mode** the provider lists the CRs of the requested context on a cache miss, and keeps them until 10
  idle minutes or 30 minutes of age (`docs/work/feature-multi-context-notes.md:35-45`,
  `Composition/appsettings.json:134-155`).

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

Evidence: `Api/Alerts/Hubs/AlertsHub.cs:9-19`; `Api/Alerts/Publishers/AlertPublisher.cs:21,36`;
`Api/ScanOnDemand/Hubs/ScanOnDemandHubNotifier.cs:16`; `Composition/Api/ApiEndpointExtensions.cs:14-16`;
`core/signalr/resilient-hub-connection.ts:8-35`.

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
    same -- yes --> touch["lastSeenAt and metadata move forward<br/>(ignored when not newer)"]
    same -- no --> older{"known CvesHash, and the report<br/>is not newer than it?"}
    older -- yes --> skip["ignored"]
    older -- no --> place["SnapshotTimeline.Place by LastSeenAt"]
    place --> isnew{"new CvesHash?"}
    isnew -- yes --> ins["deltas vs previous;<br/>next neighbour's deltas recomputed;<br/>upsert"]
    isnew -- no --> moved{"position changed?"}
    moved -- no --> upd["content replaced; upsert"]
    moved -- yes --> mv["old next recomputed vs old previous;<br/>new next recomputed;<br/>moved snapshot rewritten last"]
    ins --> pub["publish the snapshot<br/>-> history metrics"]
    mv -- "now the latest" --> pub
```

Evidence: `VulnerabilityReportsHistoryRefresher.cs:61-372`;
`Domain/History/VulnerabilityReportsHistory/Hashes/VulnerabilityHashExtensions.cs:11-47`;
`Domain/History/VulnerabilityReportsHistory/Services/SnapshotTimeline.cs:7-52`. The written rules are in
`docs/main-doc.md:87-160`; where the code and that text differ is in the map (risk 19).

The scope of a timeline is the image digest. The namespaces where the image ran are a merged set in the metadata of
each snapshot (`Domain/History/VulnerabilityReportsHistory/ValueObjects/SnapshotKey.cs:5`).

### Redis layout

```mermaid
flowchart LR
    subgraph keys["Redis keyspace"]
        vr["vr:{digest}:cvesHash<br/>HASH: metadata, firstSeenAt, lastSeenAt,<br/>cvesDeltas, vulnerabilities, codec"]
        dg["vr:digests<br/>SET"]
        fv["fv:{vulnId|package}<br/>HASH: fixed version, moments, entries"]
        fvc["fv:changes ZSET<br/>fv:startedAt"]
        dl["dl:digests<br/>HASH digest -> JSON"]
        sod["sod:*<br/>scans + results (TTL)"]
        mig["persistence:migrations"]
    end
```

Evidence: `Infrastructure/History/Stores/DistributedCacheKeyExtensions.cs:10-41`;
`DistributedCacheFixedVersionHistoryStore.cs:15-40`;
`Infrastructure/DigestLifetimes/Stores/DistributedCacheDigestLifetimeStore.cs:16-25`;
`Infrastructure/ScanOnDemand/Stores/ScanOnDemandKeys.cs:10-26`;
`Infrastructure/History/Migrations/Migrator/PersistenceMigrationHistoryStore.cs:13`.

- **Retention:** a timer (`History:Retention:RunIntervalInMinutes`) applies the rules per digest, four digests in
  parallel. A digest that no current report has, last seen more than `DeleteStaleImagesAfterDays` ago, loses its whole
  history; that rule runs only while every vulnerability report watcher is green. Of the others, everything newer than
  `KeepDays` stays, and at least `KeepLast` snapshots
  (`VulnerabilityReportsHistoryRetentionTimedHostedService.cs:113-198`,
  `Domain/History/VulnerabilityReportsHistory/Services/VulnerabilityReportsHistoryRetentionService.cs:28-84`).
- **Migrations:** `VulnerabilityReportsHistoryV2Migration` moved the history from a per-namespace to the per-digest
  layout, in three phases: discover, merge, then delete the old keys
  (`Infrastructure/History/Migrations/VulnerabilityReportsHistoryV2Migration.cs:45-147`). `DigestLifetimeV1Migration`
  then builds the digest lifetimes from it
  (`Infrastructure/DigestLifetimes/Migrations/DigestLifetimeV1Migration.cs:16-37`).

---

## 9. Image updates and digest lifetimes

```mermaid
flowchart LR
    slim[("Slim vulnerability reports")] --> subj["Subjects:<br/>running image, tag, digest"]
    subj --> ex{"allow / deny list,<br/>digest-only, pre-release"}
    ex -- excluded --> res
    ex -- included --> a["Check A<br/>HEAD of the tag:<br/>which digest upstream?"]
    a --> ix["Index of a tag whose digest differs:<br/>is it the same build?"]
    ix --> b["Check B<br/>tag list of the repository:<br/>newer versions?"]
    b --> res["Results per subject<br/>(in memory)"]
    res --> page["Image Updates page, Home"]
    res --> reg["DigestLifetimeRegistryProcessor"]
    vr["VR events"] --> col["DigestLifetimeCollector"]
    reg --> dl[("dl:digests<br/>(Redis)")]
    col --> dl
    dl --> cons["Home, image overview,<br/>tag builds"]
```

- **Schedule.** One tick per minute; each tag and tag list has its own TTL (6 hours for a version tag, 1 hour for a
  floating tag, 1 day for a tag list), with ±10% jitter
  (`Application/ImageUpdates/Services/ImageUpdatesTimedHostedService.cs:19-36`,
  `Composition/appsettings.json:172-195`).
- **Budget.** At most 200 requests start per tick, 4 in parallel and 2 per registry host. A host that answers with a
  rate limit is skipped until its `Retry-After` (`ImageUpdatesTimedHostedService.cs:31-36`).
- **Storage.** The results live in memory and are rebuilt after a restart. The digest lifetimes live in Redis, and exist
  only when History or Scan on Demand already needs it
  (`Composition/DigestLifetimes/DigestLifetimeCompositionResolver.cs:9-20`).
- **Digest lifetimes** record when each digest and tag was seen in the cluster (from the reports) and in the registry
  (from check A). They are read by Home, the image overview, and the tag-builds view
  (`Application/ImageOverview/Queries/Services/ImageOverviewService.cs:157`,
  `Application/ImageUpdates/Queries/Services/ImageUpdatesService.cs:27`). They are removed after 60 days without a
  sighting, never while the digest runs
  (`Application/DigestLifetimes/Services/DigestLifetimeRetentionTimedHostedService.cs:14-19,85-100`).

---

## 10. Scan on Demand

```mermaid
stateDiagram-v2
    [*] --> Pending: POST /api/scan-on-demand/scans<br/>(validated, stored, runner woken)
    Pending --> Running: pod created<br/>(while running < MaxConcurrentScans)
    Pending --> Failed: pod refused, or not created<br/>within ScanTimeoutSeconds
    Pending --> Cancelled: cancel requested
    Running --> Completed: all requested reports arrived,<br/>or the grace period after the first one ended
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

Evidence: `Domain/ScanOnDemand/Entities/OnDemandScan.cs:37-103`;
`Application/ScanOnDemand/HostedServices/OnDemandScanRunnerHostedService.cs:17-26,138-340`;
`Application/ScanOnDemand/Services/ScanRequestValidator.cs:45-88`;
`Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs:18-92`; `docs/work/scan-on-demand.md:5-28`.

- **One result per digest.** A completed scan replaces the earlier result of the same digest, and the earlier completed
  scans of that digest are deleted (`OnDemandScanRunnerHostedService.cs:325-367`).
- **Cleanup.** At startup and every 10 minutes, scan pods whose scan is no longer running are deleted (line 25).

---

## 11. Authentication (when enabled)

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

Evidence: `Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:25-229`;
`Api/Authentication/Controllers/AuthenticationController.cs:22-41`;
`Infrastructure/Authentication/InMemoryTicketStore.cs:12-51`;
`Infrastructure/WebSecurity/SameOriginRequestMiddleware.cs:8-19`; `core/services/session-redirect.service.ts:16-40`.

There is no authorization beyond "signed in" (`docs/work/oidc-authentication.md:468`).

---

## 12. Deployment view (Helm defaults)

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
        cm["ConfigMap registries:<br/>mappings.json"]
        rc["Secret regcred<br/>(optional, not created by the chart)"]
        sec["Secret: DC_CONN_STRING,<br/>OIDC_CLIENT_SECRET"]
        sa["ServiceAccount"]
    end
    cr["ClusterRole + Binding:<br/>namespaces, aquasecurity.github.io/* get/watch/list"]
    role["Role + Binding in the scan namespace:<br/>pods create/get/list/delete<br/>(only with Scan on Demand)"]

    ing --> svc --> c1
    c1 --- v1 & v2 & cm & rc
    c2 --- v3
    c1 -. env .- sec
    p -. uses .- sa
    sa -. bound .- cr & role
```

Evidence: `templates/deployment.yaml:8-13,410-497`; `values.yaml:49-77,264-317`; `templates/clusterrole.yaml:6-12`;
`templates/role-scan-on-demand.yaml:1-30`; `templates/secret.yaml:7-13`. Details are in [kubernetes.md](kubernetes.md).

---

## 13. Cross-cutting concerns

| Concern | How | Evidence |
|---------|-----|----------|
| Configuration | `IConfiguration`, then strongly typed options; some features validate at startup | [configuration.md](configuration.md) |
| Logging | Serilog to the console; request lines carry the authenticated user | `Composition/Configuration/TrivyOperatorDashboardLogging.cs`; `Composition/Api/ApiApplicationPipelineExtensions.cs:51-68` |
| Metrics and traces | OpenTelemetry (ASP.NET Core, HTTP, runtime); Prometheus pull or OTLP push | `Composition/Observability/ObservabilityServiceRegistrationExtensions.cs:37-154` |
| Health | Liveness: watcher staleness. Readiness: always healthy (stub) | `Api/Kubernetes/HealthChecks/WatchersLivenessHealthCheck.cs:15-30`; `WatchersReadinessHealthCheck.cs:11` |
| Job status | Each background job registers, then reports Started, Succeeded, Failed, or Skipped; the home page shows it | `Application/Shared/Jobs/` |
| Resilience | Kubernetes: classified failures, backoff, Red state, recreation. Redis: 5 retries with jitter. HTTP: per-feed error TTLs; no Polly | `Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/Failures/WatchRetryPolicy.cs:10-59`; `Infrastructure/Caching/Distributed/DistributedCacheExecutor.cs:20-77` |
| Serialization | API: System.Text.Json through reflection; the source-generated contexts are registered but never used (map, risk 18). Caches: MemoryPack and JSON codecs | `Composition/Api/ApiServiceRegistrationExtensions.cs:168-204`; `Infrastructure/Caching/CacheEntityCodec/` |
| Concurrency | Lock-free compare-and-swap on concurrent dictionaries; one table build at a time on Home; optimistic Redis transactions | `InMemoryTrivyReportCache.cs:20-80`; `ActiveVulnerabilityTableCache.cs:5-45`; `DistributedCacheVulnerabilityReportsHistoryStore.cs:145-158` |
| Single instance | Assumed by sessions, the scan runner, the migrator, and all in-memory state | map, Components |
