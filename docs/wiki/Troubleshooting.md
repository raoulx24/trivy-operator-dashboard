# Troubleshooting

> **TL;DR** Look in this order: **Watcher Status** (is the cluster feed healthy?), **Home → Data health** (do the background jobs run?), then the **pod log** (`kubectl logs`). Most problems are one of five: a watcher without permission (RBAC), a Valkey that is not there, an address the backend does not know (`publicBaseUrl`), a feature that wants the internet in a closed cluster, or a pod that runs out of memory. This page lists the symptoms, the likely cause, and what to do.

## Where to look

| Place | It tells you |
|---|---|
| **Watcher Status** (menu) | Every Kubernetes watcher: green, yellow or red, the reason, and what to check ([Watchers, Alerts and Settings](Watchers-Alerts-and-Settings#watcher-status)). A red watcher also lights the **bell** |
| **Home → Data health** | Whether the other widgets can be trusted, and the background jobs with their last result ([Home Page Widgets](Home-Page-Widgets#2-data-health)) |
| **The pod log** | What happened and why, with the exception. Raise `logging.level` to `Debug` temporarily ([Observability](Observability#the-pod-log)) |
| **Log Messages** (menu) | The **browser's** own log only (frontend errors, the last 500). **It is not the pod log** |
| **Settings** | A table that looks odd: clear its saved state ([Settings](Watchers-Alerts-and-Settings#settings)) |

## No data, or some reports are missing

| Symptom | Likely cause | What to do |
|---|---|---|
| Home is empty | Trivy Operator produced no reports yet, or a watcher is failing | `kubectl get vulnerabilityreports -A`, then **Watcher Status** |
| Pages are partly filled for a while after a start | The first lists are still running (yellow watchers) | Wait; on a big cluster this takes minutes. See [Watchers and Cache](Watchers-and-Cache#what-a-watch-session-does) |
| A watcher is red: *Forbidden* | Missing RBAC | The service account needs `get`, `list`, `watch` on `aquasecurity.github.io` (the chart's ClusterRole). See [Installation](Installation#what-it-is-allowed-to-do) and [Security Model](Security-Model#what-it-can-touch-in-the-cluster) |
| A watcher is red: *Not Found* | The report kind does not exist in the cluster (Trivy Operator not installed, or that scanner is off) | Install it, or switch the kind off in `enabledTrivyReports` |
| A watcher is red: *Unauthorized* | The kubeconfig or token is rejected | A custom kubeconfig: renew its credentials. In cluster: the service account token |
| Cluster-wide watch is not allowed in your cluster | Restricted RBAC | Set `kubernetes.namespaceList` (one watcher per kind and namespace) and give the account access to those namespaces only |
| One namespace's reports are missing | It is excluded (`excludedNamespaceList`), outside `namespaceList`, or it is the reserved scan namespace | Check the values; the startup log line "Namespace policy" shows the result |
| One report kind is missing | Off in `enabledTrivyReports`, or hidden in **Settings → Trivy Reports States** | Check both columns |
| Reports you switched off in 1.9 are back | `kubernetes.trivyUse*Report` are ignored by 2.0 | Move them to `enabledTrivyReports.*` ([Upgrading](Upgrading)) |
| A watcher is yellow for a very long time | A huge first list, or it keeps failing and recovering | Watch **Items** grow; read the log; lower the page size ([Sizing](Sizing)) |
| Everything is slow | `kubernetes.useDefaultContext: false`: no watchers, reports read on request | Use the default context if you can |
| The pod does not start with a kubeconfig | `kubeConfigFileName` is not the key of the secret | They must match exactly ([Installation](Installation#a-kubeconfig-instead-of-the-service-account)) |
| The severity counts differ a little from the raw Trivy report, or a list and its detail disagree | The counters are recomputed from the shared (CVE, package) severities, and the severity filter and the SBOM list use Trivy's stored ones | Expected after a reclassification; see [Vulnerability Data Internals](Vulnerability-Data-Internals#where-trivys-numbers-still-show) |
| Table columns are tiny, missing or oddly placed | A saved layout from before an upgrade | **Settings → Table States → Clear** that table |

### The pod is restarted, or killed

| Symptom | Likely cause | What to do |
|---|---|---|
| `OOMKilled` | Out of memory. The reports live in memory, SBOMs being the largest | Raise the limit, lower `resourceListPageSizes`, switch off unused kinds ([Sizing](Sizing)) |
| Restarts with *liveness probe failed* | A green watcher was silent too long and the watchdog could not fix it | Read the log around the restart; check the network between the pod and the API server ([Watchers and Cache](Watchers-and-Cache#the-watchdog-and-the-probes)) |
| Vulnerability reports stop updating, then the pod restarts again and again | Redis/Valkey went away | [When Redis/Valkey is down](#when-redisvalkey-is-down) |
| Never becomes ready | The readiness probe always answers ready, so this is not it: look at the image pull, the volumes and the log | `kubectl describe pod` |

## Sign-in

| Symptom | Likely cause | What to do |
|---|---|---|
| `helm install` refuses | Authentication is on without an authority, client id and secret | Set all three (`clientSecret` or `existingSecret`) |
| The dashboard stops at start-up with sign-in on | Misconfiguration (unknown preset, bad timeouts, bad `publicBaseUrl`); it fails closed | The pod log names the setting |
| "Sign-in failed" page | Cancelled sign-in, provider error, or an old browser tab | The reason is in the dashboard log |
| The provider says the redirect URI is not registered | The registered address differs from what the backend built | Register `<public base url>/signin-oidc` and `/signout-callback-oidc`; set `publicBaseUrl` |
| Redirects go outside the dashboard (the path is missing) | Served under an ingress path the backend does not know | Set `publicBaseUrl` with the path, or send `X-Forwarded-Prefix` ([Recipes](Recipes#serving-under-an-ingress-path)) |
| Discovery or issuer errors | The issuer must be the public **https** address | Open `<authority>/.well-known/openid-configuration`; `issuer` must start with `https://`. Keycloak behind an ingress also needs its hostname and proxy-header options |
| The cookie is not set | The browser reaches the ingress over HTTP | Production cookies are `Secure`: use HTTPS |
| Signed out after a deploy or restart | Sessions are in memory | Expected. Users sign in again, silently if the provider session is alive |
| Every call is 401 and the page shows an error | A misconfiguration; the page stops after one retry rather than looping | Check the log and the redirect URIs |
| Cross-origin requests rejected (403) in the log | A page on another origin is calling the API, or `forwardedHeaders` / `publicBaseUrl` make the dashboard see another origin | Fix the address; add `cors.allowedOrigins` only for a real second front end ([Security Model](Security-Model#the-protections-that-are-always-on)) |
| Entra sign-in suddenly fails for everyone | The client secret expired | New secret, update the Kubernetes secret |

See [Authentication](Authentication) and [OIDC and Sessions](OIDC-and-Sessions#failures-and-what-is-logged).

## History

| Symptom | Likely cause | What to do |
|---|---|---|
| History is disabled | `history.enabled: false` | Switch it on |
| The sidecar's PVC stays *Pending* | The default storage class (`managed-csi-premium`) is an Azure class | Delete the pending claim (its name ends in `-dc-data`, see `kubectl get pvc`; it has no data yet), then upgrade with your own `storageClassName` ([Configuration Reference](Configuration-Reference#history)). An uninstall does not delete the claim |
| History disappears after a restart | The sidecar has no persistent volume | Give it a PVC |
| An image's history vanished | It was *stale* (no report) for longer than `deleteStaleImagesAfterDays` | Raise it; `0` can also delete an active image during a rescan |
| Delta counts differ slightly from the live pages | History keeps the counts of the report at the time; the live pages recompute | Expected after a reclassification ([Vulnerability Data Internals](Vulnerability-Data-Internals)) |
| The "new CVEs" alert stays silent | The CVEs came with a new image (a new digest): its first snapshot is not counted | [Observability](Observability#the-applications-own-metrics) |

### When Redis/Valkey is down

This applies when the dashboard uses Redis/Valkey: for history, or for Scan on Demand. The dashboard **waits for it, on purpose**: a report that is skipped would be a hole in the history. No alert is raised; this is what you see, in order:

1. **Vulnerability reports stop updating.** The dashboard retries the same report every 1 to 30 seconds, and the ones behind it wait. The pod log repeats `Failed to store snapshot for ... Retrying in ...`. (With history on.)
2. **The pod restarts,** after roughly 15 minutes with the default settings: the vulnerability report watchers look silent, so the liveness probe fails.
3. **The pod does not start any more.** At start-up the dashboard waits up to 60 seconds for Redis/Valkey, then stops with `Distributed Cache server is not reachable after retries.` Kubernetes shows `CrashLoopBackOff`.

**What to do:** bring Redis/Valkey back. With the sidecar, look at its log (`kubectl logs <pod> -c distributed-cache`) and at its volume: full, or not mounted. With your own server, check the connection string, the password and the network. The dashboard then goes on by itself, and reads the current reports again after a restart; a report that was replaced while the dashboard was not running is not in the history.

**If you need the dashboard before that,** set `history.enabled: false` and `scanOnDemand.enabled: false` for the time being. With the sidecar, the chart keeps the volume claim (since 2.0), so the history is there again when you switch it back on. If you come from 1.9, upgrade first and switch it off in a second step: a claim created by 1.9 is protected only after the first upgrade.

See [History](History) and [History Internals](History-Internals).

## Scan on Demand

| Symptom | Likely cause | What to do |
|---|---|---|
| The menu entry is greyed out | A start-up check failed, so the feature turned itself off | The reason is in the pod log and in `/api/backend-settings` as `scanOnDemandUnavailableReason` |
| Typical start-up failures | The namespace does not exist; the service account or pull secret is missing; the pod template is invalid; missing RBAC; file repository or non-default context | Fix and restart |
| A scan ends *Timed out* | The image does not exist; Trivy's pull was refused (a cloud registry that relies on node identity); or Trivy Operator does not watch the scan namespace | Check the image name; give Trivy Operator registry access, or use `serviceAccountName` / `imagePullSecretName`; make sure the namespace is not excluded in Trivy Operator |
| A scan ends *Failed* | The pod was refused (quota, admission, missing service account) or the init image could not be pulled | Events in the scan namespace; in a closed network mirror the init image ([Recipes](Recipes#a-mirrored-init-container-for-scan-on-demand)) |
| The previous result of the same image is gone | One result is kept per digest | Export before re-scanning if you need before and after |

See [Scan On Demand](Scan-On-Demand#when-something-is-off) and [Internals](Scan-On-Demand-Internals).

## Image Updates

| Symptom | Likely cause | What to do |
|---|---|---|
| The menu entry is greyed out | The feature is off, or the file repository or a non-default context is in use | [Image Updates](Image-Updates#requirements) |
| *Error* with 401 or 404 | The registry needs credentials, or the repository is private or not found | Add a docker-config secret (`credentialsSecretName`) |
| Errors for a registry with a private CA | The CA is not in the dashboard's trust store | Add it to the image, or mount it |
| Docker Hub is skipped, or nodes get `toomanyrequests` | The anonymous limit is per IP and shared | Add a `docker.io` credential entry |
| *Rebuilt upstream* for every tag of a mirror | The mirror re-pushed the images, so the digests differ | Do not map such a repository |
| Newer tags *Incomplete* | The tag list was cut at `maxTagsPerRepository` | Raise it, or map the repository to a faster upstream |
| The registry is not reachable from the cluster | You pull through a mirror | Add a registry mapping |

## Enrichment, CVE details and end of life

| Symptom | Likely cause | What to do |
|---|---|---|
| No KEV, EUVD or EPSS anywhere | `cveEnrichment.enabled` is off, or no outbound access | Check the jobs in **Data health** and the egress rules |
| A CVE has no EPSS chip | The source has no score for it yet (a very new CVE) | Wait |
| The Public record of the [Vulnerability overview](Vulnerability-Overview) is missing, or says not found | CVE details (for a CVE) or advisory details (for another id) are off, the id is a Debian `TEMP-...` one, or the provider does not know it | [CVE Enrichment and End of Life](CVE-Enrichment-and-End-of-Life#when-something-is-off) |
| An image has no OS support tag | The OS has no endoflife.date product, or the feature is off or not fetched yet | The same page |

## Air-gapped clusters, ingress and the bell

- **Many failing outbound calls in an air-gapped cluster.** Switch off the six features that call the internet, or mirror them ([Air-Gapped Clusters](Air-Gapped-Clusters)).
- **The page under an ingress path does not load.** The ingress must **strip** the path, and the address needs the trailing `/`. The NGINX example is in [Recipes](Recipes#serving-under-an-ingress-path).
- **The bell is lit.** A watcher has been red for long enough to raise an alert; the **Alerts** page says which, and **Watcher Status** says why. It goes away when the watcher is healthy again.
- **It is reachable by everyone.** The chart's ingress is on by default and sign-in is off ([Security Model](Security-Model#what-it-exposes)).

## If none of this helps

Open an [issue](https://github.com/raoulx24/trivy-operator-dashboard/issues) with: the dashboard version (About page), the chart values you changed (without secrets), the relevant pod log lines, and a screenshot of **Watcher Status**.

