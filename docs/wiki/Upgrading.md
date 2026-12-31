# Upgrading

**TL;DR** A normal `helm upgrade` with your values file. Coming from 1.9, do three things: move your report on/off switches to their new place, decide about the new features that call the internet by default, and reset your saved table layouts if a table looks odd.

> **Applies to:** 1.9 → 2.0. Later upgrades will get their own section here.

## The upgrade itself

```sh
helm upgrade trivy-operator-dashboard \
  oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard \
  --version <chart-version> \
  -n trivy-operator-dashboard \
  -f my-values.yaml
```

Before you run it, compare your values file with the new defaults, because new keys appear in almost every section:

```sh
helm show values oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard --version <chart-version>
```

### What a restart does

The dashboard is a single pod, so an upgrade restarts it. Expect a short gap, then:

| What | After the restart |
|---|---|
| Report cache | Rebuilt from the Kubernetes API. Home fills in within moments; big SBOMs take a little longer |
| History | Kept, **if** the Valkey volume is kept (the sidecar's PVC, or your own Valkey/Redis). From 1.9: an image without a report for more than 3 days loses its history a few hours after the upgrade, see `history.retention.deleteStaleImagesAfterDays` |
| Sign-in sessions | Dropped. Users sign in again, silently if the identity provider's own session is still alive |
| Image Updates | Re-checked from scratch (the results are in memory only), spread out over time |
| Scan On Demand results | Kept (they are in Valkey/Redis) |
| Your browser settings | Kept (table layouts, Home filters, toggles; they live in your browser) |

## From 1.9 to 2.0

### 1. Move the report switches (the only breaking change)

In 1.9, each report kind was switched on or off under `kubernetes.trivyUse...Report`. In 2.0 those values are **ignored**, and they live under `enabledTrivyReports`. If you had turned some off and do not move them, **every report kind comes back on** (and every report kind gets watched, which costs memory).

The new name is the old one without `trivyUse`, starting with a lowercase letter:

| 1.9 (ignored in 2.0) | 2.0 |
|---|---|
| `kubernetes.trivyUseVulnerabilityReport` | `enabledTrivyReports.vulnerabilityReport` |
| `kubernetes.trivyUseConfigAuditReport` | `enabledTrivyReports.configAuditReport` |
| `kubernetes.trivyUseClusterSbomReport` | `enabledTrivyReports.clusterSbomReport` |
| ...and the eight other kinds, same pattern | |

These eleven keys are the only ones removed from the chart values between 1.9.0 and now. The full list of kinds is in the [Configuration Reference](Configuration-Reference#which-reports-are-active).

### 2. Decide about the new outbound calls

Five new features are **on by default** and talk to the internet. If your cluster is allowed to, nothing to do. If it is not, switch them off before the upgrade:

| Feature | Value | Calls |
|---|---|---|
| [Image Updates](Image-Updates) | `imageUpdates.enabled` | the registries of your images |
| End of life | `endOfLife.enabled` | endoflife.date |
| CVE enrichment | `cveEnrichment.enabled` | cisa.gov, first.org, enisa.europa.eu |
| CVE details | `cveDetails.enabled` | cve.org / NVD |
| Advisory details | `advisoryDetails.enabled` | osv.dev |

For the full picture, see [Air-Gapped Clusters](Air-Gapped-Clusters). The version check against GitHub (`gitHub.serverCheckForUpdates`) was already there in 1.9.

### 3. Reset the saved table layouts

Tables remember their column order, sizes, sorts and filters in your browser. **A lot of tables had their columns changed in 2.0**, mostly in subtle ways. Subtle, but enough that a saved layout from 1.9 can clash with the new one.

The symptom is simple: **a table that looks wrong** (odd column widths, a column squeezed to nothing or missing, headers not matching the data). The cure is simple too: open **Settings → Table States** and use **Clear Selected** or **Clear All**. The tables then return to their defaults. Nothing but the layout is lost.

> **Screenshot placeholder:** Settings, Table States panel with Clear Selected and Clear All. (1920×1080, taken at the end.)

It is worth doing once after upgrading, even if nothing looks wrong yet. Every user does this in their own browser, because the layouts are stored there.

### What is new, and off unless you ask for it

Nothing below needs action. It is listed so you know what exists.

| New in 2.0 | Default | Page |
|---|---|---|
| Sign-in with OpenID Connect | off | [Authentication](Authentication) |
| Scan On Demand | off | [Scan On Demand](Scan-On-Demand) |
| Image Updates, end of life, CVE enrichment and details | **on** (see above) | [Image Updates](Image-Updates), [CVE Enrichment and End of Life](CVE-Enrichment-and-End-of-Life) |
| The redesigned Home page with its widgets | on | [Home Page Widgets](Home-Page-Widgets) |
| New settings: `publicBaseUrl`, `cors`, `forwardedHeaders`, `watchers`, `digestLifetimes` | sensible defaults | [Configuration Reference](Configuration-Reference) |
| `kubernetes.excludedNamespaceList` | empty | [Installation](Installation#decisions-you-make-at-install-time) |

### What was replaced

The **Dependency tree** ("Trivy Reports Dependency") is gone. The [Image overview](Image-Overview) replaces it, with the same entry points (Vulnerability, Exposed Secrets, SBOM and History pages) and much more in it.

### Permissions

The chart's read-only `ClusterRole` is unchanged. Only enabling Scan On Demand adds something: a small `Role` in the scan namespace, which the chart creates when you turn it on.

## Rolling back

`helm rollback` works as for any release, and the report cache is rebuilt as on any restart.

**The 1.9 history is still there.** On the first start, 2.0 copies the history to a new layout (per image digest instead of per namespace) and leaves the old entries as they were. After a rollback, 1.9 finds its history as it was before the upgrade; what 2.0 recorded in the meantime is not in it. (Read from the code of both versions; a real rollback was not tried.)

Two things to know:

- **Upgrading again after a rollback does not copy the history again.** The copy is done once. What 1.9 recorded between the rollback and the second upgrade does not show in 2.0. To start over, restore a copy of the Valkey volume from before the first upgrade.
- **The old entries take memory until a later release removes them,** about as much as your 1.9 history did. To remove them sooner, see [History Internals](History-Internals#removing-the-19-entries).

A copy of the Valkey volume before the upgrade is still the safest way back.

## If something is off after the upgrade

| What you see | Do this |
|---|---|
| A table with odd column sizes, or a missing column | Settings → Table States → Clear |
| A report kind that should be off is back | Move the switch to `enabledTrivyReports` (step 1) |
| Outbound connection errors in an isolated cluster | Switch off the new features (step 2) |
| Anything else | [Troubleshooting](Troubleshooting) |
