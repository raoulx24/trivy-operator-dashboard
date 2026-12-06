# Scan On Demand

Scan an image that is not (yet) running in your cluster. You give an image reference and pick the report types; the dashboard asks Trivy Operator to scan it. The results are kept for a while and shown in the same tables as the regular reports.

Find it in the menu under **Tools → Scan on Demand** (greyed out when the feature is off).

## How it works

1. You submit an image (for example `nginx:1.29`) and the report types (vulnerabilities, exposed secrets, SBOM).
2. The dashboard creates a bare pod in a **dedicated namespace**. The pod has an init container that never ends (by default `registry.k8s.io/pause`), so the scanned image is **never pulled by the kubelet and never runs**.
3. Trivy Operator sees the pod and scans the image as for any workload. It pulls the image itself, with the pod's credentials (its `imagePullSecrets` and its service account's).
4. When the first selected report appears, the dashboard waits a short grace period for the others, copies them to Redis/Valkey (keyed by digest), and deletes the pod. Deleting the pod also deletes Trivy's reports.
5. The result stays for `resultTtlHours` (7 days by default), or until you delete it.

The scan namespace is excluded from the regular pipeline: scan pods and their reports never show up in the normal pages, the history or the Home widgets.

## Scan states

| State | Meaning |
|---|---|
| Pending | accepted, waiting for a free slot (`maxConcurrentScans`) |
| Running | the pod exists, waiting for the reports |
| Completed | the selected reports were collected; a requested type that Trivy did not produce is marked missing (for example exposed secrets disabled in Trivy Operator) |
| Failed | the pod was refused (missing service account, quota, admission...) or failed (for example the init image could not be pulled) |
| Timed out | no selected report within `scanTimeoutSeconds`: usually the image does not exist, the registry refused Trivy's pull, or Trivy Operator does not watch the scan namespace |
| Cancelled | cancelled by a user while pending or running; nothing is stored |

> **Why "Timed out" and not a precise reason.** The image is pulled by Trivy's scan job, not by the scan pod. A failed pull leaves nothing in the scan namespace to read, so the dashboard only sees that no report arrives.

## Requirements

- **Redis/Valkey.** Scans and results are stored there, using the history's connection. See [Configuration](Configuration#history); keep `history.enabled: true`.
- **Default context and no file repository**, as for the history.
- **A dedicated namespace, created by you.** The dashboard never creates namespaces. Do not use one that runs anything else.
- **Trivy Operator must scan that namespace.** If it has `targetNamespaces` or `excludeNamespaces`, include it.
- **RBAC in the scan namespace only** (the chart can create it).
- **A single dashboard replica**: two would process the same scans.

At startup the dashboard checks the namespace, the pod template and the permissions. If a check fails, scan on demand is turned **off** (the rest of the app keeps running), and the reason is logged and returned by `/api/backend-settings` as `scanOnDemandUnavailableReason`.

## Setup

1. Create the namespace (and optionally a service account and a pull secret):

   ```yaml
   apiVersion: v1
   kind: Namespace
   metadata:
     name: trivy-scans
   ---
   apiVersion: v1
   kind: ServiceAccount
   metadata:
     name: trivy-scan
     namespace: trivy-scans
   imagePullSecrets:
     - name: my-registry
   ```

   ```sh
   kubectl create secret docker-registry my-registry -n trivy-scans \
     --docker-server=myregistry.azurecr.io --docker-username=<user> --docker-password=<password>
   ```

2. Switch the feature on in your values:

   ```yaml
   history:
     enabled: true

   scanOnDemand:
     enabled: true
     namespaceName: trivy-scans
     serviceAccountName: trivy-scan
     rbac:
       create: true      # Role + RoleBinding in the scan namespace: pods create, get, list, delete
   ```

3. Make sure Trivy Operator watches `trivy-scans`.

## Values

| Value | Default | Description |
|---|---|---|
| `scanOnDemand.enabled` | `false` | turns the feature on |
| `namespaceName` | `trivy-scans` | the dedicated scan namespace. **Not created by the chart** |
| `serviceAccountName` | empty | service account of the scan pods (its `imagePullSecrets` are used by Trivy). Empty: the namespace's `default`. Must exist |
| `imagePullSecretName` | empty | a pull secret put on the scan pods; must exist in the scan namespace |
| `initContainerImage` | `registry.k8s.io/pause:3.10` | the blocking init container. Mirror it for air-gapped clusters |
| `initContainerCommand` | `[]` | empty for `pause`; for an image like alpine, `["tail", "-f", "/dev/null"]` |
| `allowedReportTypes` | `VulnerabilityReport,ExposedSecretReport,SbomReport` | the types a user may pick |
| `registryAllowList` | empty | registries that may be scanned: exact (`myregistry.io`) or a leading wildcard (`*.azurecr.io`). Empty: all. Docker Hub is `docker.io` |
| `registryDenyList` | empty | same format; wins over the allow list |
| `scanTimeoutSeconds` | `900` | no selected report by then: Timed out |
| `reportsGracePeriodSeconds` | `30` | after the first selected report, how long to wait for the others |
| `resultTtlHours` | `168` | how long a result is kept |
| `maxConcurrentScans` | `3` | scan pods at the same time |
| `maxQueuedScans` | `20` | pending plus running scans; a submit beyond it is refused |
| `pollIntervalSeconds` | `5` | how often the runner checks the scans |
| `rbac.create` | `true` | the `Role` and `RoleBinding` in the scan namespace; only when `enabled` is `true` |

The pod template file is not a chart value; set it with `extraEnvValues` (`SCANONDEMAND__PODTEMPLATEFILE`), see below.

## Pull credentials

Trivy pulls the image with the credentials of the scan pod. Pick one:

- **A service account with `imagePullSecrets`** (recommended): set `serviceAccountName`. Credentials can then change without touching the dashboard.
- **A pull secret** on the pod: set `imagePullSecretName`.
- **Nothing**, for public images, or when Trivy Operator itself is set up for the registry (for example workload identity on its scan jobs).

> **Cloud registries.** On AKS, EKS and GKE the kubelet can pull with the node's identity, but Trivy's scan job does not. If scans of a cloud registry time out, configure Trivy Operator's own registry access, or use a pull secret.

## Pod template

Without a template, the scan pod has:

- `restartPolicy: Never`, `automountServiceAccountToken: false`, `enableServiceLinks: false`, `terminationGracePeriodSeconds: 0`, and an `activeDeadlineSeconds` (timeout + grace period + 5 minutes) as a safety net;
- pod security context `runAsNonRoot: true` and `seccompProfile: RuntimeDefault` (no `runAsUser`, so platforms like OpenShift can assign their own);
- both containers with no privilege escalation, a read-only root filesystem, all capabilities dropped, and small requests and limits.

A template replaces that base. It must be a bare `Pod` with at most one container and one init container. The dashboard always sets the pod name and namespace, its two labels, the restart policy, the deadline, the service account or pull secret (when set), and the init container's **name, image and command** (never taken from the template, because an init container that ends would let the scanned image run). From the template's containers only `securityContext` and `resources` are kept. Everything else in `spec` (`nodeSelector`, `tolerations`, `affinity`, `priorityClassName`...), your labels and annotations are kept as written.

> **A template is used as written.** If it gives a container no `securityContext` or `resources`, the pod gets none. The built-in defaults apply only without a template.

The template is read once at startup; an invalid one turns the feature off, with the reason. The chart has no value for extra volumes, so mounting a template file needs a patched Deployment (for example with kustomize). A full example (OpenShift restricted SCC, service mesh, dedicated nodes, mounting the file) is in the [scan on demand guide](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/docs/work/scan-on-demand.md) in the repository.

## Using it

- The page has a submit form and the list of scans. The list updates by itself (SignalR); if the connection drops, it falls back to polling.
- **Inspect** a completed scan to see the result: a header with the image, digest, OS and severity counts, and one tab per report type. The vulnerability and exposed-secret tabs are the regular tables; the SBOM tab is the regular SBOM view.
- **Re-scan** submits the same image and types again. Submitting an image that is already pending or running returns that scan.
- **Cancel** a pending or running scan: its pod is deleted and nothing is stored.
- **Delete** a finished scan removes it from the list; **Delete** in the result removes the result and all its scans.
- **Compare with running...** compares a report with the same report of an image running in the cluster. **Compare with scanned...** compares it with another scan result's.
- **Export** the SBOM as CycloneDX (JSON, XML) or SPDX.
- If the image reference resolved to another digest than its previous scan (a mutable tag such as `latest` moved), the result says "digest changed".

## Limits

- **One result per digest.** Scanning the same image again replaces the result, and the older completed scans of that digest are removed from the list. Findings can differ even if the image did not change, because the vulnerability database moves on. To keep a before and after, export first.
- Scans of a different digest of the same reference are kept and can be compared.
- A cancel request is kept in memory until the dashboard acts on it (milliseconds); it is lost if the dashboard restarts in between.
- Every user sees every scan (`requestedBy` is empty until it is filled in with the signed-in user).

## Without the feature: scan with a Deployment

If you do not enable the feature, you can trigger a scan by hand with a Deployment whose init container never ends, so the main container (the image to scan) never starts:

```yaml
apiVersion: apps/v1
kind: Deployment
metadata:
  name: simple-deployment
spec:
  replicas: 1
  selector:
    matchLabels:
      app: simple-app
  template:
    metadata:
      labels:
        app: simple-app
    spec:
      initContainers:
      - name: wait-forever
        image: alpine:latest
        command: ["sh", "-c", "tail -f /dev/null"]
      containers:
      - name: to-be-scanned-image
        image: my-image:my-tag
```

Trivy detects the image reference and produces the reports, which stay available for about 24 hours (the default TTL) after the Deployment is scaled down.
