# Installation

The recommended way to install the dashboard is the Helm chart. It is published on GitHub Container Registry, and its source is in `deploy/helm/trivy-operator-dashboard` in the repository.

## Prerequisites

- A Kubernetes cluster with [Trivy Operator](https://github.com/aquasecurity/trivy-operator) installed and producing reports.
- `helm` 3.8 or later (OCI charts).
- An ingress controller, if you want to reach the dashboard from outside the cluster.

### Kubernetes permissions

By default the chart creates a `ClusterRole` with read-only access:

| apiGroup | resources | verbs |
|---|---|---|
| (core) | `namespaces` | `get`, `watch`, `list` |
| `aquasecurity.github.io` | `*` | `get`, `watch`, `list` |

The dashboard watches `namespaces` so it can start (or stop) the report watchers when namespaces appear (or disappear). If you cannot grant `watch` on namespaces, keep the `aquasecurity.github.io` rights and set `kubernetes.namespaceList` (see [Configuration](Configuration#kubernetes)); that disables the namespace watcher.

One optional feature needs more: [Scan On Demand](Scan-On-Demand) needs `create`, `get`, `list`, `delete` on `pods`, in one reserved namespace only (the chart can create that `Role` for you). Nothing else is needed: the dashboard does not read workloads' pods and does not read secrets.

## Install

1. **Find the chart version** you want in the [chart list on GHCR](https://github.com/raoulx24/trivy-operator-dashboard/pkgs/container/charts%2Ftrivy-operator-dashboard).

2. **Write a values file** with only what you change (`my-values.yaml`). The defaults are in [values.yaml](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/deploy/helm/trivy-operator-dashboard/values.yaml). A minimal one usually sets the ingress host:

   ```yaml
   ingress:
     enabled: true
     className: nginx
     hosts:
       - host: trivy.example.com
         paths:
           - path: /
             pathType: ImplementationSpecific
   ```

3. **(Optional) create the TLS secret** if the ingress terminates TLS, and reference it in `ingress.tls`:

   ```sh
   kubectl create secret tls trivy-tls --cert=path/to/cert/file --key=path/to/key/file
   ```

4. **Install:**

   ```sh
   helm install trivy-operator-dashboard \
     oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard \
     --version <chart-version> \
     -n trivy-operator-dashboard --create-namespace \
     -f my-values.yaml
   ```

5. **Open it.** Use the ingress address, or port-forward the service (default port `8900`):

   ```sh
   kubectl -n trivy-operator-dashboard port-forward svc/trivy-operator-dashboard 8900:8900
   ```

To inspect the chart locally instead:

```sh
helm pull oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard --version <chart-version>
tar -xzf trivy-operator-dashboard-<chart-version>.tgz
```

> **Static manifest.** `deploy/static/trivy-operator-dashboard.yaml` is a render of the chart with default values, for those who do not use Helm.

## Check that it works

1. The pod becomes ready (`/healthz/ready` is the readiness probe, `/healthz/live` the liveness probe).
2. The **Home** page shows data. Data appears as the watchers finish their first list.
3. **Watcher Status** (in the menu) shows every watcher green. A red watcher has the reason and a suggested remedy.

## Upgrading

```sh
helm upgrade trivy-operator-dashboard \
  oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard \
  --version <chart-version> -n trivy-operator-dashboard -f my-values.yaml
```

Things to know when moving to 2.0:

- The `kubernetes.trivyUse*Report` values of 1.9 are **replaced** by `enabledTrivyReports.*` and are ignored by 2.0. Without moving them, every report kind stays on.
- A restart (new pod) clears the in-memory cache and, with authentication on, signs users out.
- History survives a restart only if Valkey/Redis has a persistent volume (see [Configuration](Configuration#history)).

## Serving the dashboard under an ingress path

The dashboard supports a path such as `https://my-host/my-path/`, but the ingress **must strip the path** (a URL rewrite). The syntax differs per controller. For the NGINX Ingress Controller:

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

The important parts are the two annotations, the regex path and `pathType: ImplementationSpecific`. Then open `https://my-host/my-path/` (the trailing `/` matters).

With [authentication](Authentication-OIDC), the backend also has to know the path to build the sign-in redirect addresses. Either let the ingress send `X-Forwarded-Prefix` (NGINX: `nginx.ingress.kubernetes.io/x-forwarded-prefix: /my-path`), or set `publicBaseUrl: https://my-host/my-path`; the latter wins.

## Resources

The dashboard keeps all report data in memory to answer fast, and to avoid repeated calls to the Kubernetes API. The chart suggests (commented out in `values.yaml`):

```yaml
resources:
  requests:
    cpu: 100m
    memory: 384Mi
  limits:
    cpu: 1000m
    memory: 384Mi
```

That is enough for a few hundred scanned images (roughly 500 is a safe estimate). SBOM reports are the large ones. Adjust to your cluster, and watch memory when you have many images.

## Other ways to connect to a cluster

### A custom kubeconfig (experimental)

By default the dashboard uses the in-cluster service account. You can give it a kubeconfig instead:

```sh
kubectl create secret generic <kubeConfigSecretName> --from-file=<kubeConfigFileName>=path/to/file
```

then set `kubernetes.kubeConfigSecretName`, `kubernetes.kubeConfigFileName` and `kubernetes.kubeConfigPath`.

- Every context in the file must actually work: authentication plugins (kubelogin, aws-iam-authenticator, gcloud, OIDC, Vault...), reachable clusters, RBAC, valid certificates and unexpired tokens.
- `kubeConfigFileName` must be the key in the secret; a mismatch blocks the pod from starting.
- A malformed file falls back to the defaults.
- With `kubernetes.useDefaultContext: true` only the default context is used and the watchers run. With `false`, all contexts are available but the watchers are off ("passthrough mode") and **every request is slower**, because most of them query all namespaces directly.

### File repository (experimental)

Instead of querying Kubernetes, the dashboard can read the report files that Trivy Operator exports to a persistent volume (`alternateReportStorage`). Minimum values:

```yaml
fileRepository:
  enabled: true

securityContext:
  runAsNonRoot: true
  runAsUser: 10000
```

- The volume is ReadWriteOnce, so the dashboard has to run on the **same node** as Trivy Operator: set `affinity`.
- When enabled, the `kubernetes.*` settings are ignored (only `enabledTrivyReports` still applies), and no RBAC is needed.
- Trivy Operator's feature is not mature: not every report is available as a file, and the files are not cleaned up. Only reports with a non-empty `*CrSubpath` work.
- **Scan on demand, image updates and the other features that need the default context are unavailable** in this mode.

## Logging

Logging uses [Serilog](https://github.com/serilog/serilog); set `logging.level` to `Debug`, `Information`, `Warning` or `Error`. The file sink can be switched on with `extraEnvValues`:

```yaml
extraEnvValues:
- name: SERILOG__WRITETO__1__NAME
  value: "File"
```

Writing to container storage is discouraged: attach a volume to the pod first (not covered here). Only the Console and File sinks are present at runtime.

## Metrics and tracing

OpenTelemetry (metrics and traces) is configured in the `openTelemetry` section of the values. There is also an experimental Prometheus exporter (`openTelemetry.prometheusExporterPort`). Do not use both: OpenTelemetry already provides the metrics, and using both duplicates them. If you use the Prometheus port, keep it different from the application port (`8900`); `8901` is the suggested value.

A useful metric, `trivyoperatordashboard_history_cve_changes_count_cves_total`, counts CVEs added or removed between snapshots, by severity and namespace. See [Configuration](Configuration#alerting-on-new-cves) for an alert example.
