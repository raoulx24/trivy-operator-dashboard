# Kubernetes deployment

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25
- **Status:** describes what exists; it authorizes no work. Evidence, risks, and open questions are in
  [existing-system-map.md](existing-system-map.md). The short paths are explained in [README.md](README.md).
- **How it was checked:** the chart was rendered offline with `helm template` (4.3.3) in several configurations. It was
  not installed on a cluster, and the maintainer's own list says the same (`docs/work/to-be-tested.md:13`).

---

## 1. Artifacts

| Artifact | State | Evidence |
|----------|-------|----------|
| Helm chart `trivy-operator-dashboard` | Templates and values are for 2.0, but chart version, app version, and image tag are still **1.9.0** | `Chart.yaml:7-9`; `values.yaml:269` |
| OCI chart | Published by hand to `oci://ghcr.io/raoulx24/charts` | `.github/workflows/helm-publish.yml:3-30` |
| Static manifest | A render of the **1.9** chart: 1.9 image, 1.9 report switches, no authentication | `deploy/static/trivy-operator-dashboard.yaml:127,140-161` |
| Image | `ghcr.io/raoulx24/trivy-operator-dashboard`, amd64 and arm64, signed with cosign | `.github/workflows/docker-publish.yml:291-298` |

To try 2.0 with the chart of this branch, install it from the folder and set `image.tag` to a 2.0 image. User-facing
steps are in `docs/install-doc.md` and in the wiki (`docs/wiki/Installation.md`).

## 2. What the chart creates

| Object | When | Notes | Evidence |
|--------|------|-------|----------|
| Deployment | always | One replica, `Recreate`; the dashboard container and the Valkey sidecar | `templates/deployment.yaml:8-13,33-460` |
| Service | always | ClusterIP 8900 `http`; plus `metrics` and the `prometheus.io/*` annotations when a Prometheus port is set | `templates/service.yaml:5-25` |
| Ingress | on by default | Class `nginx`, host `chart-example.local`, no TLS | `values.yaml:305-320` |
| Secret | always | `DC_CONN_STRING`; `OIDC_CLIENT_SECRET` and `NVD_API_KEY` when given as values without an `existingSecret` | `templates/secret.yaml:7-13` |
| ConfigMap `…-registries` | always | `mappings.json`: registry and repository mappings of the image updates; the app reloads it on change | `templates/configmap-registries.yaml:7-10` |
| PVC `…-dc-data` | history and sidecar on (default) | 10 Gi, ReadWriteOnce, class `managed-csi-premium` | `templates/pvc-dc.yaml:1-13`; `values.yaml:67-70` |
| ServiceAccount | `serviceAccount.create` (default) | — | `templates/serviceaccount.yaml:1-12` |
| ClusterRole and binding | `clusterRbac.create` (default) | §4 | `templates/clusterrole.yaml:6-12` |
| Role and binding in the scan namespace | Scan on Demand and `rbac.create` on | §4; the namespace itself is not created | `templates/role-scan-on-demand.yaml:1-30`; `values.yaml:210-229` |
| Test pod | `helm test` | busybox `wget` on the service | `templates/tests/test-connection.yaml:9-15` |

The chart has no NetworkPolicy, no PodDisruptionBudget, and no value for extra volumes. Everything the app can be
configured with is in [configuration.md](configuration.md); what the chart does not map goes through `extraEnvValues`.
That list takes plain values only (`templates/deployment.yaml:397-400`), so a password passed there can be read in the
Deployment.

## 3. Pod and container security

| Setting | Value | Evidence |
|---------|-------|----------|
| Dashboard container | uid 1000, non-root, read-only root filesystem, all capabilities dropped | `values.yaml:289-298` |
| Valkey container | the same, plus no privilege escalation; listens on `127.0.0.1` only | `values.yaml:71-77`; `templates/deployment.yaml:446-454` |
| Writable paths | `/tmp` (1 Gi, SBOM exports) and `/data-protection-keys` (10 Mi, the key ring that encrypts the sign-in cookie), both `emptyDir` | `templates/deployment.yaml:410-415,461-470` |
| Read-only mounts | the mappings, and the secret `regcred` if it exists | `templates/deployment.yaml:416-424,471-479` |
| Runtime image | `aspnet:10.0-noble-chiseled` (no shell, no package manager) | `build/dockerfile:33` |
| Resources | none set; comments advise 100m and 384Mi, limits 1000m and 384Mi | `values.yaml:322-329` |

- **The pod does not meet the `restricted` Pod Security Standard:** no container sets a seccomp profile, and the
  dashboard container does not forbid privilege escalation. *Failure (inferred):* in a namespace that enforces
  `restricted`, no pod starts. Two values fix it: `podSecurityContext.seccompProfile.type: RuntimeDefault` and
  `securityContext.allowPrivilegeEscalation: false`. The scan pods do meet it
  (`Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs:104-122`).
- **Memory:** the owner measured about 320 MB with an SBOM page size of 20 and about 500 MB with 100
  (`docs/wiki/Sizing.md:9`). The advised limit of 384Mi leaves little room; the same page advises 512Mi or more.
- **`regcred`** is mounted by default when a secret of that name exists in the namespace
  (`values.yaml:143-144`), so its registry credentials are used for the image update checks.

## 4. RBAC

- **Main pipeline:** `get`, `watch`, and `list` on `namespaces` and on everything in `aquasecurity.github.io`,
  cluster-wide (`templates/clusterrole.yaml:6-12`). The app never writes to a Trivy report. In the default mode it does
  not watch or list namespaces either (`Composition/Kubernetes/KubernetesServiceRegistrationExtensions.cs:99-109`);
  only Scan on Demand reads its own one (`Composition/ScanOnDemand/ScanOnDemandStartupChecks.cs:103`).
- **Scan on Demand:** `create`, `get`, `list`, and `delete` on pods, in the scan namespace only. The app checks these
  rights at startup and switches the feature off, with a reason, when one is missing (lines 119-166).
- **Namespaced roles** instead of the ClusterRole need `kubernetes.namespaceList`; the documents call this possible but
  out of scope (`docs/install-doc.md:369-371`).

## 5. Probes and lifecycle

| Probe | Path | Settings | What it means |
|-------|------|----------|---------------|
| startup | `/healthz/ready` | every 10 s, 30 times | The web server answers. The check itself is a stub (`Api/Kubernetes/HealthChecks/WatchersReadinessHealthCheck.cs:11`) |
| readiness | `/healthz/ready` | every 30 s | The same stub: the pod is ready before any report is loaded |
| liveness | `/healthz/live` | every 30 s | Fails when a green watcher was silent for 780 s (`WatchersLivenessHealthCheck.cs:15-38`) |

Evidence: `values.yaml:331-346`; `Composition/Health/HealthEndpointExtensions.cs:9-25`.

- **Startup has 300 seconds.** The web server starts after the Redis check (up to 60 s) and the two migrations
  (`Composition/Program.cs:44,72,86`). A longer migration is killed by the startup probe. The one of the history then
  goes on with the next image (`Infrastructure/History/Migrations/VulnerabilityReportsHistoryV2Migration.cs:225-241`),
  so a large history costs restarts, not data. The one of the digest lifetimes starts over each time
  (`Infrastructure/DigestLifetimes/Migrations/DigestLifetimeV1Migration.cs:39-84`), so it must fit into one start; it
  does less work per image. *Inferred.*
- **An upgrade is a downtime.** `Recreate` stops the old pod first; the new one lists every report again and
  downloads every feed again.
- **A new pod signs everybody out:** the key ring and the sessions are gone. Usually the session at the identity
  provider signs the user in again without a question (`templates/deployment.yaml:465-470`).
- **A changed secret does not restart the pod.** The secrets are environment variables, and the pod template has no
  checksum annotation. *Failure (rendered: two renders with different client secrets differ only in the Secret):* after
  rotating `authentication.oidc.clientSecret` with `helm upgrade`, the pod keeps the old secret, and sign-in fails
  when the provider drops it, until somebody restarts the pod.
- **Shutdown** has 10 seconds (`Composition/TrivyOperatorDashboard/TrivyOperatorDashboardHostConfiguration.cs:9`).

## 6. Valkey / Redis

- **Sidecar** (default): `valkey/valkey:7.2`, no password, reachable only from inside the pod, on the PVC
  (`templates/deployment.yaml:443-460`). It has no resource settings and no probe of its own.
- **Durability:** `--save 60 100` writes a snapshot when at least 100 keys changed, and a normal stop writes one too.
  A crash loses the changes since the last snapshot, which on a quiet cluster can be old. There is no backup, and
  `helm uninstall` deletes the volume claim, and the history with it.
- **Storage class:** `managed-csi-premium` exists only on AKS (`values.yaml:68`). Elsewhere the volume, and so the pod,
  stays Pending (inferred). An empty value renders an empty field, which selects the cluster's default class.
- **External Redis or Valkey:** set `connectionString` and `sidecar.enabled: false`. TLS and the password go into the
  same string (`ssl=True,password=…`), which is stored in the chart's Secret.
- **A restricted user (ACL): neither documented list is enough to start the app.** Both were tried with the client
  library alone (StackExchange.Redis 3.6.0) and a small fake server that applies the rules as Redis documents them; that
  the app then stops is inferred from its startup code.
  - The list of the installation guide is from 1.9 (`docs/install-doc.md:302-321`). It never grants `PING`, which the
    startup check sends. Its last line also takes `SCAN` and `SMEMBERS` back: rules count
    [from left to right](https://redis.io/docs/latest/operate/oss_and_stack/management/security/acl/), and both commands
    are in the category `@slow` ([SCAN](https://valkey.io/commands/scan/),
    [SMEMBERS](https://valkey.io/commands/smembers/)). *Reproduced:* the client cannot even connect. *Failure
    (inferred):* the startup check gives up after 60 seconds, and the app stops.
  - The wiki's candidate for 2.0 is marked as untested (`docs/wiki/Configuration-Reference.md:103-128`). It lacks
    `HMGET`, `HMSET`, `UNLINK`, `SETNX`, and `SETEX`, which the client library sends for the calls the stores make.
    *Reproduced:* the client connects, and these commands are refused. *Failure (inferred):* the second migration always
    ends with deleting a key, sent as `UNLINK`, so the app stops at its first start
    (`Infrastructure/DigestLifetimes/Migrations/DigestLifetimeV1Migration.cs:76`).
- **Scan on Demand needs Redis too,** but the chart sets the connection string only with history on (§10).

## 7. Ingress, paths, and TLS

- **TLS** ends at the ingress. In Production the sign-in cookie is always `Secure`, so authentication needs HTTPS in the
  browser.
- **Under a path** (`https://host/my-path/`), the ingress must strip the path; an NGINX example is in
  `docs/tips-and-tricks.md:44-84`. With sign-in, the backend must also know the path: `X-Forwarded-Prefix`, or
  `publicBaseUrl`, which wins (`docs/tips-and-tricks.md:90-96`).
- **Trusted proxies:** with both `forwardedHeaders` values empty (the default), anybody who reaches the pod can set the
  scheme, host, and client address (`values.yaml:91-95`).
- **Redirect addresses** to register at the provider: `<public base url>/signin-oidc` and
  `<public base url>/signout-callback-oidc` (`values.yaml:98`).
- **Anonymous by default:** the ingress is on and sign-in is off, so a default install shows all findings to everybody
  who reaches the host.

## 8. Optional modes

| Mode | Values | Works with this chart? |
|------|--------|------------------------|
| **Own kubeconfig** | `kubernetes.kubeConfigFileName`, `kubeConfigPath`, `kubeConfigSecretName` | **No:** mounted at the wrong path (§10) |
| **Multi-context** | the same, and `useDefaultContext: false` | **No,** as it needs the kubeconfig. Without one, only the pod's own cluster is offered |
| **File repository** | `fileRepository.enabled: true`, `pvcName`, `basePath` | **No:** reads a random part of the kinds (§10) |
| **Scan on Demand** | `scanOnDemand.enabled: true`; create the namespace first | Yes, with history on |
| **Sign-in** | `authentication.enabled: true`, `authority`, `clientId`, and a client secret | Yes; the chart refuses to render without them (`templates/deployment.yaml:139-146`) |

- **File repository mode** also needs the user id of Trivy Operator (10000) and an affinity to its node, because its
  volume is ReadWriteOnce (`docs/install-doc.md:325-341`). It needs no RBAC.
- **What each mode switches off** is in [architecture.md](architecture.md) §3.

## 9. Observability in the cluster

- **Metrics:** set `openTelemetry.enabled: true` **and** `prometheusExporterPort: 8901`. With OpenTelemetry on and the
  port empty, the app does not start (map, risk 1). This contradicts the advice not to use the port together with OTLP
  (`docs/install-doc.md:345`, `docs/wiki/Observability.md:42`).
- **The metrics port serves the whole app,** not only `/metrics`: both ports lead to the same pipeline
  (`TrivyOperatorDashboardHostConfiguration.cs:20-37`). With the chart, port 8901 is open even with OpenTelemetry off,
  because an empty setting counts as set (line 27; inferred). A network policy that lets Prometheus in on 8901 therefore
  also opens the pages and the API.
- **An alert on new CVEs** is in `docs/tips-and-tricks.md:98-120`. Its labels match the code
  (`Application/History/VulnerabilityReportsHistory/Metrics/VulnerabilityReportsHistoryMetrics.cs:47-54`).
- **Logs** go to the console. A log file needs a writable volume, which the chart cannot add
  ([operations.md](operations.md) §4).

## 10. Defects and traps of the chart

The first five are the risks 1-5 of the [map](existing-system-map.md), where the evidence is.

| What you set | What happens | Way around |
|--------------|--------------|------------|
| Nothing (installed from this branch) | The 1.9 image runs and ignores the 2.0 settings | `image.tag` |
| `openTelemetry.enabled` without a port | The app stops at startup, in a loop | `prometheusExporterPort: 8901` |
| An own kubeconfig | The app does not find the file and shows its own cluster | none in the values: it needs a patched manifest |
| `scanOnDemand` on, `history` off | No Redis address; the app stops after 60 s, in a loop | `HISTORY__DISTRIBUTEDCACHE__CONNECTIONSTRING` in `extraEnvValues`, and an own Redis |
| `fileRepository.enabled` | A random part of the report kinds is read, another one after each restart | a patched manifest without the `…SUBPATH` variables |
| `serviceAccount.name` | The ClusterRoleBinding still names the default account (`templates/clusterrolebinding.yaml:12`; rendered), so the app may read no report | an own binding |
| `service.port` below 1024 | The app listens on 8900 instead, and the probes fail | keep 8900; the ingress can use 80 or 443 |
| `replicaCount` above 1 | Two pods share one ReadWriteOnce volume and one Valkey file. Inferred: the second pod waits, or both write the same file; sign-ins and scans break too | keep 1 |
| `inMemoryCache.expireInMinutes` | Nothing: the app has no such key any more | — |

## 11. Egress

By default the pod calls `api.github.com`, `endoflife.date`, `www.cisa.gov`, `api.first.org`,
`euvdservices.enisa.europa.eu`, `cveawg.mitre.org`, `api.osv.dev`, **and every registry the cluster's images come from**
(image updates). What is sent is in the outbound table of the map: the CVE ids of the cluster go to EPSS, and
repository and tag names go to the registries.

For a closed network, switch off `gitHub.serverCheckForUpdates`, `endOfLife.enabled`, `cveEnrichment.enabled`,
`cveDetails.enabled`, `advisoryDetails.enabled`, and `imageUpdates.enabled`. The note in `docs/install-doc.md:271-272`
leaves out the last one; `docs/wiki/Air-Gapped-Clusters.md` has all six, and explains mirrors and proxies.
