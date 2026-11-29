# Kubernetes deployment

- **Commit:** d69abcc070be3e1a0b2a193f57d6730e97614e34 (branch `release/2.0.0`)
- **Date:** 2026-11-29
- **Status:** describes the shipped deployment artifacts and the runtime contract with the cluster. This is input
  data, not a spec. User-facing install steps are in `docs/install-doc.md`. Paths are relative to
  `deploy/helm/trivy-operator-dashboard/` unless noted.

---

## 1. Artifacts

| Artifact | Version | State | Evidence |
|----------|---------|-------|----------|
| Helm chart `trivy-operator-dashboard` | chart 1.9.0, appVersion 1.9.0, image tag 1.9.0 | Partly updated for 2.0: has authentication, CORS, forwarded headers, and `publicBaseUrl`; lacks Scan on Demand and the renamed report switches | `Chart.yaml:7-9`; `values.yaml:80-112,133` |
| Static manifest | Renders the 1.9 defaults plus `EXCLUDEDNAMESPACELIST` | No authentication; old report switches | `deploy/static/trivy-operator-dashboard.yaml` (302 lines) |
| OCI chart | Published by hand to `oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard` | — | `.github/workflows/helm-publish.yml`; `docs/install-doc.md:17-43` |
| Image | `ghcr.io/raoulx24/trivy-operator-dashboard`, linux/amd64 and arm64, cosign-signed | — | `.github/workflows/docker-publish.yml:11,98-101,291-298` |

Install command, from `docs/install-doc.md:33-35`:

```sh
helm install trivy-operator-dashboard oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard \
  --version <chart version> -f my-values.yaml
```

## 2. What the chart creates

| Object | Notes | Evidence |
|--------|-------|----------|
| ServiceAccount | `serviceAccount.create: true` | `templates/serviceaccount.yaml`; `values.yaml:140-143` |
| ClusterRole + ClusterRoleBinding | `namespaces` and `aquasecurity.github.io/*`: get, watch, list | `templates/clusterrole.yaml:6-12`; `values.yaml:145-146` |
| Secret | `DC_CONN_STRING` (always), `OIDC_CLIENT_SECRET` (when authentication is on without `existingSecret`) | `templates/secret.yaml:1-10` |
| Deployment | `replicas: 1`, `strategy: Recreate`; dashboard container plus an optional Valkey sidecar | `templates/deployment.yaml:1-300` |
| PersistentVolumeClaim | `<fullname>-dc-data`, 10Gi, RWO, `storageClassName: managed-csi-premium` | `templates/pvc-dc.yaml`; `values.yaml:62-65` |
| Service | ClusterIP, 8900 (`http`), plus 8901 (`metrics`) with Prometheus annotations when `openTelemetry.prometheusExporterPort` is set | `templates/service.yaml` |
| Ingress | On by default; `className: nginx`; host `chart-example.local` | `templates/ingress.yaml`; `values.yaml:169-184` |
| Test pod | `helm test` connection check (busybox) | `templates/tests/test-connection.yaml` |

```mermaid
flowchart LR
    ing["Ingress"] --> svc["Service :8900"] --> c["dashboard<br/>:8900 http, :8901 metrics"]
    c -->|"localhost:6379"| v["valkey sidecar"]
    v --- pvc[("PVC dc-data")]
    c --- tmp[("emptyDir /tmp 1Gi")]
    c --- dpk[("emptyDir /data-protection-keys")]
    c -. optional .- kc[("Secret: kubeconfig<br/>(subPath mount)")]
    c -. optional .- fr[("PVC of Trivy Operator<br/>(file repository)")]
```

## 3. Pod and container security

| Setting | Value | Evidence |
|---------|-------|----------|
| `podSecurityContext` | `fsGroup: 1000` | `values.yaml:153-154` |
| Container `securityContext` | `runAsUser: 1000`, `runAsNonRoot`, `readOnlyRootFilesystem`, drop ALL | `values.yaml:156-162` |
| Writable paths | `/tmp` (emptyDir, 1Gi: SBOM export zips) and `/data-protection-keys` (emptyDir, 10Mi) | `templates/deployment.yaml:211-261` |
| Runtime image | `mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled` | `build/dockerfile:29` |
| Valkey sidecar | `runAsNonRoot`, uid 1000, no privilege escalation, read-only root, drop ALL; binds to `127.0.0.1` only | `values.yaml:66-72`; `templates/deployment.yaml:235-248` |
| Resources | Not set; comments advise requests of 100m / 384Mi and limits of 1000m / 384Mi | `values.yaml:186-193` |

The 384Mi advice matches the `DOTNET_GCHeapHardLimit=0x18000000` used in development
(`src/backend/TrivyOperator.Dashboard/Properties/launchSettings.json:9`). The owner reports 320-500 MB for one cluster
(`docs/work/feature-multi-context-notes.md:61`). Inferred: the advised 384Mi limit may be tight for larger clusters;
not certain, please verify.

## 4. RBAC

**Main pipeline (chart).** Read-only access to namespaces and all Trivy CRDs, cluster-wide
(`templates/clusterrole.yaml:6-12`).

- `docs/install-doc.md:11-14` says `watch` on namespaces lets the app start and stop watchers for new or deleted
  namespaces. In 2.0 the namespace policy is fixed at startup, and cluster-wide mode uses one cluster-wide watcher per
  type (`src/backend/TrivyOperator.Dashboard/Application/Kubernetes/Namespaces/NamespacePolicy.cs:14`).
- The owner's notes say the namespace `list`/`watch` rule may no longer be needed in cluster-wide default-context mode
  (`docs/work/feature-multi-context-notes.md:94`). Not verified.

**Scan on Demand (not in the chart).** A Role and RoleBinding in the scan namespace with pods
create/get/list/delete, plus `list` on the report CRDs there (the ClusterRole already covers that). The sample is in
`docs/work/scan-on-demand.md:123-153`. The app checks these permissions at startup with `SelfSubjectAccessReview` and
turns the feature off, with a reason, when they are missing
(`src/backend/TrivyOperator.Dashboard/Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:113-155`).

**Namespaced alternative.** Namespaced Roles with `Kubernetes:NamespaceList` are mentioned as possible but out of
scope (`docs/install-doc.md:212-214`).

## 5. Probes and lifecycle

| Probe | Path | Settings | What it checks |
|-------|------|----------|----------------|
| startup | `/healthz/ready` | period 10 s × 30 | Always healthy (stub): gates nothing (`src/backend/.../Api/Kubernetes/HealthChecks/WatchersReadinessHealthCheck.cs:11`) |
| readiness | `/healthz/ready` | period 30 s | Same stub |
| liveness | `/healthz/live` | period 30 s | Unhealthy if a green watcher has had no event for (`Watchers:WatchTimeoutInSeconds` × 1.1 + 120) s, which is 780 s with the shipped 600 (`WatchersLivenessHealthCheck.cs:16-24`) |

Evidence: `values.yaml:195-211`; `src/backend/TrivyOperator.Dashboard/Composition/Health/HealthEndpointExtensions.cs:10-24`.

- **Shutdown:** the host's shutdown timeout is 10 s (`Composition/TrivyOperatorDashboard/TrivyOperatorDashboardHostConfiguration.cs:12`).
- **Upgrades:** with `Recreate`, every upgrade is downtime. Each start re-lists every report CR, re-downloads the
  enrichment feeds, and runs pending Redis migrations (failures stop startup).
- **Sessions:** a new pod gets a new data-protection key ring, so users sign in again. This is usually silent through
  the identity provider's session (`templates/deployment.yaml:256-258`).

## 6. Valkey / Redis

- **Sidecar:** used when `history.enabled` and `history.distributedCache.sidecar.enabled` are both true (the defaults).
  It runs `valkey/valkey:7.2` with `--save 60 100` (RDB) on the PVC (`templates/deployment.yaml:233-248`).
- **Connection string:** `history.distributedCache.connectionString` (default `localhost:6379,...`), passed through
  the Secret. It is set **only when `history.enabled`** (`templates/deployment.yaml:98-118`).
- **Scan on Demand without history** needs the connection string set through `extraEnvValues`. Otherwise the image's
  `appsettings.json` value `192.168.85.3:6379` applies, not `localhost` as `docs/work/scan-on-demand.md:176-177` says.
- **Storage class:** `managed-csi-premium` is an Azure (AKS) class (`values.yaml:63`). Inferred: on other clusters the
  PVC stays Pending, and so does the pod, until the value is changed.
- **External Redis:** set the connection string and `sidecar.enabled: false`. TLS and auth go in the
  StackExchange.Redis connection string (`ssl=True,password=...`); nothing else is supported.
- **Sizing:** the owner reports about 16 MB for 40 days of history (`docs/work/feature-multi-context-notes.md:62`).

## 7. Ingress, paths, and TLS

- **TLS** is terminated at the ingress. In Production the app assumes HTTPS at the browser and always sets Secure
  cookies (`src/backend/TrivyOperator.Dashboard/Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:24-25`).
- **Under a path** (`https://host/my-path/`), the ingress must rewrite. The NGINX sample uses
  `rewrite-target: /$2`, `use-regex: "true"`, path `/my-path(/|$)(.*)`, and `pathType: ImplementationSpecific`
  (`docs/tips-and-tricks.md:44-88`). With authentication the backend must also know the path: send
  `X-Forwarded-Prefix`, or set `publicBaseUrl` with the path, which wins (`docs/tips-and-tricks.md:90-96`).
- **Trusted proxies:** set `forwardedHeaders.knownNetworks` to the ingress controller's pod CIDR. If it is empty,
  anyone who can reach the pod can fake the scheme, host, and client IP (`values.yaml:88-92`).
- **OIDC redirect URIs** to register: `<publicBaseUrl>/signin-oidc` and `<publicBaseUrl>/signout-callback-oidc`
  (`values.yaml:93`).

## 8. Optional modes

### Custom kubeconfig and multi-context

Set `kubernetes.kubeConfigFileName`, `kubeConfigPath`, and `kubeConfigSecretName` (all three). The chart mounts the
Secret's key with `subPath` and sets `KUBERNETES__KUBECONFIGFILENAME` to `<path>/<file>` (`templates/_helpers.tpl:66-75`;
`templates/deployment.yaml:42-43`).

- **Updates:** a `subPath` mount does not receive Secret updates, so a restart is needed.
- **Multi-context:** `useDefaultContext: false` turns it on. Every context in the kubeconfig becomes selectable per
  request, and Home, History, Scan on Demand, and watcher state are off ([architecture.md](architecture.md) §3).
- **Generating a kubeconfig:** `tools/k8s.create.kubeconfig.for.sa.ps1` builds one for a service account.

### File repository (Trivy Operator `alternateReportStorage`)

Set `fileRepository.enabled: true`, plus `pvcName` (default `trivy-operator-pvc`) and `basePath` (default
`/var/lib/trivy-operator`). The chart mounts Trivy Operator's PVC.

- The chart notes the pod must also match Trivy Operator's user (uid 10000) and affinity.
- Only report kinds with a non-empty subpath work (issue #7) (`values.yaml:24-41`; `templates/deployment.yaml:70-96`).

## 9. Observability in the cluster

- **Metrics:** set `openTelemetry.prometheusExporterPort` (for example 8901). The Service then gets port `metrics` and
  the `prometheus.io/*` annotations (`templates/service.yaml`).
- **OTLP:** `openTelemetry.enabled`, `otelEndpoint`, and `otelProtocol`.
- **Logs** go to the console (JSON properties appended); set the level with `logging.level`. A file sink needs a
  volume and `extraEnvValues` (`docs/install-doc.md:216-226`).
- **Alert sample** (`docs/tips-and-tricks.md:98-118`): it uses
  `trivyoperatordashboard_history_cve_changes_count_cves_total{change_type="added",severity=~"high|critical"} > 0`.
  Inferred:
  - on a counter this stays true after the first increase, so `increase(...[window]) > 0` is probably what was meant;
  - the map's risk 2 says the counter misses new snapshots.

## 10. Gaps between the chart and the 2.0 backend

| Gap | Effect | Workaround (`extraEnvValues`) |
|-----|--------|-------------------------------|
| `kubernetes.trivyUse*Report` → `KUBERNETES__TRIVYUSE*` | Ignored by 2.0, which reads `EnabledTrivyReports:<Kind>` | `ENABLEDTRIVYREPORTS__<KIND>` = `"false"` |
| No `ClusterConfigAuditReport` switch | Always on | `ENABLEDTRIVYREPORTS__CLUSTERCONFIGAUDITREPORT` |
| No Scan on Demand values or RBAC | Feature off | `SCANONDEMAND__*` plus a hand-made Role and RoleBinding (`docs/work/scan-on-demand.md:123-177`) |
| No `Watchers`, `Details`, `CveEnrichment`, `CveDetails`, or `EndOfLife` values | Shipped defaults apply, including outbound calls to public feeds | Corresponding env vars |
| Chart and image at 1.9.0 | A default install runs the 1.9 image | `image.tag` |
| Storage class `managed-csi-premium` | PVC Pending outside AKS | `history.distributedCache.sidecar.pvc.storageClassName` |
| Readiness stub | Traffic arrives before the initial lists finish | — |
| Static manifest has no authentication | Anonymous | Use Helm |

**Egress.** By default the pod makes outbound HTTPS calls to `api.github.com`, `endoflife.date`, `www.cisa.gov`,
`api.first.org`, `euvdservices.enisa.europa.eu`, and `cveawg.mitre.org` (`src/backend/TrivyOperator.Dashboard/appsettings.json:132-191`).
Air-gapped clusters must turn these off: `GITHUB__SERVERCHECKFORUPDATES`, `ENDOFLIFE__ENABLED`,
`CVEENRICHMENT__ENABLED`, and `CVEDETAILS__ENABLED`. No NetworkPolicy ships with the chart.
