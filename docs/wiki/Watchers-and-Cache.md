# Watchers and Cache

> **Applies to 2.0.** This is a deep dive. For the user view, see [Watchers, Alerts and Settings](Watchers-Alerts-and-Settings).

> **TL;DR** The dashboard never asks the cluster "what is there?" when you open a page. At start it **lists** every Trivy report once, then **watches** for changes, and keeps everything **in memory**. Pages read memory only. A failure never empties the memory: the data is dropped only when Kubernetes says the history is gone (410) or the watcher is stopped. The price is RAM (SBOMs are the heavy part) and a single replica. A second, smaller kind of cache holds **on-request** data (namespaces, other contexts, CVE details) and clears itself when idle.

## The pipeline

Every report kind has its own pipeline, built the same way:

```mermaid
flowchart LR
    K[(Kubernetes API)] -->|list pages, then watch| W[Watch session]
    W -->|events| P[Publisher]
    P -->|namespace policy| Q[Bounded queue]
    Q --> D[Dispatcher]
    D --> S[Store updater]
    D --> ST[Watcher state and alerts]
    D --> X[Collectors: history, digests, details, EOL, updates]
    S --> C[(Memory)]
```

- **Watch session**: one list-and-watch loop for one *scope* (a cluster-wide scope, or one namespace). It lists in **pages**, then watches from the last `resourceVersion`. It only publishes events; it decides nothing about colours or alerts.
- **Publisher**: stamps each event with its location and applies the **namespace policy** one last time.
- **Queue**: a **bounded** queue per kind (`queues.capacity`, default 100). When it is full, the watch session **waits**: that is the back pressure. A slow consumer slows the reading, it never loses events.
- **Dispatcher**: one reader per queue, so events of a kind are processed **in order**. It hands each event to the *processors*, in stages.
- **Processors**: the store updater (the data you browse), the watcher state and the alert (the [Watcher Status](Watchers-Alerts-and-Settings#watcher-status) page and the bell), the metrics, and the collectors that other features hang on the same events: the details stores, [History](History), digest lifetimes, end-of-life subjects, [Image Updates](Image-Updates) subjects.

Because everything hangs on the events, **a new feature does not add a new reader of the cluster**; it adds a processor.

## What a watch session does

| Moment | What happens |
|---|---|
| Start | Waits for a free slot (`watchers.maxConcurrentInitialLists`, default 2), so a big cluster does not run every first list at once. Yellow: *Throttled*, then *Listing* |
| Initial list | Pages of `watchers.resourceListPageSize` (default 100); big kinds can have their own size (`resourceListPageSizes`, for example `SbomReport: 20`). Each page is published as it arrives |
| End of the list | An *Initialized* event: the watcher turns green |
| Watch | Receives added, modified and deleted events; every event moves the `resourceVersion`, so a resumed watch does not replay what was already processed. A watch lasts at most `watchers.watchTimeoutInSeconds` (the chart sets **600**; the application's own default is 300) and is then reopened; one that ends with no event is not a failure, but is not allowed to spin |
| A failure | The watcher publishes an *Error* with its category and waits (backoff, see below). **The data and the `resourceVersion` are kept.** The watch is resumed |
| A failure in the middle of the paged initial list | The **same page** is retried in place when that makes sense, so the pages already published stay valid |
| **410 Gone** | The `resourceVersion` (or the continue token) is gone. The watcher publishes *Flushed*, the stores drop what that scope holds, and a full list follows |
| Stop (recreate, shutdown) | *Flushed* too: the data of that scope is dropped |
| A malformed object | *Skipped*, logged once (not on every re-list). It is a data problem, so the watcher's colour does not change |

**Why keep the data on errors?** A network blip or an API server restart is common; showing an empty dashboard for it would be worse than showing data a few seconds old. The *Last Event* column and the colour tell you how fresh it is.

**Why flush on 410?** After a 410 the dashboard cannot know what it missed (deletions especially). The only correct state is a fresh list; so it drops the old one first, rather than mixing.

### Failures, classified

| Category | Retry | Red? |
|---|---|---|
| **Gone** (410) | The first one re-lists at once; repeated ones back off | Never |
| **Throttled** (429) | The server's `Retry-After` | Never |
| **Forbidden** (403), **NotFound** (404) | Fixed: `permanentFailureRetrySeconds` (300) | **At once** |
| Anything else (network, 5xx, timeout, 401) | Exponential from `retryBaseDelaySeconds` (1) up to `retryMaxDelaySeconds` (60), with jitter (half fixed, half random) | After `redAfterConsecutiveFailures` (5) in a row, or `redAfterSeconds` (300) of failing |

The delay is never shorter than a `Retry-After` the server sent. Any sign of health (a listed page, a received event) resets the streak.

### The watchdog and the probes

A watch can hang without any error (a dead connection, a proxy that dropped it silently). Two guards cover that:

- **The watchdog** runs **every minute**. A **green** watcher with no event for longer than `watchTimeoutInSeconds × 1.1 + 60` (**720 s**, 12 minutes, with the chart's 600; 390 s with the application's own 300) is **recreated**: stopped (its data flushed) and started again, with a warning in the log. Red watchers retry by themselves, and yellow ones wait for their slot, so the watchdog leaves them alone. A quiet cluster does not trigger it: a (re)opened watch counts as an event, and so do bookmarks.
- **The liveness probe** (`/healthz/live`) fails when a green watcher has been silent for longer than `watchTimeoutInSeconds × 1.1 + 120` (**780 s** with the chart's 600; 450 s with 300), that is, when the watchdog **did not manage** to fix it. Kubernetes then restarts the pod. The margin is on purpose: the watchdog gets its chance first.
- **The readiness probe** (`/healthz/ready`) **always answers ready** today (the check is a placeholder in the code). The pod gets traffic while the first lists are still running; pages are partial until the watchers are green.

Both endpoints are open to anonymous callers, also with [authentication](Authentication) on, so the probes work.

## Which namespaces

The **namespace policy** is fixed at startup from two chart values and one internal rule:

| Setting | Effect |
|---|---|
| none | **Cluster wide**: one watcher per report kind for all namespaces. Needs cluster-wide RBAC |
| `kubernetes.namespaceList` | **Per namespace**: one watcher per kind **and namespace**. A namespace the account cannot read shows as a red, Forbidden watcher |
| `kubernetes.excludedNamespaceList` | Excluded namespaces are filtered **on the server** (a field selector `metadata.namespace!=...`), so their objects are never even sent |
| Reserved namespaces | Used by internal features (the namespace of [Scan On Demand](Scan-On-Demand-Internals)), always excluded, so the dashboard does not report on its own scan pods |

An exclusion **wins** over an inclusion (a warning says so). A list that leaves nothing to watch **stops the start-up** with a message naming the setting. Cluster-scoped kinds (the `Cluster...` reports) are not affected by namespaces.

Namespace **names** for the menus and filters are not watched: they are listed on request and kept in a short-lived cache (below). The 2.0 code does not have a "namespaces watcher"; the older docs, which say that `namespaceList` disables it, describe 1.x.

## What is kept in memory

One report per image digest is the unit the pages show. In memory, each is two parts:

- a **slim entry**: what tables, filters and widgets need, always ready;
- the **details**, **compressed** (Brotli over MemoryPack) and decoded only when a page asks for them (an image dialog, a CSV export).

On top of that, data that many reports share (vulnerability definitions, SBOM packages, security checks) is kept **once** in a **details store** and referenced, not repeated per report. The details have their own **housekeeping**: every `details.housekeepingIntervalInSeconds` (600) it drops the details that **no stored report references** and that were not touched in the last `graceInHours` (1). The history of fixed versions has a longer grace (72 h), because removing it would make the next sighting count as new.

When two events for the same digest race, the entries are **merged**: a newer report replaces the details; an older one only refreshes the slim entry.

> **Memory is the limit that matters, not CPU.** SBOM reports are by far the largest objects. The list path is typed-first and avoids holding a page twice precisely for that reason. If your peak at start-up is high, lower the page size of `SbomReport` (a smaller page, a lower peak) before raising the memory limit. See [Sizing](Sizing).

## The other caches

Everything above is the *resident* data. A few things are loaded **on request** and kept in an **expiring** cache, which is cleared **as a whole** (not per entry):

| Slice | What | Cleared when |
|---|---|---|
| `Namespaces` | The namespace list | Idle 10 min, or 30 min after the first read |
| `MultiContextReports` | Reports of a **non default** context ( `kubernetes.useDefaultContext: false`): no watchers, read on request, slower | Idle 10 min, or 30 min |
| `FileRepositoryReports` | Reports read from a file repository | Idle 10 min, or 60 min |
| `CveDetails` | Answers of the CVE provider ([CVE Enrichment](CVE-Enrichment-and-End-of-Life#cve-details)) | Idle 10 min, or 24 h |

*Idle* means "not read for N minutes" (this frees memory of what nobody uses); *max age* counts from the first read after a clear, even while in use (this bounds how old the data can get). The timer runs only while the cache is in use.

> **A setting that does nothing.** The chart's `inMemoryCache.expireInMinutes` is passed as `INMEMORYCACHE__EXPIREINMINUTES`, but the application reads only the four slices above (`InMemoryCache:Namespaces:ExpireInMinutes`, and so on). I found no code that reads the flat value, so the chart value looks **ineffective**. To change a slice, use `extraEnvValues` (for example `INMEMORYCACHE__NAMESPACES__EXPIREINMINUTES`); I did not run that. Worth a fix in the chart.

The other caches of the app are separate and are explained where they belong: the CVE enrichment and end-of-life data ([CVE Enrichment](CVE-Enrichment-and-End-of-Life#how-it-runs)), the History snapshots in Valkey/Redis ([History Internals](History-Internals)), the scan results ([Scan On Demand Internals](Scan-On-Demand-Internals)).

## Consequences worth knowing

- **One replica.** The memory is per pod; two pods would hold two copies, with their own alert state and sessions. See [OIDC and Sessions](OIDC-and-Sessions#why-one-replica) and `docs/work/multi-replica-app.md` (unsupported).
- **A restart reloads everything.** Until the first lists end, pages are partial and watchers are yellow. The readiness probe does not wait for it (see above).
- **The pages show what the cluster told the dashboard**, so a page can be at most as fresh as the *Last Event* of its watcher.
- **Memory grows with the cluster**, not with the number of users: ten people on one page cost almost nothing, ten thousand images do.
- **RBAC is part of the design**: a watcher without `list` or `watch` is red at once (403), not slow.

## See also

- [Watchers, Alerts and Settings](Watchers-Alerts-and-Settings): the same machine, seen from the UI.
- [Sizing](Sizing) and [Configuration Reference](Configuration-Reference).
- [Troubleshooting](Troubleshooting).

*Read in the 2.0 code: the watch session loop, the failure categories and retry rules, the queue, the dispatcher and the store updater, the namespace policy, the entry shape and codec, the details housekeeping, the expiring caches and their defaults, and the chart value for `inMemoryCache`. Not run: any of it against a cluster; the memory remarks come from the project's own notes. Not verified: the exact list of processors per kind, that a quiet cluster really keeps its watchers green through the bookmark and reconnect events (read in the code, not observed), and that a changed `extraEnvValues` slice is honoured.*
