# Observability

> **TL;DR** Four ways to see the dashboard working: the **pages** themselves (Watcher Status and the *Data health* widget answer "can I trust this?"), the **pod log** (plain text on the console), **metrics** (OpenTelemetry, optional, off by default) and **traces** (the same switch). The metrics are few and chosen: **what changed** (new CVEs, new fixes, new tags), **what the OS landscape is**, and **how the pipeline and caches behave**. Use *either* the OTLP export *or* the Prometheus port, not both.

## What to look at, in order

| Question | Where |
|---|---|
| Is it loading the cluster's data? | **Watcher Status** ([Watchers, Alerts and Settings](Watchers-Alerts-and-Settings)); the bell |
| Do the background jobs run? | **Home → Data health** ([Home Page Widgets](Home-Page-Widgets#2-data-health)): jobs with their last result and next run |
| What is it doing and why did it fail? | The **pod log** |
| What changed in my cluster, over time? | **Metrics** (new CVEs, fixes, tags) |
| Is it slow or growing? | **Metrics** (HTTP durations, cache sizes, runtime) and **traces** |
| Is the browser failing? | **Log Messages** (the browser's own log) |

## The pod log

Written to the **console** (so `kubectl logs` and your log collector see it), one line per event:

```
2026-12-13 17:15:08.123 +00:00 [INF] (SourceContext) message {"Application":"...", "MachineName":"..."}
```

- **Level:** `logging.level` (`Information` by default); `Microsoft` and `System` are held at `Warning` whatever you set. Raise to `Debug` to troubleshoot, then put it back: `Debug` is chatty.
- **Properties** on every line: the application, the machine name (the pod name), the thread, and the **authenticated user** on the request line when sign-in is on.
- The request log line is written at the end of the request; `/metrics` requests are logged at the lowest level so a scraper does not fill the log.
- Secrets are not logged: registry credentials show as `file:key`, the OIDC client secret never appears.
- A file sink exists in the application's logging file but is **disabled** (`[disabled]File`); the console is the only output. Collect with your cluster's log agent. The old installation notes enable the file sink with `extraEnvValues`: `SERILOG__WRITETO__1__NAME` = `File`. Its default path is `App_Data/Logs/...` (daily files, 100 MB limit, from the config file), and the chart runs the container with a **read-only root filesystem**, so it only works with a volume mounted there, which the chart cannot add. I did not test this; prefer the console and a log agent.

What the log tells you that the pages do not: every watcher failure with its category and the delay before the retry, every recreate (a warning), cross-origin requests rejected (a warning), sign-in and session expiry, enrichment and registry errors.

## Metrics

Off by default. Switch on with `openTelemetry.enabled: true` and give **one** destination:

| Destination | Values | Use when |
|---|---|---|
| **OTLP** (a collector) | `otelEndpoint` (e.g. `http://otel-collector:4317`), `otelProtocol`: `grpc` (default) or http | You have an OpenTelemetry collector |
| **Prometheus scrape** | `prometheusExporterPort` (`8901` suggested) | You scrape with Prometheus directly. The chart then also publishes the port on the Service and adds the `prometheus.io/*` annotations |
| **Console** | `consoleEnabled: true` | A quick look; **not for production** |

> **Pick one.** With both OTLP and the Prometheus port, a backend that receives both shows every series twice. And keep the Prometheus port **inside the cluster**: `/metrics` has no sign-in ([Security Model](Security-Model#the-metrics-port)). In production `/metrics` is answered **only on that port**, never on the main one.

With the instrumentations on (both are by default): `aspNetCoreInstrumentationEnabled` adds the HTTP server metrics (request counts and durations), `runtimeInstrumentationEnabled` adds the .NET runtime (GC, heap, thread pool). Histograms use fixed bucket bounds of 200, 500, 1000 and 5000 ms; they are not a chart value.

### The application's own metrics

All are in the meter `trivyoperatordashboard.metrics`; each name starts with `trivyoperatordashboard.`:

| Name | Type | Unit | What it counts | Labels |
|---|---|---|---|---|
| `history.cve_changes.count` | counter | cves | CVEs **added** and **dropped** in new history snapshots | `change_type`, `severity`, `namespace_name`, `resource_kind` |
| `history.new_pairs.count` | counter | pairs | (CVE, package) pairs seen for the first time | `severity`, `resource_kind` |
| `history.new_fixes.count` | counter | pairs | (CVE, package) pairs whose **fix appeared** | `severity`, `resource_kind` |
| `image_updates.rebuilds.count` | counter | tags | Tags whose upstream digest changed | `registry` |
| `image_updates.newer_tags.count` | counter | tags | Newer tags that appeared for running tags | `registry`, `kind` (patch, minor, major) |
| `end_of_life.base_os.images` | gauge | images | Running images by OS support phase (eol, eoas, supported, unknown) | `context_name`, `state` |
| `watcher.processed_messages.count` | counter | events | Pipeline events processed, per watcher | `resource_kind`, `resource_level`, `context_name`, `namespace_name`, `watch_event_type`, `failure_category`, `status_code` |
| `cache.size` | gauge | items | Items in each in-memory cache of this pod | `value_kind`, `value_type` |

**The names on the wire.** In Prometheus, dots become underscores and the unit and `_total` are appended to counters, so the history counter is `trivyoperatordashboard_history_cve_changes_count_cves_total` (the one the docs and the alert below use). The others follow the same pattern; I have **not** looked at them on a live `/metrics`, so check the exact spelling in your backend before you build a dashboard.

> **A counter that may undercount.** In the 2.0 code, `history.cve_changes.count` may not be incremented for a **new** snapshot, only for recomputed or moved ones. It is recorded as a suspected regression in the project notes and is not confirmed. If your alert on new CVEs stays silent when it should not, this is the first suspect ([History Internals](History-Internals#metrics)).

### An alert on new CVEs

The rule from [History](History#alerting-on-new-cves) fires when a high or critical CVE is **added**. The counters **sum over pods and restarts**; with one replica this is fine. Use `increase(...[1h]) > 0` rather than a bare `> 0` if you do not want the alert to stay firing for as long as the series exists.

### Alert ideas that use the others

| Want to know | Metric |
|---|---|
| A new tag of a running image appeared | `image_updates.newer_tags.count`, `kind="major"` for the big ones |
| Fixes became available for something I run | `history.new_fixes.count` by severity |
| Images on an unsupported OS | `end_of_life.base_os.images`, state `eol` |
| The cluster feed is struggling | `watcher.processed_messages.count` with a `failure_category` |
| The pod is growing | `cache.size` and the runtime's heap |

## Traces

With OpenTelemetry on, spans go to the same OTLP endpoint (or the console): incoming requests (health and metrics calls are **left out**) and **outgoing HTTP calls**, so a slow registry or enrichment source shows up as a slow span. Traces need `otelEndpoint` or `consoleEnabled`; the Prometheus port carries metrics only.

## Behind more than one replica

The dashboard is a single replica by design. If you run two anyway, the counters are duplicated or split, a Service scrape alternates between pods, and alerts in memory are per pod. See [Watchers and Cache](Watchers-and-Cache#consequences-worth-knowing).

## See also

- [Configuration Reference](Configuration-Reference#observability)
- [Watchers, Alerts and Settings](Watchers-Alerts-and-Settings), [Home Page Widgets](Home-Page-Widgets)
- [Troubleshooting](Troubleshooting), [Sizing](Sizing#measure-your-own)

*Read in the 2.0 code: the log configuration and enrichment, the OpenTelemetry set-up (exporters, instrumentations, filters, buckets), the metric instruments (names, units, labels), and the Prometheus mapping rule. Not run: a collector, a scrape, or a live `/metrics`; the exported names other than the history counter are derived from the rule, not seen.*
