# Architecture

> **TL;DR** One backend pod serves the web page and the API. In its normal mode it **watches** Trivy Operator's reports in the cluster and keeps them in memory; a Valkey sidecar holds what must survive a restart (history, scan results). Two other **working models** exist for special cases: **multi-context** (several clusters from one kubeconfig, reports read on request) and **file repository** (reports read from files on Trivy Operator's volume). They are simpler, slower, and cannot do everything the normal mode does. This page is the map; each box links to its page.

## The normal mode, in one picture

```mermaid
flowchart LR
  B[Browser] -->|REST, SignalR| D[Dashboard pod]
  D -->|list and watch| K[Kubernetes API]
  K --- T[Trivy Operator reports]
  D -->|history, scans, digests| V[(Valkey sidecar)]
  D -.->|optional| R[Registries]
  D -.->|optional| E[CVE, EPSS, EOL sources]
  D -->|/metrics, OTLP| O[Your monitoring]
```

- **Browser.** An Angular page served by the dashboard itself, with no CDN and no external fonts, so it works in a closed network. REST for data, SignalR for alerts and scan progress.
- **Dashboard pod.** A .NET backend. It holds the reports in memory ([Watchers and Cache](Watchers-and-Cache)), computes everything the pages show, and runs the background jobs ([Image Updates](Image-Updates), [CVE Enrichment and End of Life](CVE-Enrichment-and-End-of-Life)).
- **Kubernetes API.** Read-only: get, list and watch on the Trivy resources. The one write is the short-lived pod of [Scan On Demand](Scan-On-Demand) ([Security Model](Security-Model#what-it-can-touch-in-the-cluster)).
- **Valkey.** [History](History), scan results, and the digest lifetimes. Without it, those features are off.
- **Optional outside calls.** Five features, all with switches ([Air-Gapped Clusters](Air-Gapped-Clusters)).

## What lives where

| Data | Where | After a restart |
|---|---|---|
| Trivy reports | Memory, compressed (a slim entry plus a details blob) | Rebuilt by the first list of each watcher |
| History snapshots, scan results, digest lifetimes | Valkey | Kept, if the sidecar has a volume |
| Sessions, alerts, watcher states | Memory | Lost: users sign in again, alerts reappear if still red |
| Namespaces, CVE details, on-request data | Expiring caches in memory | Reloaded on demand |
| Table layouts, filters | The user's browser | Kept there |

A report's life, short: a change in the cluster becomes an event, goes through a bounded queue to one dispatcher, and the stages update the store, history, metrics, alerts and the subject lists of the other features. Details in [Watchers and Cache](Watchers-and-Cache#the-pipeline).

## Three working models

Which one runs is decided **at start-up**, from the Helm values, **per report kind**:

1. a report kind switched off in `enabledTrivyReports` is **disabled**;
2. else, if `fileRepository.basePath` is set, it is read from **files** (and only if that kind has a non-empty subfolder, otherwise it is disabled);
3. else, `kubernetes.useDefaultContext` `true` (the default) is the **watch** model, and `false` is **multi-context**.

| | **Watch** (default) | **Multi-context** | **File repository** |
|---|---|---|---|
| Source of the reports | Kubernetes API, **watchers** | Kubernetes API, **listed on request**, one kubeconfig context per request | **JSON files** of Trivy Operator's volume, read whole |
| Clusters | One (the default context) | Every context in the kubeconfig, picked by the `X-Kubernetes-Context` header | One: whatever the volume holds |
| Freshness | Live | As old as the cache entry (idle 10 min, at most 30) | As old as the cache entry (idle 10 min, at most 60) |
| Memory | Everything is held all the time | Held while used, **per type, shared by all contexts** | Held while used |
| Watcher Status, alerts | Yes | No (the page says so) | No watchers exist, so nothing to show |
| History, Home widgets | Yes | **No** | **No** |
| Scan On Demand | Yes | **No** | **No** |
| Image Updates, CVE enrichment (KEV, EPSS, EUVD) | Yes | **No** | **No** |
| CVE details (the CVSS dialog) | Yes | Yes, for the CVEs of the reports read | Yes, same |
| End of life | Yes | Registered, but its subjects come from the watch pipeline, so it finds nothing | Same |
| The tables, SBOM, comparison, export | Yes | Yes | Yes (kinds with files only) |

**What the last two have in common.** Both are *request-driven*: the first request lists everything for a report kind, builds the cache, and later requests use it until it expires. One refresh lock guards the reload. There is no event stream, so nothing can compare "before" and "after": that is why **history, Home, alerts and everything built on them are watch-only**. Both are fine for a look at the reports; neither is built for a large estate.

**How they differ.**

- **Multi-context** reads *live* from the API, for the context the browser asked for. Everything for a context is listed again after the cache expires. The namespaces of a type are listed **one by one and unpaged**, so a big SBOM estate can need a lot of memory at once, and the expiration is **per type, not per context**: a busy context keeps an idle one's data alive, and an expiry drops all contexts together. A configured `namespaceList` is shared by every context.
- **File repository** reads files that Trivy Operator already wrote, so it needs **no Kubernetes permissions** for the reports and can run beside the volume, but the pod must land next to the PVC and read as the user Trivy writes with ([Configuration Reference](Configuration-Reference#reading-reports-from-files-experimental)). It is marked **experimental**, and a kind with an empty subpath does not work.

Even the features that exist in all three models behave differently: in watch mode the data is complete and current; in the other two it is only what the last on-request read returned.

Choose **watch** unless you cannot: it is the model the rest of this wiki describes, and the one the maintainer runs. The other two are there for a quick look across clusters, or where API access is not possible.

> **How this was checked.** Every row is read from the composition code (the per-feature resolvers), not seen on a running instance of each model. The end-of-life row is an inference: the feature is switched on whenever vulnerability reports are enabled, but its subjects are collected by processors of the watch pipeline, which does not run in the other two models. In the file repository model the Watcher Status page is registered when `useDefaultContext` is left at `true`, but no watcher is started.

## Constraints that shape everything

- **One replica.** The memory, sessions, alerts and scan processing belong to the pod ([Watchers and Cache](Watchers-and-Cache#consequences-worth-knowing)).
- **Read-only towards the cluster**, and it never reads pods ([Security Model](Security-Model)).
- **Memory is the budget**, so reports are stored compressed, pages are small, and unused kinds get no watcher ([Sizing](Sizing)).
- **Authentication only**, no authorization: everyone signed in sees everything ([Authentication](Authentication)).
- **A desktop application**: designed for 1920×1080; phones are best-effort.

## Where to go next

- **Operating it:** [Installation](Installation), [Configuration Reference](Configuration-Reference), [Sizing](Sizing), [Observability](Observability), [Troubleshooting](Troubleshooting).
- **Reviewing its security:** [Security Model](Security-Model), [OIDC and Sessions](OIDC-and-Sessions).
- **Understanding the data:** [Watchers and Cache](Watchers-and-Cache), [History Internals](History-Internals), [Scan On Demand Internals](Scan-On-Demand-Internals), [Image Updates Internals](Image-Updates-Internals).

*Read in the 2.0 composition code: the mode resolution and every feature's resolver, the on-request providers and their caches, and the maintainer's multi-context notes. Not run: the multi-context and file repository models against a cluster.*
