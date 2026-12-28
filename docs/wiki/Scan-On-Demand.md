# Scan On Demand

> **TL;DR** Type an image reference, pick the report types, press **Scan**. The dashboard starts a bare pod in a **dedicated namespace**; Trivy Operator scans the image as for any workload; the dashboard copies the reports to Valkey/Redis, deletes the pod, and shows the result in the usual tables. The image is **never pulled by the kubelet and never runs**. It is off by default and needs a namespace you create. Internals (pod, states, storage, clean-up) are in [Scan On Demand Internals](Scan-On-Demand-Internals).

Find it under **Tools → Scan on Demand** (greyed out when the feature is off).

> **Screenshot placeholder:** The Scan on Demand page. (1920×1080, taken at the end.)

*The public demo greys out Scan, Re-scan, Cancel and Delete; in a real install they work.*

## What it is for

- **Before you deploy:** "does `my-image:2.0` have fewer findings than what runs now?" Scan it, then use **Compare with running...**.
- **An image you do not run (yet):** a base image, a candidate upgrade. [Image Updates](Image-Updates) has a **Scan newer** button that fills this in for you.
- **A second look:** re-scan after Trivy's database moved on.

## How it works

1. You submit an image (for example `nginx:1.29`) and the report types (vulnerabilities, exposed secrets, SBOM).
2. The dashboard creates a **bare pod** in the scan namespace. It has an init container that never ends (by default `registry.k8s.io/pause`), so the scanned image is **never pulled by the kubelet and never runs**.
3. Trivy Operator sees the pod and scans the image as for any workload. It pulls the image **itself**, with the pod's credentials (its `imagePullSecrets` and its service account's).
4. When the first selected report appears, the dashboard waits a short grace period for the others, copies them to Valkey/Redis (keyed by digest), and deletes the pod. Deleting the pod also deletes Trivy's reports.
5. The result stays for `resultTtlHours` (7 days by default), or until you delete it.

The scan namespace is excluded from the regular pipeline: scan pods and their reports never show up in the normal pages, in History or in the Home widgets.

## Using it

The toolbar is the submit form: **What to scan** (the image, `registry/repository:tag` or `@sha256:...`), **What to collect** (Vulnerabilities, Exposed secrets, SBOM; only the types the administrator allowed are offered) and **Scan**. Enter in the image field submits.

The table lists the scans. It updates by itself (SignalR); if the connection drops, it falls back to polling.

| Column | Meaning |
|---|---|
| **Inspect** | Opens the result of a completed scan |
| Image | The reference and the digest it resolved to |
| State | See below |
| Created, Took | When it was submitted and how long it ran |
| Reports | The types collected (*VR*, *ES*, *SBOM*) |
| Message | The failure reason, or **digest changed** when the same reference now resolves to another digest than its previous scan (a mutable tag such as `latest` moved) |
| Re-scan, Cancel, Delete | Row actions |

- **Re-scan** submits the same image and types again. Submitting an image that is already pending or running returns **that** scan instead of a new one.
- **Cancel** a pending or running scan: its pod is deleted and nothing is stored.
- **Delete** (row) removes the scan from the list **and its result**, the reports collected for the image. It works only on a **finished** scan (completed, failed, timed out, cancelled); a pending or running one has to be **cancelled** first. A failed, timed out or cancelled scan has no result, so only its row goes.

### The result

> **Screenshot placeholder:** A scan result. (1920×1080, taken at the end.)

**Inspect** opens the result in the same page: the toolbar has a switcher to the other completed scans, the report tabs (*Vulnerabilities*, *Exposed secrets*, *SBOM*, each with its count), **Re-scan**, **Delete** and **All scans**. The chevron opens the image, digest, OS, dates and severity counts. The tabs are the regular tables, so everything in [Browsing Reports](Browsing-Reports) and [SBOM Reports](SBOM-Reports) works here.

- **Compare with running...** compares the report with the same report of an image **running in the cluster**. **Compare with scanned...** compares it with another scan result's. See [Comparing Reports and Image Overview](Comparing-Reports).
- **Export** the SBOM as CycloneDX (JSON, XML) or SPDX.
- **Delete** (in the result) removes the result **and all its scans**, so the list changes.

### Scan states

| State | Meaning |
|---|---|
| Pending | Accepted, waiting for a free slot (`maxConcurrentScans`) |
| Running | The pod exists, waiting for the reports |
| Completed | The selected reports were collected. A requested type that Trivy did not produce is marked missing (for example exposed secrets disabled in Trivy Operator) |
| Failed | The pod was refused (missing service account, quota, admission...) or failed (for example the init image could not be pulled), or the reports could not be collected |
| Timed out | No selected report within `scanTimeoutSeconds`: usually the image does not exist, the registry refused Trivy's pull, or Trivy Operator does not watch the scan namespace |
| Cancelled | Cancelled by a user while pending or running; nothing is stored |

> **Why "Timed out" and not a precise reason.** The image is pulled by Trivy's scan job, not by the scan pod. A failed pull leaves nothing in the scan namespace to read, so the dashboard only sees that no report arrives.

### Limits worth knowing

- **One result per digest.** Scanning the same image again replaces the result, and the older completed scans of that digest are removed from the list. Findings can differ even if the image did not change, because the vulnerability database moves on. To keep a before and after, export first. A scan of a **different** digest of the same reference is kept, and the two can be compared.
- A cancel request lives in memory until the dashboard acts on it (milliseconds); it is lost if the dashboard restarts in between.
- **Everyone who can open the page sees every scan.** The "requested by" field is not filled in, even with [authentication](Authentication) on.
- **The queue is bounded:** `maxQueuedScans` (pending plus running); a submit beyond it is refused.

## Requirements

- **Valkey/Redis.** Scans and results are stored there, through the connection History uses. The chart sets it up when scan on demand is on, even with the history off (with the sidecar or your own server); see [History](History#turning-it-on).
- **Default context and no file repository**, as for History.
- **A dedicated namespace, created by you.** The dashboard never creates namespaces. Do not use one that runs anything else.
- **Trivy Operator must scan that namespace.** If it has `targetNamespaces` or `excludeNamespaces`, include it.
- **RBAC in the scan namespace only** (the chart can create it): pods `create`, `get`, `list`, `delete`. Reading the reports uses the dashboard's existing cluster role.
- **A single dashboard replica**: two would process the same scans.

At startup the dashboard checks the namespace, the pod template and the permissions. If a check fails, scan on demand is turned **off** (the rest of the app keeps running), the reason is logged, and `/api/backend-settings` returns it as `scanOnDemandUnavailableReason`. The page shows that reason when you open it by its address; the menu entry is greyed out without explanation (a known gap).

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
| `scanOnDemand.enabled` | `false` | Turns the feature on |
| `namespaceName` | `trivy-scans` | The dedicated scan namespace. **Not created by the chart** |
| `serviceAccountName` | empty | Service account of the scan pods (its `imagePullSecrets` are used by Trivy). Empty: the namespace's `default`. Must exist |
| `imagePullSecretName` | empty | A pull secret put on the scan pods; must exist in the scan namespace |
| `initContainerImage` | `registry.k8s.io/pause:3.10` | The blocking init container. Mirror it for [air-gapped clusters](Air-Gapped-Clusters) |
| `initContainerCommand` | `[]` | Empty for `pause`; for an image like alpine, `["tail", "-f", "/dev/null"]` |
| `allowedReportTypes` | `VulnerabilityReport,ExposedSecretReport,SbomReport` | The types a user may pick |
| `registryAllowList` | empty | Registries that may be scanned: exact (`myregistry.io`) or a leading wildcard (`*.azurecr.io`). Empty: all. Docker Hub is `docker.io`, whatever address the image uses. An invalid entry (a scheme, a path) turns scan on demand off, with the reason |
| `registryDenyList` | empty | Same format; wins over the allow list |
| `scanTimeoutSeconds` | `900` | No selected report by then: Timed out |
| `reportsGracePeriodSeconds` | `30` | After the first selected report, how long to wait for the others |
| `resultTtlHours` | `168` | How long a result is kept |
| `maxConcurrentScans` | `3` | Scan pods at the same time |
| `maxQueuedScans` | `20` | Pending plus running scans |
| `pollIntervalSeconds` | `5` | How often the runner checks the scans |
| `rbac.create` | `true` | The `Role` and `RoleBinding` in the scan namespace; only when `enabled` is `true` |

The pod template file is not a chart value: set it with `extraEnvValues` (`SCANONDEMAND__PODTEMPLATEFILE`). All values are also in the [Configuration Reference](Configuration-Reference).

The registry lists here say what may be **pulled** by a scan. The [Image Updates](Image-Updates#settings) lists are separate: they say what the dashboard may **call**.

## Pull credentials

Trivy pulls the image with the credentials of the scan pod. Pick one:

- **A service account with `imagePullSecrets`** (recommended): set `serviceAccountName`. Credentials can then change without touching the dashboard.
- **A pull secret** on the pod: set `imagePullSecretName`.
- **Nothing**, for public images, or when Trivy Operator itself is set up for the registry (for example workload identity on its scan jobs).

> **Cloud registries.** On AKS, EKS and GKE the kubelet can pull with the node's identity, but Trivy's scan job does not. If scans of a cloud registry time out, configure Trivy Operator's own registry access, or use a pull secret.

## Pod template

Without a template the dashboard builds a locked-down pod (no privilege escalation, read-only root filesystem, all capabilities dropped, small requests and limits, `runAsNonRoot`, no service account token). Most installs need nothing else.

You need a **template** when the platform insists on something: an OpenShift security context constraint, a service mesh annotation, dedicated nodes (`nodeSelector`, `tolerations`), a priority class. A template is a bare `Pod` YAML with at most one container and one init container, read **once at startup**; an invalid one turns the feature off, with the reason.

- The dashboard always sets the pod's name and namespace, its two labels, the restart policy, the deadline, and the init container's **name, image and command**.
- From the template's containers it keeps `securityContext`, `resources` and, for the scanned container, `env`. Everything else in `spec` (`nodeSelector`, `tolerations`, `affinity`, `priorityClassName`...) and your labels and annotations are kept as written.

> **A template is used as written.** If it gives a container no `securityContext` or `resources`, the pod gets none. The built-in defaults apply only without a template.

The chart has no value for extra volumes, so mounting a template file needs a patched Deployment (for example with kustomize). Worked examples (OpenShift restricted SCC, service mesh, dedicated nodes, mounting the file) are in [Recipes](Recipes). The full rules of how the pod is built are in [Internals](Scan-On-Demand-Internals#the-scan-pod).

## When something is off

| Symptom | Likely cause |
|---|---|
| The menu entry is greyed out | Not enabled, a failed startup check (see the log and `scanOnDemandUnavailableReason`), or no default context / file repository |
| Submit refused: "Registry ... is not allowed" | The registry lists |
| Submit refused: report types not allowed | `allowedReportTypes` |
| Submit refused when the queue is full | `maxQueuedScans` |
| Stays **Pending** | `maxConcurrentScans` reached, or the pod cannot be created (a busy API server, an expired token and other errors are retried until the scan is older than the timeout) |
| **Failed**, pod refused | Missing service account, quota, admission policy (a pod template may be needed) |
| **Timed out** | The image does not exist, Trivy's pull was refused (see Pull credentials), or Trivy Operator does not watch the scan namespace |
| A requested report is missing from a **Completed** scan | That report type is disabled in Trivy Operator |

## Without the feature: scan with a Deployment

If you do not enable the feature, you can trigger a scan by hand with a Deployment whose init container never ends, so the main container (the image to scan) never starts. The example uses `alpine:latest` for the init container; you can use `registry.k8s.io/pause` (as the feature does) instead, or beside it:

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

Trivy detects the image reference and produces the reports, which stay available for about 24 hours (the default TTL) after the Deployment is scaled down. The result shows up in the regular pages, in the namespace of the Deployment.

> **Not tested:** a restart of the dashboard in the middle of a scan.

## See also

- [Scan On Demand Internals](Scan-On-Demand-Internals): the runner, the pod, storage and clean-up.
- [Image Updates](Image-Updates): *Scan newer* starts a scan here.
- [Comparing Reports](Comparing-Reports): the compare dialogs.
- [Troubleshooting](Troubleshooting).

