# Upgrading

- **Commit:** d69abcc070be3e1a0b2a193f57d6730e97614e34 (branch `release/2.0.0`, 343 commits after tag `v1.9.0`)
- **Date:** 2026-11-29
- **Status:** describes what changes between releases, and what the code does on upgrade. This is input data, not a
  spec and not a runbook. Facts about 1.9 come from the `v1.9.0` tag (`git show v1.9.0:<path>`). Paths are relative
  to `src/backend/TrivyOperator.Dashboard/` unless noted.

---

## 1. Versioning

- **Version numbers:** GitVersion 6 computes `Major.Minor.Patch` and the full SemVer in CI. They are passed to the
  build as `FileVersion` and `SemVerFileVersion` (`.github/workflows/docker-publish.yml:38-53`;
  `build/dockerfile:22-26`; `TrivyOperator.Dashboard.csproj:17-18`).
- **Image tags:** the SemVer tag is always pushed. `latest`, `x.y`, and `x.y.z` are pushed only from `master`
  (`docker-publish.yml:247-251`).
- **Chart:** versioned separately in `deploy/helm/trivy-operator-dashboard/Chart.yaml`. It is still `1.9.0` on this
  branch.
- **Codenames:** each release has a codename (Apollo … Kleio) in `RELEASE_NOTES.md`. Version 1.5 was skipped
  (`RELEASE_NOTES.md:47-49`).
- **Tags:** v1.1.0, v1.2.0, v1.3.0, v1.3.1, v1.4.0, v1.6.0, v1.7.0, v1.7.1, v1.8.0, v1.9.0.

## 2. What runs automatically on upgrade

```mermaid
flowchart TD
    s([new pod starts]) --> r{"History or Scan on Demand on?"}
    r -- yes --> ping["wait for Redis (~60 s) or fail"]
    r -- no --> m
    ping --> m["PersistenceMigrationRunner:<br/>each migration not Finished in persistence:migrations"]
    m --> ok{"success?"}
    ok -- no --> fail["status Error recorded, startup fails<br/>(runs again on the next start)"]
    ok -- yes --> list["watchers re-list every report CR<br/>(in-memory state is rebuilt)"]
    list --> ui["browser: localStorage migrations<br/>from settings.appVersion to the new fileVersion"]
```

| Mechanism | Scope | Evidence |
|-----------|-------|----------|
| Persistence migrations (backend) | Redis keys. Ordered by `Order`; ties run in random order. A migration runs when its status is not `Finished` | `Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:10-124`; `Program.cs:73` |
| In-memory state | Rebuilt from the API server on every start; nothing to migrate | map, Data stores |
| Browser state | Table layouts in localStorage; the steps for 1.4 and 1.7 exist | `src/frontend/src/app/core/migration/migration.constants.ts:3-9`; `src/frontend/src/app/core/services/main-app-init.service.ts:160-167` |
| Sessions and keys | Lost on every new pod (emptyDir), so users sign in again | `deploy/helm/trivy-operator-dashboard/templates/deployment.yaml:256-258` |

There is no lock around the migrations, which assumes a single replica. The chart's `Recreate` strategy makes sure
the old and new pods never run together (`templates/deployment.yaml:12-13`).

## 3. 1.9 → 2.0 (this branch, unreleased)

### 3.1 Breaking or behaviour-changing

| # | Change | Effect on an existing 1.9 install | Evidence |
|---|--------|-----------------------------------|----------|
| 1 | **Report switches renamed:** `Kubernetes:TrivyUse<Kind>Report` → `EnabledTrivyReports:<Kind>` (and `ClusterConfigAuditReport` added) | Switches set through Helm `kubernetes.trivyUse*` or the 1.9 env vars are **ignored**, so every report kind turns on | `v1.9.0:src/TrivyOperator.Dashboard/appsettings.json:15-25` vs `appsettings.json:46-59`; `deploy/helm/.../values.yaml:12-23` |
| 2 | **History storage re-keyed** from a per-namespace layout to a per-digest one (`vr:{digest}:cvesHash`) by `VulnerabilityReportsHistoryV2Migration` (Order 10) | Runs once on first start. It discovers the old snapshots, merges them per `(digest, cvesHash)`, writes the new keys, then **deletes the old per-namespace representation** | `Infrastructure/History/Migrations/VulnerabilityReportsHistoryV2Migration.cs:44-155`; `Composition/History/HistoryMigrationExtensions.cs:15` |
| 3 | **History semantics:** snapshots and retention are now per digest across namespaces. A snapshot's namespaces are a merged set | `docs/main-doc.md:105,142` still describes per-namespace scope | `Domain/History/VulnerabilityReportsHistory/ValueObjects/SnapshotKey.cs:5` |
| 4 | **Changed defaults:** `Queues:Capacity` 5000 → 100; `History:Retention:RunIntervalInMinutes` 30 → 60; `History:Retention:KeepDays` 14 → 28 (`appsettings.json`; Helm keeps 14) | More backpressure on the pipeline queues; longer retention when not set explicitly | `diff v1.9.0 appsettings.json` |
| 5 | **New outbound calls on by default:** CISA KEV, FIRST EPSS, ENISA EUVD, CVE.org, and endoflife.date (1.9 had only GitHub) | Needs egress, or the features turned off (see [kubernetes.md](kubernetes.md) §10) | `appsettings.json:138-191` |
| 6 | **API removals:** `internal/raw` (`RawController`) and these operations: `GetSbomReportDtos`, `GetSbomReportDtoByUid`, `GetSbomReportImageDtos`, `GetSbomReportDtoByDigestNamespace`, `GetSbomReportImageResourceDtosByDigestAndNamespace`, `GetCycloneDxDtoByDigestNamespace`, `GetSpdxDtoByDigestNamespace`, `GetVulnerabilityReportSummaryDto`, `GetConfigAuditReportSummaryDtos`, `GetExposedSecretReportSummaryDtos`, `GetClusterRbacAssessmentReportSummaryDtos` | Breaks only callers outside the bundled SPA. SBOM access is now by digest (`grouped-by-image/{digest}[/cyclonedx\|/spdx]`) | Route and `Name =` diff of controllers, v1.9.0 vs HEAD; `Api/Trivy/Controllers/SbomReportController.cs` |
| 7 | **Watch layout:** one cluster-wide watcher per type, or one per configured namespace, with the namespace policy fixed at startup. `docs/install-doc.md:11-14` describes a namespace watcher that starts and stops per-namespace watchers | Not certain, please verify: whether namespaces created after startup are covered in `NamespaceList` mode (they are not by design) and in cluster-wide mode (they are, by the cluster-wide watch) | `Application/Kubernetes/Namespaces/NamespacePolicy.cs:14`; `Application/Kubernetes/EventPipeline/EventPipelineStarters/NamespacedWatchersStarter.cs` |
| 8 | **Repository layout:** `src/TrivyOperator.Dashboard` (with `ClientApp/`) → `src/backend/TrivyOperator.Dashboard` + `src/frontend` | Affects forks, local scripts, and IDE solutions | `git diff --stat v1.9.0 HEAD` (`ClientApp => frontend`); `build/dockerfile:3,21` |

### 3.2 Additions (off by default, or opt-in)

| Area | What | Turning it on | Evidence |
|------|------|---------------|----------|
| Authentication | OIDC (code + PKCE), server-side sessions | `Authentication:*` / Helm `authentication.*`; also set `publicBaseUrl` or forwarded headers, and register `/signin-oidc` and `/signout-callback-oidc` | `docs/work/oidc-authentication.md`; `values.yaml:80-112` |
| Web hardening | CORS allow-list, same-origin check, security headers, trusted proxies | Always on; review `cors.allowedOrigins` and `forwardedHeaders.*` | `Composition/Api/ApiServiceRegistrationExtensions.cs:78-154` |
| Scan on Demand | Scan images not running in the cluster | `ScanOnDemand:*` through `extraEnvValues`, plus a namespace and RBAC | `docs/work/scan-on-demand.md:29-177` |
| Home dashboard | Aggregates, "where is" search, timeline | Automatic in default-context mode | `Api/Home/Controllers/HomeController.cs` |
| CVE enrichment, CVE details, end of life | KEV, EPSS, EUVD; CVE.org or NVD; endoflife.date | On by default | `appsettings.json:138-191` |
| Fixed-version history | `fv:*` keys in Redis | With History | `Composition/History/HistoryServiceRegistrationExtensions.cs:110-129` |
| Watcher resilience | Failure classification, Red state, paged initial lists, list throttle | `Watchers:*` (new keys) | `appsettings.json:66-79` |
| Namespace exclusion | `Kubernetes:ExcludedNamespaceList` | Helm `kubernetes.excludedNamespaceList` | `values.yaml:11` |

### 3.3 Not changed (no action expected)

- **Frontend localStorage** is migrated by the `2.0` steps in `src/frontend/src/app/core/migration/migration.constants.ts`: the
  expander removed from five details tables, the `Cluster Compliance Reports - Main` state and its splitter key deleted,
  the `messages` column dropped from five Detailed tables, and the 2.0 column renames carried over (filters and sort
  too, except `isInUse` → `status` and `resourceNamespace` → `__namespaceNamesSort`, which are dropped). Without them, Optimus UI
  drops any column missing from the saved `columnOrder`, so renamed columns would vanish. Not run against a real 1.9 state.
- **The 1.9 history metric name** `trivyoperatordashboard_history_cve_changes_count_cves_total` is unchanged
  (`RELEASE_NOTES.md:9`; `VulnerabilityReportsHistoryMetrics.cs`), but its **labels changed**: `namespace_name` is replaced by `registry`,
  `repository` and `tag`, and `resource_kind` is `VulnerabilityReport` (was `vulnerabilityreportcr`). Alerts that use them must be updated.

### 3.4 Observed upgrade path, and its gaps

No upgrade runbook exists in the repo. From the code:

1. The chart has not been re-versioned or completed for 2.0 ([kubernetes.md](kubernetes.md) §10). Today an upgrade
   means overriding `image.tag` and adding `extraEnvValues`:
   - the `ENABLEDTRIVYREPORTS__*` replacements for the old switches;
   - `SCANONDEMAND__*`, if Scan on Demand is wanted;
   - egress-related switches, if needed.
2. The first 2.0 start runs the V2 history migration against the existing Valkey data. A failure leaves status
   `Error` in `persistence:migrations` and stops startup; the next start retries
   (`PersistenceMigrationRunner.cs:71-97`).
3. **Rollback.** No down-migration exists, and phase 3 deletes the 1.9 keys
   (`VulnerabilityReportsHistoryV2Migration.cs:130-155`). Inferred: returning to 1.9 after the migration loses
   history, unless a copy of the Valkey data (the RDB file on the `dc-data` PVC) was taken before the first 2.0
   start. The code takes no such copy.
4. **Sessions:** with authentication on, a 2.0 → 2.0 upgrade still signs users out. The data-protection keys are on
   an emptyDir, and sessions are in memory.

## 4. Earlier releases (from `RELEASE_NOTES.md`)

| Version | Codename | Upgrade-relevant notes |
|---------|----------|------------------------|
| 1.9 | Kleio (June 2026) | Vulnerability Reports History, which needs Redis/Valkey (chart sidecar); compare reports; rebuilt dependency graph; new Prometheus metric (`RELEASE_NOTES.md:4-9`) |
| 1.8 | Iapetus (Jan 2026) | Infra assessment reports; custom kubeconfig and multi-context; file repository (`alternateReportStorage`); ingress path; multi-arch image; .NET 10, Angular 21, PrimeNG 21 (`RELEASE_NOTES.md:11-18`) |
| 1.7.1 | Hestia (Oct 2025) | Helm chart on GHCR OCI (`RELEASE_NOTES.md:24-27`) |
| 1.7 | Helios (Aug 2025) | Cluster SBOM; alerts page; Prometheus (experimental); compare for all reports; watcher recreate; Angular 20. Frontend migration: SBOM `repository` → `imageRepository` column and new watcher-status columns (`RELEASE_NOTES.md:29-37`; `migration.constants.ts:6-8`) |
| 1.6 | Gaia (Jun 2025) | Angular 19, .NET 9, healthz probes (`RELEASE_NOTES.md:39-44`) |
| 1.4 | Erebus (Apr 2025) | SBOM reports, OpenTelemetry. Frontend migration: all saved table definitions deleted (`RELEASE_NOTES.md:51-57`; `migration.constants.ts:4`) |
| 1.3.1 | Dike (Mar 2025) | Watcher watchdog |
| 1.3 | Demeter (Jan 2025) | Watcher rework |
| 1.2 | Cronus (Dec 2024) | Cluster vulnerability and RBAC assessment reports |
| 1.1 / 1.0.1 | Boreas / Apollo (Nov-Dec 2024) | — |

## 5. Open points for the 2.0 release

- `RELEASE_NOTES.md` has no 2.0 entry yet, and the README scope statement predates 2.0 (`README.md:63-66`).
- Decide whether the chart keeps the 1.9 `trivyUse*` values (mapped to the new keys) or breaks them, and document it
  either way.
- Decide whether a pre-migration backup is required, or whether the migrator should take one.
- `docs/install-doc.md` still shows chart version 1.8.0 in its examples (`docs/install-doc.md:24-25`).
