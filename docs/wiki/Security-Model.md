# Security Model

> **Applies to 2.0.** This page says what the dashboard can touch, what it exposes, and what it leaves to you. For sign-in, see [Authentication](Authentication) and [OIDC and Sessions](OIDC-and-Sessions).

> **TL;DR** The dashboard is a **read-only window** on Trivy Operator's reports, in one pod, with a hardened container. It reads reports and namespace names from the cluster; the only thing it **creates** in the cluster is the scan pods of [Scan On Demand](Scan-On-Demand), and only in its own namespace. **By default there is no sign-in**: whoever reaches the service sees every report. Sign-in (OIDC) is **authentication only**, not authorization: a signed-in user can see everything and use every button. Put it behind authentication and TLS, keep it to one replica, and treat what it shows (your images, packages, CVEs, exposed secrets findings) as sensitive.

## Who is trusted with what

| Party | Trust |
|---|---|
| **The cluster** | The dashboard trusts the Kubernetes API and the reports Trivy Operator writes. A user who can write reports in the cluster controls what the dashboard shows |
| **The users** | With sign-in **off**: everyone who can open the URL. With sign-in **on**: everyone the identity provider lets in. **All of them are equal**: no roles, no per-namespace views |
| **The ingress** | Trusted to terminate TLS and to set the `X-Forwarded-*` headers. Tell the dashboard which proxies those are (below) |
| **The outside services** | CISA, FIRST, ENISA, CVE.org or NVD, endoflife.date, GitHub, and the registries you check. The dashboard calls them; they never call it |

## What it can touch in the cluster

Everything comes from two chart-created objects (`clusterRbac.create`, `scanOnDemand.rbac.create`):

| Scope | Resource | Verbs | Why |
|---|---|---|---|
| Cluster | `namespaces` | get, list, watch | The namespace names for menus and filters |
| Cluster | everything in `aquasecurity.github.io` | get, list, watch | The Trivy Operator reports |
| One namespace (the scan namespace, only when scan on demand is on) | `pods` | create, get, list, delete | The scan pods |

What this means:

- **Read only on the reports**, and nothing else is read: **no secrets, no configmaps, no pods** outside the scan namespace. The dashboard never reads or watches pods of your workloads; the running digests come from the reports.
- The reports are read **in every namespace** (cluster wide), unless you set `kubernetes.namespaceList`; then only those. `kubernetes.excludedNamespaceList` is filtered **on the server**, so excluded objects never reach the pod. If you must narrow what the dashboard can read, narrow the **RBAC**, not only the lists. See [Watchers and Cache](Watchers-and-Cache#which-namespaces).
- The rule is a wildcard on the group, so it also covers any report kind Trivy Operator adds later, and any other resource in that group. You can replace it with a rule per resource if your policy requires it; I did not test a narrower role.
- The service account token **is mounted** in the pod: the watchers need it.

## The container

The chart ships a locked-down pod by default:

| Setting | Value |
|---|---|
| User | `runAsNonRoot`, `runAsUser: 1000`, `fsGroup: 1000` |
| Capabilities | `drop: [ALL]` |
| Root filesystem | **read-only** (the app writes only to mounted volumes: temp files, the data protection keys) |
| Valkey sidecar | The same: non-root, no privilege escalation, read-only root, all capabilities dropped |

The temp files and the key ring are why `/tmp` and `/data-protection-keys` are mounted as writable volumes. The image is the stock `aspnet:10.0-noble-chiseled` base (minimal, no shell) with the built application; scan it like any other.

## What it exposes

### The web port (8900)

| What | By default | With sign-in on |
|---|---|---|
| The pages and the API | Open to anyone who can reach the service | Need a signed-in user; the API answers 401, pages redirect |
| The SignalR hubs (alerts, scan on demand) | Open | Need the user; closed when the session expires |
| The static bundles (JavaScript, CSS) | Open | Open: they hold no data |
| `/healthz/live`, `/healthz/ready` | Open | Open (the probes need it) |
| Swagger | **Not served in production** | Same |

> **The chart's ingress is enabled by default**, with the host `chart-example.local`. If you set a real host and leave authentication off, the dashboard is **on the network, unauthenticated**. Either turn sign-in on, or keep the ingress off and use `kubectl port-forward`, or protect it at the ingress (basic auth, an auth proxy, a network policy).

### The metrics port

When OpenTelemetry's Prometheus exporter is on (`openTelemetry.prometheusExporterPort`, unset by default), `/metrics` is answered **only on that port**, which the Service also publishes. It is **not behind sign-in**. The metrics hold counts and names (namespaces, report kinds, job names), no report content. Keep it inside the cluster: do not route it from the ingress, and restrict it with a network policy if your cluster is shared. See [Observability](Observability).

### The protections that are always on

- **Same-origin check.** A cross-origin `POST`, `PUT`, `PATCH`, `DELETE` or **WebSocket upgrade** is rejected (403), with or without sign-in. This stops another site from making your browser press "Recreate watcher" or start a scan. It looks at `Sec-Fetch-Site` and `Origin`; requests with neither (curl, scripts) pass, which is fine because with sign-in on they need the cookie anyway. The one exception is the OIDC callback, exact path, POST only.
- **CORS** allows **no other origin** by default (`cors.allowedOrigins` is empty). Add an origin only for a real second front end.
- **Security headers** on every response: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Content-Security-Policy: frame-ancestors 'none'` (no framing, no clickjacking), `Referrer-Policy: no-referrer`. In production, **HSTS** too. There is **no script CSP**.
- **Cookies** (with sign-in on): `__Host-` prefix, `HttpOnly`, `Secure`, `SameSite=Lax`. Details in [OIDC and Sessions](OIDC-and-Sessions).
- **Forwarded headers.** The dashboard needs them to know its public address, but `X-Forwarded-*` can be forged by whoever reaches the pod directly. With `forwardedHeaders.knownNetworks` and `knownProxies` **both empty (the default), anybody is trusted**. With sign-in on, set them to your ingress controller.

## What sign-in does not do

- **No authorization.** There are no roles, groups or per-namespace rules; the dashboard reads the claims only to show a name and roles in the menu. A signed-in user sees every namespace and every report.
- **Buttons are not guarded.** Any signed-in user can **recreate a watcher**, **rebuild** the enrichment, **start a scan** (this makes your cluster pull and scan an image you name), trigger an image-updates run, and clear their own caches. All of these are harmless to your data, but they cost CPU, memory, registry rate limit and API calls.
- **No audit of who did what.** Sign-in and expiry are logged (see [Authentication](Authentication#using-it)); the actions are not tied to a user. The "requested by" field of a scan exists and is never filled in.
- **A scan can be aimed anywhere Trivy can reach.** Narrow it with the registry lists of Scan On Demand ([details](Scan-On-Demand-Internals#security-notes)).

If you need per-user views, put another gate in front (an auth proxy with its own rules) or run one dashboard per team with a `namespaceList` each.

## Secrets and sensitive data

| What | Where it lives | Note |
|---|---|---|
| OIDC client secret | The chart's secret, or **your existing secret** (recommended, `existingSecret`) | Never in a ConfigMap, never logged |
| NVD API key | Same: chart secret or `existingSecret` | |
| Registry credentials (image updates, scan on demand) | A docker-config secret you create, mounted as a **file** | The logs show `file:key` only, never the value |
| Valkey connection string | The chart's secret | The sidecar listens on **localhost**, with **no password**: anything else in the pod can use it. An external Valkey should have its own credentials and TLS in the connection string |
| Session keys (data protection) | `emptyDir` in the pod | New keys after a restart: everyone signs in again |
| The id token | Kept inside the session cookie's server-side ticket | The access and refresh tokens are **not kept** |
| Reports, SBOMs, history, scan results | Pod memory; History and scan results also in Valkey, on the PVC if enabled | Not encrypted at rest by the dashboard. Use encrypted storage |

**What the data itself reveals.** The dashboard shows which images you run, where, with which packages and versions, which CVEs they carry and which are exposed, the base OS, and (exposed secret reports) *that* a secret was found in a file. That is a map of your weak points; treat the dashboard like the reports it shows. The CSV exports carry the same data out of the browser. Whether the secret **value** is masked in an exposed-secret finding is decided by Trivy, not by the dashboard; check one of your own reports before you decide who may see that page. (I did not check this.)

## The outside world

Only the dashboard pod makes outbound calls, and only the features you leave on:

| Host | For | Switch |
|---|---|---|
| `www.cisa.gov`, `api.first.org`, `euvdservices.enisa.europa.eu` | CVE enrichment | `cveEnrichment.enabled` |
| `cveawg.mitre.org` or `services.nvd.nist.gov` | CVE details | `cveDetails.enabled` |
| `endoflife.date` | End of life | `endOfLife.enabled` |
| `api.github.com` | The "is there a new version" check | `gitHub.serverCheckForUpdates` |
| The registries of your images | Image updates | `imageUpdates.enabled` |
| The registries of the images you scan | Scan on demand (from the scan pod, by Trivy) | `scanOnDemand.enabled` |

What leaves the cluster: the CVE ids asked about, the OS names as product names, and image names and tags in the registry requests. Never the reports themselves. For a closed network, see [Air-Gapped Clusters](Air-Gapped-Clusters).

## A hardening checklist

1. **Turn sign-in on**, or do not expose the service. Never both "ingress on a real host" and "sign-in off" ([Authentication](Authentication)).
2. **TLS at the ingress**, and set `publicBaseUrl` to the https address.
3. **Set `forwardedHeaders.knownNetworks`** to your ingress controller.
4. **Keep the metrics port inside the cluster**; add a network policy.
5. Put the secrets in **existing secrets**, not in values files that end up in Git.
6. **One replica**, and keep the Valkey sidecar's PVC on encrypted storage.
7. **Narrow the namespaces** (and the RBAC) if the dashboard should not see everything.
8. Switch off the **outbound features** you do not use, and use the registry lists of Scan On Demand.
9. Update: the dashboard is not magic about its own image's CVEs.

## What it does not claim

- It is **not a multi-tenant** product, and it is not a policy engine. It shows reports; it does not block, fix or admit anything.
- It has **no write path** to your workloads, no admission webhook, no remediation.
- Findings are only as good as Trivy's database and Trivy Operator's scans.

## See also

- [Authentication](Authentication), [OIDC and Sessions](OIDC-and-Sessions)
- [Scan On Demand Internals](Scan-On-Demand-Internals#security-notes)
- [Watchers and Cache](Watchers-and-Cache)
- [Installation](Installation), [Troubleshooting](Troubleshooting)

*Read in the 2.0 chart and code: the ClusterRole and Role, the pod and container security contexts, the middleware order, the same-origin rule, CORS, the headers, the Swagger and metrics rules, the secret template, the forwarded-headers default, the ingress default, and the health endpoints. Not run: any of it on a cluster; no network policy, penetration test or narrower RBAC was tried. Not checked: whether Trivy masks the value in exposed-secret findings, and the HSTS header on the wire.*
