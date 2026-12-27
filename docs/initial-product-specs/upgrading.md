# Upgrading

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25
- **Status:** describes what exists; it authorizes no work. Evidence, risks, and open questions are in
  [existing-system-map.md](existing-system-map.md). The short paths are explained in [README.md](README.md).
- **Paths of the old version:** `1.9/…` means the file at tag `v1.9.0`: below `src/TrivyOperator.Dashboard/` for the
  code, below the root for `deploy/…` and `docs/…`.
- **Limits:** no upgrade was run for this review. The owners tested the history migration on real 1.9 data
  (`docs/work/wiki-review.md:54`), but never the 2.0 chart on a cluster (`docs/work/to-be-tested.md:13`).

The guide for users is `docs/wiki/Upgrading.md`. It calls the moved report switches "the only breaking change"
(line 38). The two versions differ in more than that; §3 lists what this review found.

---

## 1. Versioning

- **Image.** GitVersion computes the version in CI; there is no configuration file for it, so its defaults apply. The
  build puts it into the assembly (`docker-publish.yml:36-53,190-192`; `build/dockerfile:26-30`;
  `src/backend/Directory.Build.props:9-10`). The browser uses it to decide which saved settings to convert (§2).
- **Image tags.** The full version is always pushed; `latest`, `x.y`, and `x.y.z` only from `master`
  (`docker-publish.yml:247-251`).
- **Chart.** It has its own version, set by hand. On this branch the chart, its `appVersion`, and the default image tag
  are still 1.9.0 (`Chart.yaml:7-9`; `values.yaml:269`).
- **Releases.** Tags exist from `v1.0.1` to `v1.9.0`. There was no 1.5 (`RELEASE_NOTES.md:47-49`), and 2.0 has no tag.

## 2. What happens by itself

```mermaid
flowchart TD
    stop(["the old pod stops (Recreate)"]) --> ping["wait for Redis, up to 60 s<br/>(history or Scan on Demand on)"]
    ping -- "not reachable" --> fail["the app stops;<br/>Kubernetes starts it again"]
    ping --> m1["1. history: one timeline per image<br/>instead of one per namespace and image"]
    m1 --> m2["2. digest lifetimes,<br/>built from the history"]
    m1 & m2 -- "error" --> fail
    m2 --> serve["the web server starts"]
    serve --> list["all reports are listed again,<br/>all feeds are downloaded again"]
    serve --> ui["each browser converts its<br/>saved table layouts at its first visit"]
```

| Step | Detail | Evidence |
|------|--------|----------|
| Downtime | The old pod stops before the new one starts; one replica is the default | `templates/deployment.yaml:8,12-13`; `values.yaml:264` |
| History migration (order 10) | With history on. Copies the 1.9 snapshots into the new layout, merges the namespaces of an image, computes the changes again, then **deletes the 1.9 keys** | `Infrastructure/History/Migrations/VulnerabilityReportsHistoryV2Migration.cs:45-143` |
| Lifetimes migration (order 20) | With Redis in use and vulnerability reports watched | `Infrastructure/DigestLifetimes/Migrations/DigestLifetimeV1Migration.cs:16-84`; `Composition/DigestLifetimes/DigestLifetimeCompositionResolver.cs:11-20` |
| Browser settings | One step for 1.4, three for 1.7, thirty for 2.0 | `core/migration/migration.constants.ts:3-168`; `core/services/main-app-init.service.ts:168-176` |
| Sign-in | Sessions and keys live in the pod, so everybody signs in again | `templates/deployment.yaml:465-470` |

**Rules of the migrations** (`Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:12-80`):

- They run before the web server starts. The startup probe allows 300 seconds, then Kubernetes kills the pod.
- After an interruption, the first one goes on with the next image. The second one starts over, so it must fit into one
  start; it does less work per image.
- A failed one stops the app and runs again at the next start. A finished one never runs again (§4).
- Nothing locks them, which is safe only with one replica.

## 3. From 1.9 to 2.0

### 3.1 Before the upgrade

1. **There is no 2.0 chart yet.** The chart on this branch has the 2.0 templates and starts the 1.9.0 image (§1). A
   values file copied from 1.9, which the installation guide suggests (`docs/install-doc.md:29`), pins the old image as
   well (`1.9/deploy/helm/trivy-operator-dashboard/values.yaml:97`). *Do:* set `image.tag`.
2. **The report switches moved,** from `kubernetes.trivyUse<Kind>Report` to `enabledTrivyReports.<kind>Report`
   (`1.9/deploy/helm/trivy-operator-dashboard/values.yaml:11-22`; `values.yaml:13-27`). 2.0 ignores the old ones without
   a word (rendered), so every kind that was off comes back, with its watchers and its memory. The same is true for the
   variables `KUBERNETES__TRIVYUSE…`, which the static manifest still sets
   (`deploy/static/trivy-operator-dashboard.yaml:140-161`).
3. **`helm upgrade --reuse-values` fails.** Helm then uses the 1.9 defaults, which lack the new sections. *Rendered (the
   2.0 templates with the 1.9 values):* "nil pointer evaluating interface {}.enabled" in `templates/secret.yaml:8`. The
   cluster is not touched. *Do:* pass your values file with `-f`, or use `--reset-then-reuse-values`.
4. **The first start rewrites the history, with no way back** (§2, §4). *Do:* copy the Valkey volume first.
5. **Images that no longer run lose their history sooner.** 1.9 kept it for `keepDays` (14). 2.0 deletes it when the
   image has had no report for three days (`deleteStaleImagesAfterDays`, `values.yaml:55`;
   `Domain/History/VulnerabilityReportsHistory/Services/VulnerabilityReportsHistoryRetentionService.cs:33-43`).
   *Reproduced with the retention classes of both versions:* the history of an image gone for five days stays in 1.9
   and is deleted in 2.0. So the first retention run, six hours after the upgrade, deletes a part of the migrated
   history. *Do:* to keep it, set the value to 14 before the upgrade.
6. **Five features call the internet, and are on by default:** image updates (every registry that a running image comes
   from), end of life, CVE enrichment, CVE details, and advisory details (`values.yaml:127,149,159,187,203`). 1.9 only
   asked GitHub for new versions. *Do:* decide first; the hosts are in [kubernetes.md](kubernetes.md) §11.
7. **A Redis user with limited rights needs new ones.** 2.0 uses other keys and more commands. *Inferred:* without
   access to `persistence:migrations`, the app stops at its first start. No document has a list that works
   ([kubernetes.md](kubernetes.md) §6). *Do:* try your rights on a test Redis first.
8. **Two metrics kept their names and changed their labels** (names without their prefix, see
   [operations.md](operations.md) §3). A rule that filters on a changed label stops matching, and nothing says so.
   - `history.cve_changes.count`: `namespace_name` is gone; `registry`, `repository`, and `tag` are new;
     `resource_kind` is `VulnerabilityReport`, not `vulnerabilityreportcr`
     (`1.9/Infrastructure/Clients/MetricsClient.cs:62-80`;
     `Application/History/VulnerabilityReportsHistory/Metrics/VulnerabilityReportsHistoryMetrics.cs:47-55`).
   - `watcher.processed_messages.count`: `resource_kind` lost its ending `Cr`, `watch_event_type` has more values, and
     `namespace_name` is the namespace of the object instead of the watcher
     (`1.9/Application/K8s/Services/Watchers/Abstractions/KubernetesWatcher.cs:332-345`;
     `Application/Kubernetes/EventPipeline/EventProcessors/EventPipelineMetricsProcessor.cs:50-72`).

   The sample alert of 1.9 still fires, but its text uses the label that is gone
   (`1.9/docs/tips-and-tricks.md:99-109`). *Do:* take the new sample (`docs/tips-and-tricks.md:98-120`).
9. **Other web pages are shut out.** 1.9 accepted requests from every origin (`1.9/Program.cs:62-66`) and did not
   forbid framing. 2.0 accepts another origin only if `cors.allowedOrigins` names it, and answers its changes and
   WebSockets with 403 otherwise. It also forbids framing, with no setting for it
   (`Composition/Api/ApiServiceRegistrationExtensions.cs:136-163`;
   `Infrastructure/WebSecurity/SecurityHeadersMiddleware.cs:17-20`). *Failure (inferred):* a portal that shows the
   dashboard in a frame shows an empty one.
10. **Own roles per namespace need a namespace list.** With an empty list, 1.9 watched every namespace on its own
    (`1.9/Application/K8s/Services/CacheRefreshers/NamespaceCacheRefresher.cs:33-41`); 2.0 asks once per report kind for
    the whole cluster (`Application/Kubernetes/EventPipeline/EventPipelineStarters/NamespacedWatchersStarter.cs:37-43`).
    *Failure (inferred):* an install with its own roles per namespace and an empty list gets 403 for every namespaced
    kind. *Do:* name the namespaces in `kubernetes.namespaceList`.

### 3.2 What users notice

- **Fewer findings at first.** The report pages open with Critical and High only; 1.9 opened them with every severity
  (`shared/ui/page-toolbar/page-toolbar.types.ts:50`;
  `1.9/ClientApp/src/app/ui-elements/generic-master-detail/generic-master-detail.component.ts:126`).
- **Tables that look odd.** The saved layouts are converted, but the owners still advise to reset them once
  (`docs/wiki/Upgrading.md:67-75`).
- **The dependency tree is gone.** The image overview replaces it.
- **A twelfth report kind,** cluster config audit, is watched from the start (`values.yaml:17`). The cluster role
  already covers it.

### 3.3 What scripts notice

- **14 operations are gone:** seven under `api/sbom-reports` (two full lists, one lookup by uid, and four by digest and
  namespace), the `summary` of four report kinds, the two of `api/trivy-report-dependencies`, and `internal/raw`. An
  SBOM is now read with `api/sbom-reports/grouped-by-image/{digest}`, and `/cyclonedx` or `/spdx` behind it
  (`Api/Trivy/Controllers/SbomReportController.cs:11-51`).
- **Filters that no longer filter:** on six lists `namespaceName` became `namespaceNames`, and the two
  `grouped-by-image` lists lost `digest` (for example
  `Api/Trivy/Controllers/VulnerabilityReportsController.cs:62-66`). *Inferred:* the old names are ignored without an
  error, so the answer holds every namespace and every image.
- **For forks:** the source moved from `src/TrivyOperator.Dashboard` (with `ClientApp`) to five projects in
  `src/backend` and to `src/frontend`.

Operations and parameters were compared by script, from the API descriptions of both versions. The content of the
answers was not compared.

### 3.4 Worse than in 1.9

The numbers are those of the map's risks.

- **A lasting Redis problem stops the reports (7).** 1.9 logged a failed history write and went on
  (`1.9/Application/History/VulnerabilityReportsHistory/Services/VulnerabilityReportsHistoryRefresher.cs:88-95`). 2.0
  repeats it until it works; the vulnerability reports behind it wait, and in the end the pod restarts (inferred).
- **File repository mode reads a random part of the report kinds** when it is set through the chart (4).
- **An alert stays on an open page** after its cause is gone (20).

### 3.5 What stays

- Every page path of 1.9 still exists (compared by script; the parameters of saved links were not).
- No other value of the chart was removed or got another default, and the cluster role, the probes, the volume claim,
  and the Valkey version are the same (compared by script).
- Two exceptions come from the app's own defaults. The event queues hold 100 entries instead of 5000, with and without
  the chart. Without the chart, history is kept for 60 days instead of 14, and the retention runs every 60 minutes
  instead of 30 (`Composition/appsettings.json:63-64,101-103`; `1.9/appsettings.json:31,54-55`).
- Four traps of the chart are not new: the own kubeconfig (risk 2), the role binding with `serviceAccount.name` and the
  storage class for AKS (risk 5), and OpenTelemetry without a port (risk 1; 1.9 stops with another error, reproduced).

What is new and off or empty by default: sign-in, Scan on Demand, excluded namespaces, allowed origins, and trusted
proxies. All settings are in [configuration.md](configuration.md) §2.

## 4. Going back to 1.9

`helm rollback` brings the old pod back, but not the old data. The points below were read from the code, not run.

- **1.9 finds no history.** Its keys are deleted, and it does not know the new ones. It starts a new history in the old
  layout.
- **A second upgrade does not bring that history over.** The migration is recorded as finished and is skipped
  (`PersistenceMigrationRunner.cs:20-27`). The keys that 1.9 wrote in between are never shown and never deleted, since
  the retention knows only the images in `vr:digests`. They also cost one warning each whenever the changes of all
  images are read (`Infrastructure/History/Stores/DistributedCacheVulnerabilityReportsHistoryStore.cs:355-367`).
- **A first start interrupted while it copies** (for example a Helm timeout with an automatic rollback) leaves the 1.9
  keys in place, so 1.9 still shows its history. The next upgrade skips the images it has copied before, then deletes
  all 1.9 keys, and with them what 1.9 added for those images in between
  (`VulnerabilityReportsHistoryV2Migration.cs:116-143,225-241`).
- **Browsers keep the converted table layouts,** which 1.9 does not understand; they have to be reset (inferred).

**The clean way back** is a copy of the Valkey volume from before the first 2.0 start. Restoring it brings back the 1.9
keys and removes the record of the migration, so that a later upgrade starts again. Neither the app nor the chart makes
this copy.

## 5. Releases

From `RELEASE_NOTES.md`; only what matters for an upgrade.

| Version | Name | Date | Notes |
|---------|------|------|-------|
| 1.9 | Kleio | June 2026 | Vulnerability report history, which needs Redis or Valkey (sidecar in the chart); a metric for CVE changes |
| 1.8 | Iapetus | January 2026 | Infra assessment reports, own kubeconfig, several contexts, file repository, ingress path, arm64 image |
| 1.7.1 | Hestia | October 2025 | The chart is published on GHCR |
| 1.7 | Helios | August 2025 | Cluster SBOM, alerts page, Prometheus metrics (experimental). Saved layouts: one column renamed, two added |
| 1.6 | Gaia | June 2025 | Health probes |
| 1.4 | Erebus | April 2025 | SBOM reports, OpenTelemetry. All saved table layouts are deleted |
| 1.3.1 | Dike | March 2025 | Watchdog for the watchers |
| 1.3 | Demeter | January 2025 | New watchers |
| 1.2 | Cronus | December 2024 | Cluster vulnerability and RBAC assessment reports |
| 1.1 | Boreas | December 2024 | Cluster compliance reports |
| 1.0.1 | Apollo | November 2024 | First release |

## 6. Open before the 2.0 release

- Versions: the chart, its `appVersion`, the image tag, and the static manifest are those of 1.9. The examples of the
  installation guide use 1.8.0 (`docs/install-doc.md:24-25`).
- `RELEASE_NOTES.md` has no entry for 2.0, and the README still excludes sign-in, history, and scans
  (`README.md:63-66`).
- `docs/wiki/Upgrading.md` lacks the points 1, 3, 5, 7, 8, 9, and 10 of §3.1, the first one of §3.2, and the second
  upgrade of §4. Another page of the wiki covers point 1 and part of point 7
  (`docs/wiki/Configuration-Reference.md:103-128,283`).
- Should the chart refuse the old report switches, instead of ignoring them?
- Should the app copy the 1.9 history before it deletes it, or keep it for one release? Is it intended that the
  migrated history of replaced images is deleted after three days? (Map, risk 22 and question 13.)
