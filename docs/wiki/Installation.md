# Installation

**TL;DR** Install the Helm chart with a values file that sets your ingress host and your storage class. The dashboard then needs nothing more than read access to Trivy's reports. Run exactly one replica. The two traps are the default storage class (Azure-only) and an ingress path (needs a rewrite).

Just want to try it? Use the [Quick Start](Quick-Start) instead.

## What you need

| | |
|---|---|
| **Trivy Operator** | already installed and producing reports |
| **Helm** | 3.8 or later (the chart is an OCI chart) |
| **An ingress controller** | only if you want to reach it from outside the cluster |
| **A storage class** | for the history volume (see [the storage trap](#the-storage-class-trap)) |

### What it is allowed to do

The chart creates a `ClusterRole` that only reads:

| apiGroup | resources | verbs |
|---|---|---|
| (core) | `namespaces` | `get`, `watch`, `list` |
| `aquasecurity.github.io` | `*` | `get`, `watch`, `list` |

It watches `namespaces` so it can start (or stop) the report watchers when namespaces appear (or disappear). If your cluster will not grant `watch` on namespaces, keep the second row and set `kubernetes.namespaceList` instead: that switches the namespace watcher off.

It does not read pods or secrets. The only exception is [Scan On Demand](Scan-On-Demand), which can create pods in one reserved namespace (and the chart can create that narrow `Role` for you).

## Step by step

**1. Pick a chart version** from the [GitHub Container Registry list](https://github.com/raoulx24/trivy-operator-dashboard/pkgs/container/charts%2Ftrivy-operator-dashboard).

**2. Write a values file** with only what you change. Defaults are in [values.yaml](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/deploy/helm/trivy-operator-dashboard/values.yaml). A typical one:

```yaml
ingress:
  enabled: true
  className: nginx
  hosts:
    - host: trivy.example.com
      paths:
        - path: /
          pathType: ImplementationSpecific
  tls:
    - secretName: trivy-tls
      hosts:
        - trivy.example.com

history:
  distributedCache:
    sidecar:
      pvc:
        storageClassName: <a storage class of your cluster>

publicBaseUrl: "https://trivy.example.com"
```

**3. Create the TLS secret** (if the ingress terminates TLS):

```sh
kubectl create secret tls trivy-tls --cert=path/to/cert/file --key=path/to/key/file -n trivy-operator-dashboard
```

**4. Install:**

```sh
helm install trivy-operator-dashboard \
  oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard \
  --version <chart-version> \
  -n trivy-operator-dashboard --create-namespace \
  -f my-values.yaml
```

> **No Helm?** `deploy/static/trivy-operator-dashboard.yaml` in the repository is the chart rendered with its default values. To read the chart itself, `helm pull oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard --version <chart-version>` downloads it.

**5. Check that it works:**

1. The pod becomes ready (the probes are `/healthz/ready` and `/healthz/live`).
2. Open the address. The **Home** page shows data as soon as the watchers finish their first list.
3. Open **Watcher Status**. Every watcher should be green; a red one tells you why.

> **Screenshot placeholder:** Watcher Status, every watcher green. (1920×1080, taken at the end.)

What the colours mean: [Watchers, Alerts and Settings](Watchers-Alerts-and-Settings#watcher-status).

## Decisions you make at install time

| Question | If yes | If no |
|---|---|---|
| Do I want **history** (and Scan On Demand)? | Keep `history.enabled: true`. Use the bundled Valkey sidecar (recommended), or point `history.distributedCache.connectionString` to your own Valkey or Redis | `history.enabled: false`. You lose History and the Home widgets that need it; Scan On Demand, if on, still gets the sidecar |
| Do I want a **sign-in**? | See [Authentication](Authentication); it also needs `publicBaseUrl` and `forwardedHeaders` | The dashboard is open to anyone who can reach it. Keep it internal, or put a proxy in front |
| Do I need **all namespaces**? | Default. Needs `watch` on namespaces | Set `kubernetes.namespaceList` (include only those) or `kubernetes.excludedNamespaceList` (ignore those) |
| Do I need **all report kinds**? | Default | Switch kinds off under `enabledTrivyReports`; they are then not watched at all |
| Is the cluster **air-gapped**? | See [Air-Gapped Clusters](Air-Gapped-Clusters) | Nothing to do |

## Good to know

- **The service listens on port 8900**, plain HTTP. TLS ends at the ingress.
- **Everything is kept in memory.** After a restart the dashboard reads the reports again. History survives only if the Valkey volume does.
- **Memory is the main sizing question.** The chart suggests, commented out in `values.yaml`:

  ```yaml
  resources:
    requests: { cpu: 100m, memory: 384Mi }
    limits:   { cpu: 1000m, memory: 384Mi }
  ```

  That is comfortable for a few hundred scanned images (about 500 is a safe estimate). SBOM reports are the large ones. See [Sizing](Sizing).
- **The default `imagePullPolicy` is `Always`.** Fine for a tag you trust; pin the tag or the digest in your values if you want repeatable installs.

## Tricky bits

### The storage class trap

With history enabled, the chart deploys a Valkey sidecar on a 10 Gi volume, using the storage class `managed-csi-premium`. That class exists on Azure AKS and almost nowhere else. On any other cluster the volume stays `Pending` and the pod never starts. Always set `history.distributedCache.sidecar.pvc.storageClassName` (`kubectl get storageclass` lists the choices).

If you persist history, use block storage. NFS-like file systems were not validated.

### One replica, really

Cache, sessions and Scan On Demand processing all live in the pod. A second replica would show half-warm caches, sign users in and out, and process the same scans twice. Keep `replicaCount: 1`.

### Trust the ingress, and only the ingress

Behind an ingress, the dashboard learns the real client address and scheme from `X-Forwarded-*` headers. With `forwardedHeaders.knownNetworks` and `knownProxies` both empty, **anyone who can reach the pod directly can fake them**. That matters most with a sign-in on, where the client address goes into audit logs. Set `knownNetworks` to your ingress controller's pod CIDR.

### Serving it under a path

The dashboard can live under a path such as `https://my-host/my-path/`, but the ingress **must strip the path**. Controllers differ; this is the NGINX version:

```yaml
apiVersion: networking.k8s.io/v1
kind: Ingress
metadata:
  annotations:
    nginx.ingress.kubernetes.io/rewrite-target: /$2
    nginx.ingress.kubernetes.io/use-regex: "true"
spec:
  ingressClassName: nginx
  rules:
  - host: my-host
    http:
      paths:
      - backend:
          service:
            name: trivy-operator-dashboard
            port:
              number: 8900
        path: /my-path(/|$)(.*)
        pathType: ImplementationSpecific
```

The parts that matter are the two annotations, the regex path and `ImplementationSpecific`. Open `https://my-host/my-path/`; the trailing slash matters. Traefik, HAProxy, Istio and others have their own rewrite syntax: check your controller's documentation.

With a [sign-in](Authentication), the backend also has to know the path to build its redirect addresses. Either have the ingress send `X-Forwarded-Prefix` (NGINX: `nginx.ingress.kubernetes.io/x-forwarded-prefix: /my-path`), or set `publicBaseUrl: https://my-host/my-path`. The latter wins.

## Other ways to connect

Both of these are experimental. Most installations should use neither.

### A kubeconfig instead of the service account

By default the dashboard uses the pod's own service account. You can give it a kubeconfig:

```sh
kubectl create secret generic <kubeConfigSecretName> --from-file=<kubeConfigFileName>=path/to/file
```

then set `kubernetes.kubeConfigSecretName`, `kubeConfigFileName` and `kubeConfigPath` (the folder where the secret is mounted, for example `/opt/tod/kube`).

- **Every context in the file must really work**: authentication plugins (kubelogin, aws-iam-authenticator, gcloud, OIDC, Vault...), reachable clusters, RBAC, valid certificates, unexpired tokens.
- `kubeConfigFileName` must be the key in the secret. A mismatch **blocks the pod from starting**.
- A malformed file falls back to the defaults.
- With `kubernetes.useDefaultContext: true`, only the default context is used and the watchers run. With `false`, all contexts are offered but there are no watchers ("passthrough mode"), and **every request is slower**, because most of them query all namespaces directly.

### Reading Trivy's files instead of the API

Trivy Operator can export its reports to a persistent volume (`alternateReportStorage`). The dashboard can read those files instead of querying Kubernetes:

```yaml
fileRepository:
  enabled: true

securityContext:
  runAsNonRoot: true
  runAsUser: 10000
```

- The volume is ReadWriteOnce, so the dashboard must run on the **same node** as Trivy Operator. Set `affinity`.
- The `kubernetes.*` settings are ignored (only `enabledTrivyReports` still applies), and no RBAC is needed.
- Trivy's own feature is not mature: not every report is available as a file, and the files are not cleaned up. Only reports with a non-empty `*CrSubpath` value work.
- **No Home page data, no Scan On Demand, no Image Updates.** They need the default Kubernetes context.

## Next

- [Upgrading](Upgrading), including what changed from 1.9 to 2.0.
- [Authentication](Authentication), if the dashboard will be reachable by more than you.
- [Configuration Reference](Configuration-Reference) for every setting.
- [Observability](Observability) for logging, metrics and tracing.
