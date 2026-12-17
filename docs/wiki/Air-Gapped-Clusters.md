# Air-Gapped Clusters

> **TL;DR** The dashboard works without internet, because its core job (reading Trivy Operator's reports from the cluster) needs none. Six **optional** features call public services; in a closed network switch them off, point them at internal mirrors, or let them through an outbound **proxy** (if Trivy can fetch its database, you probably have one). Otherwise they retry and fill the log with warnings. The page itself loads **nothing** from the internet. You also have to bring in the **images** the chart uses.

## What needs the internet, and what does not

| Feature | Calls | Without it |
|---|---|---|
| **Reports, History, SBOMs, Compare, Home** | Nothing outside the cluster | Works fully |
| **CVE enrichment** (KEV, EPSS, EUVD) | `www.cisa.gov`, `api.first.org`, `euvdservices.enisa.europa.eu` | No exploited tags, no EPSS chips; the *Known exploited* and *Reach vs EPSS* widgets have nothing to show |
| **CVE details** | `cveawg.mitre.org` or `services.nvd.nist.gov` | No Public record of a CVE in the [Vulnerability overview](Vulnerability-Overview) (its cluster part needs no outbound call) |
| **Advisory details** | `api.osv.dev` | No Public record of the ids that are not CVEs (GHSA, GO, DLA...) |
| **End of life** | `endoflife.date` | No OS support tags, no *Base OS status* data |
| **Image updates** | The registries of your images | No update checks; the Updates page and widget have nothing to show |
| **Version check** | `api.github.com` | The About page cannot say whether a newer release exists |
| **Scan on demand** | Nothing from the dashboard; the **image** is pulled by Trivy, from your registry | Works, if the registry is reachable and Trivy Operator has its vulnerability database |

The browser needs nothing either: the front end is served by the dashboard, and its fonts, icons and scripts are bundled (no external fonts, CDN or script URL was found in the front-end sources). Links on the About page, and the references of a CVE, are plain links that only open when clicked.

## Option 1: switch them off

```yaml
cveEnrichment:
  enabled: false
cveDetails:
  enabled: false
advisoryDetails:
  enabled: false
endOfLife:
  enabled: false
imageUpdates:
  enabled: false
gitHub:
  serverCheckForUpdates: false
```

This is the simplest, and it is what most closed clusters want. Switch off **all six**: a feature left on does not fail loudly, it retries (after its error TTL, 15 to 30 minutes) and logs a warning each time, and its widgets stay empty or show an error status in **Data health**.

## Option 2: internal mirrors

If you can host a copy, keep the feature and change its address:

| Value | Default | Point it at |
|---|---|---|
| `cveEnrichment.kev.url` | the CISA JSON file | An internal copy of the file, refreshed by you |
| `cveEnrichment.epss.baseUrl` | `https://api.first.org/data/v1` | An internal service that answers the same API |
| `cveEnrichment.euvd.baseUrl` | `https://euvdservices.enisa.europa.eu/api` | The same |
| `cveDetails.cveOrg.baseUrl`, `cveDetails.nvd.baseUrl` | the provider APIs | The same |
| `advisoryDetails.osv.baseUrl` | `https://api.osv.dev/v1/vulns` | The same |
| `endOfLife.baseUrl` | `https://endoflife.date/api/v1` | An internal copy that serves the same API (endoflife.date can be self-hosted) |
| `imageUpdates.registryMappings` | `{}` | Your proxy or pull-through cache, e.g. `docker.io: harbor.local/v2/dockerhub-proxy` ([Image Updates](Image-Updates)) |

A mirror has to **speak the same API and return the same shape**; the dashboard does not adapt. A mirror **should work**, in theory; it was not thoroughly tested. Run it once on a test pod and look at **Data health** (every job shows its last result). For the GitHub check, the application reads two repository addresses (`GitHub:BaseTrivyDashboardRepoUrl` and `GitHub:BaseTrivyOperatorRepoUrl`); they are not chart values, so a mirror would go through `extraEnvValues`. Switching it off is easier.

## Option 3: an outbound proxy

Many closed networks are not closed at all: they allow outbound traffic **through a proxy**. If yours does, you may keep every feature on, with an allow-list on the proxy for the hosts in the table above. The dashboard has no proxy setting of its own, so the standard way is the usual environment variables of the .NET runtime, set through the chart's `extraEnvValues`:

```yaml
extraEnvValues:
  - name: HTTPS_PROXY
    value: "http://proxy.corp.local:3128"
  - name: HTTP_PROXY
    value: "http://proxy.corp.local:3128"
  - name: NO_PROXY
    value: "kubernetes.default.svc,.svc,.cluster.local,10.0.0.0/8,localhost"
```

Two cautions. **`NO_PROXY` matters as much as the proxy**: the dashboard also talks to the Kubernetes API, to registries inside your network and to Valkey, and none of those should go through the proxy; list the API server address, your cluster domains and your internal registries. And it **should work**, in theory, and was not thoroughly tested: the .NET default is to read those variables and the application sets no proxy of its own, so try it on one pod and watch **Data health**.

And a question worth asking before you decide: **how does Trivy get its own vulnerability database?** Trivy Operator's scans download the database (and the Java one) from a public registry. A cluster that can scan today already has an answer, a proxy or an internal mirror of those registries, and the dashboard's few calls can almost certainly use the same door. It is usually easier to extend an existing allow-list by a few hosts than to run a mirror for each.

## The images you have to bring in

Mirror these into your registry, and point the chart at the copies:

| Image | Value | Note |
|---|---|---|
| `ghcr.io/raoulx24/trivy-operator-dashboard` | `image.repository`, `image.tag` | The dashboard. **Set the tag explicitly**: the chart still carries 1.9.0 |
| `valkey/valkey:7.2` | `history.distributedCache.sidecar.image.name`, `tag` | The History sidecar. Or use your own Valkey and switch the sidecar off |
| `registry.k8s.io/pause:3.10` | `scanOnDemand.initContainerImage` | Only with scan on demand: the never-ending init container |
| Trivy Operator and its images | (its own chart) | Not part of this chart; Trivy Operator needs its own Trivy database, which is **its** air-gap problem, not the dashboard's |

The chart itself is an **OCI** chart: `helm pull` it where you have internet, push it to your registry, and install from there. Add `imagePullSecrets` if your registry needs them.

## What to expect after the switch-off

- **Menus and widgets** that depend on a switched-off feature either are not offered or say that the data is not available. Nothing breaks; it is just less context.
- **Data health** on Home lists the background jobs. A switched-off feature is **not started at all** (the application registers a "null" service in its place), so its jobs are simply not there; only the version check stays in the list, as *Skipped* with the reason "The check is off".
- **The log** stays quiet. If you still see warnings about outbound calls, a feature is still on; the host in the message tells which.

## Check it

1. Install with the switches above and open **Home**. The core widgets (counts, top images, History) should fill in.
2. Open **Data health**: no job should be in *Error* because of a connection (a job that is still on and cannot connect shows it there).
3. Watch the pod's network with a network policy that denies all egress except the Kubernetes API (and your registry, if you use scan on demand or image updates). The dashboard should stay green on **Watcher Status**.
4. For the browser side, open the developer tools' network tab: every request should go to the dashboard's own address.

## See also

- [Configuration Reference](Configuration-Reference#outbound-calls-and-the-switches): every switch and base URL.
- [CVE Enrichment and End of Life](CVE-Enrichment-and-End-of-Life#outbound-calls-and-air-gapped-clusters)
- [Security Model](Security-Model#the-outside-world): what leaves the cluster.
- [Installation](Installation), [Troubleshooting](Troubleshooting).

