# Sizing

> **TL;DR** **Memory is the limit that matters; CPU is not.** The dashboard keeps every report in memory, and the SBOM reports are by far the biggest. The one measurement I have, from a real cluster: about **320 MB** in total with the SBOM page size at 20 (the chart default), about **500 MB** with 100. The `values.yaml` comments advise a **384Mi** limit; that is a **tight** fit, not a comfortable one, and a pod that hits its limit is killed (OOM) and starts over. Start with a limit of **512Mi to 768Mi**, give requests equal to limits for memory, watch the real use for a few days, then trim. Do not scale out: more replicas multiply the memory.

## What is measured, and what is not

| | |
|---|---|
| **Measured** | One cluster, by the maintainer, during the 2.0 work: ~500 MB total (GC heap ~384 MB) with the SBOM page size at 100; ~320 MB total with 20. The size of that cluster was not recorded |
| **Not measured** | Any other cluster size, CPU, start-up time, the memory of the pod as the **sum** of everything (history, enrichment, the Valkey sidecar), or the effect of the shared-details store |

So read the numbers below as **how the memory behaves**, not as a table to copy. The way to get *your* number is the last section.

## What the memory holds

| Part | Grows with | Notes |
|---|---|---|
| **Vulnerability reports** | Number of images (digests) × vulnerabilities per image | A slim entry per image in memory; the details are Brotli-compressed and decoded only when a page asks. Shared definitions (a CVE, a package) are stored **once** |
| **SBOM reports** | Number of images × components per image | **The largest objects by far.** The page size of the first list matters most here |
| **Config audit, RBAC, infra, compliance, exposed secrets** | Number of workloads, roles, nodes | Smaller; switch off the kinds you never open |
| **Enrichment and end of life** | Distinct CVEs in your reports; the KEV and EUVD catalogs (thousands of entries) | A few MB to tens of MB |
| **Image updates** | Distinct image tags and their tag lists | Tag lists of big repositories can be large; capped by `maxTagsPerRepository` (10000) |
| **Alerts, jobs, caches on request** | Small | The on-request caches clear themselves when idle |
| **The .NET runtime itself** | Fixed | A baseline of tens of MB before any data |

The **peak** is at **start-up** (and after a 410 re-list), not in steady state: pages of the first list are in flight, decoded, converted and stored at the same time. That is why the page size matters more than it looks.

## The levers, in the order I would pull them

1. **Switch off report kinds you never open** (`enabledTrivyReports.*`). No watcher, no memory. Config Audit, RBAC and Infra are common candidates.
2. **Lower the page size of the big kinds** (`watchers.resourceListPageSizes`). `SbomReport: 20` is the chart default. A smaller page lowers the **peak**; it makes the first list slower, and a few more API calls.
3. **Narrow the namespaces** (`kubernetes.namespaceList`, `excludedNamespaceList`). Fewer reports, less memory, less API load.
4. **Limit how many first lists run at once** (`watchers.maxConcurrentInitialLists`, default 2). 1 gives the lowest peak, at the cost of a slower start.
5. **Keep the queue small** (`queues.capacity`, default 100). A full queue makes the watcher wait; it does not lose events.
6. **Turn off features you do not use** (`imageUpdates`, `cveEnrichment`, `endOfLife`): each holds data in memory.
7. **History is not in the pod's memory** but in Valkey: under 10 MB for the sidecar, about 15 MB per 1000 snapshots. `keepDays` and `keepLast` bound it.

The same rules, with the reasons, are in [Watchers and Cache](Watchers-and-Cache#what-is-kept-in-memory).

## Starting values

| | Requests | Limits | Why |
|---|---|---|---|
| Memory | **= the limit** | **512Mi** (small and medium clusters), **768Mi to 1Gi** (many images or SBOMs) | Memory cannot be squeezed: a pod over its limit is killed. Equal request and limit gives it a guaranteed slot |
| CPU | `100m` | **none**, or `1000m` | CPU is used in short bursts at start-up and when a lot of reports change. A tight CPU limit only slows the start |
| Valkey sidecar PVC | | `10Gi` (the default) | Far more than needed for years of history; shrink it if storage is expensive |

> **About the 384Mi advice in the values file.** It is a comment in `values.yaml`, not a default (`resources` is empty). With about 320 MB measured *in total* on one cluster, 384Mi leaves little room for the start-up peak or for growth. Treat it as a floor for a small cluster, not as a recommendation.

.NET sizes its heap from the container limit when there is one (the runtime's default is a share of it, not all of it), so a pod with **no** limit will happily use what the node has, and a pod with a **tight** limit will collect more often. Neither is an error; both are why the number you read from the pod depends on the limit you set. I did not set any GC option in the image (it is the stock `aspnet:10.0-noble-chiseled` base, started with `dotnet TrivyOperator.Dashboard.dll`).

## Other things that scale

| What | Scales with | Note |
|---|---|---|
| **Kubernetes API load** | The first list of every kind (and per namespace with `namespaceList`), after each start, each 410, and each "Recreate watcher" | Pages and the concurrency limit keep it polite |
| **Registry requests** | Image updates: distinct images, spread by the per-tick budget | `maxRequestsPerTick`, `maxConcurrentRequests` |
| **Public services** | KEV and EUVD: one download each per 6 hours; EPSS: per new CVE | |
| **Scan on demand** | Pods in the scan namespace: up to `maxConcurrentScans` (3) | Each scan is a Trivy pod and needs its own CPU and memory in the cluster |
| **Browsers** | Almost nothing per user | Pages read memory; the work is in the filters and the SignalR connections |
| **The pod** | **One replica** | Two replicas hold two copies of everything: scaling out buys availability, never capacity ([Security Model](Security-Model#the-container)) |

## Measure your own

1. **See it:** `kubectl top pod` shows the working set, which is what the OOM killer looks at. Watch it through a restart (the peak) and a quiet day (the steady state).
2. **See what holds it:** turn on the metrics ([Observability](Observability)). `trivyoperatordashboard.cache.size` tells you the number of items in each cache (by kind), and the runtime instrumentation (`openTelemetry.runtimeInstrumentationEnabled`, on by default) shows the GC heap.
3. **Try the levers one at a time:** a page size of 20 then 10; a kind off; a namespace list. Restart, and note the peak.
4. **Then set the limit** at the peak plus about a third, and keep the request equal to it.

If the pod is **killed at start-up** and works after you raise the limit, the peak was the problem: lower the page size or the concurrent lists before you keep a bigger limit forever.

## See also

- [Watchers and Cache](Watchers-and-Cache): what is kept, and the start-up peak.
- [Configuration Reference](Configuration-Reference#watchers): the watcher values.
- [Installation](Installation), [Troubleshooting](Troubleshooting).

*From the project's own measurements and notes (the two numbers above), the 2.0 chart and the options classes (the defaults and limits), and the build file (the base image). Not measured: anything about CPU, other cluster sizes, or the .NET heap behaviour of this image; the sentence about the runtime's default heap limit is general .NET behaviour, not checked in this project. The recommended starting values are my judgement from the one measurement, not a benchmark.*
