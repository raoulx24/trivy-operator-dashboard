# History

> **TL;DR** Trivy Operator only keeps the **latest** report of an image. History keeps the past: every time an image's vulnerabilities **change**, the dashboard stores a snapshot, so you can answer "what got worse since Monday?", "when did this CVE show up?" and "did the new tag fix anything?". It needs a Valkey or Redis (the chart can run one as a sidecar) and some disk. This page is the guide. How snapshots are made and removed is in [History Internals](History-Internals).

> **Screenshot placeholder:** The History page: images on the left, the snapshots of the selected image on the right. One image selected. Left: one row per image, with its first and last counts. Right: its snapshots, with what each one added or removed. (1920×1080, taken at the end.)

## What it does

- **A snapshot is made when something changes**, not on every scan. A scan that finds the same vulnerabilities only moves the *last seen* time of the current snapshot.
- Each snapshot knows what it **added** and **removed**, by severity, compared with the snapshot before it (the *delta*).
- The **first** snapshot of an image has no earlier one, so all its deltas are 0. That is why a freshly deployed image shows no drift.
- History is kept per **image digest**, and each snapshot records the namespaces that run it. A new tag is a new digest, so it starts a new history (use *Compare images* to compare the two).
- Old snapshots are removed by a retention job: by age (`keepDays`, 60 by default), but never below a minimum number of snapshots per image.

Several Home widgets are built from it (see [Home Page Widgets](Home-Page-Widgets)): *History drift*, *New images*, *New active vulnerabilities*, *Fixes now available*, and the lanes of *On a glance*. The [Image overview](Image-Overview) has a history box too. Without history those widgets say "not available".

## Turning it on

History is **on by default** in the chart, and it needs a Redis-compatible store. The recommended setup is the **Valkey sidecar** that the chart deploys in the dashboard pod, with a PVC.

```yaml
history:
  enabled: true
  retention:
    keepDays: 60
    keepLast: 2
    deleteStaleImagesAfterDays: 3
    runIntervalInMinutes: 360
  distributedCache:
    sidecar:
      enabled: true
      pvc:
        storageClassName: <your-storage-class>   # the chart default is Azure-only
        size: 10Gi
```

| Value | What it does | Default |
|---|---|---|
| `history.enabled` | Turns history on | `true` |
| `history.retention.keepDays` | Days of history to keep (minimum 1). This is also the **history window** the widgets and the *Highlight days* control use | `60` |
| `history.retention.keepLast` | Snapshots kept per image whatever their age (minimum 2), so a comparison is always possible | `2` |
| `history.retention.deleteStaleImagesAfterDays` | An image that has no vulnerability report any more (*stale*) loses its whole history after this many days. Clamped between 0 and `keepDays` | `3` |
| `history.retention.runIntervalInMinutes` | How often the retention job runs | `360` |
| `history.distributedCache.connectionString` | An existing Redis or Valkey, instead of the sidecar | local sidecar |

The full list, and the Redis ACL if your Valkey is locked down, are in [Configuration Reference](Configuration-Reference).

**Tricky:**

- **The default storage class is `managed-csi-premium`, which exists only on Azure.** On any other cluster the PVC stays *Pending* and the pod never starts. Set `storageClassName` (see [Installation](Installation)).
- **`deleteStaleImagesAfterDays: 0` deletes at once**, and can hit an image that is only waiting for Trivy Operator to rescan it. Leave a few days.
- **Disabling history also removes the Valkey sidecar**, and [Scan On Demand](Scan-On-Demand) keeps its results in the same store, so it is affected too.
- **With the chart's sidecar the volume is always a PVC** (there is no `emptyDir` option), so history survives a pod restart. Valkey saves with `--save 60 100` (RDB snapshots: after 60 seconds if at least 100 keys changed), so on a crash the last changes can be lost; a clean shutdown saves first. If you disable the sidecar, you bring your own store and its persistence.
- **Size:** about 1000 snapshots take roughly 15 MB, and the sidecar itself adds under 10 MB of memory. Growth is bounded by `keepDays` and `keepLast`.
- **60 days since 2.0.** The default of `keepDays` was 14 in 1.9. It was extended because the memory footprint of the history is low (see *Size* above). A value you set yourself is not changed. After an upgrade, the window fills up as the days pass: what 1.9 already deleted does not come back.
- **History starts when you enable it.** Nothing before that is reconstructed, and right after enabling, the "what changed" widgets are quiet by design.

## The History page

Menu: **Namespaced → Vulnerabilities History**.

### The toolbar

| Control | What it does |
|---|---|
| **Namespaces**, **Severities** | As on the other [report pages](Browsing-Reports): sent to the server, which returns the history "as if Trivy only knew" them. Default: all namespaces, Critical and High. Remembered |
| **Status** | Which images to list: **Active** (running, and changed at least once), **Fresh** (running, never changed: no drift to look at), **Stale** (not running any more). **Default: Active only** |
| **Highlight days** | A window from 0 (today only) up to the history window. Snapshots inside it are shown normally, older ones are dimmed. It is local to your browser and only changes the emphasis and the computations of the page |
| **Detailed** | Opens the Detailed page in a new tab |
| **Previous visits** (the chevron at the end of the bar) | The previous two UTC days on which you opened this page, so you can set *Highlight days* to "since I last looked". The first visit has none |

> If you are looking for a brand-new image and cannot find it, it is **Fresh**. Add it in **Status**.

### The image list (left)

One row per image digest in a namespace.

| Column | Meaning |
|---|---|
| **NS**, **Image** | Namespace, and the image with its registry, tag and digest |
| **VRs** (**C H M L U**) | The severity counts of the **Last** snapshot and of the **First** one in the highlighted window |
| **Status** | Active, Fresh or Stale (see above) |
| **Last Moment** | When the most recent scan matching this snapshot was seen |
| **Count** | How many snapshots fall inside the highlighted window, out of all retained ones for this digest (for example `3/7`). The denominator includes snapshots older than the window |
| **Delta History** | A small bar chart with **one bar per UTC day**: bars above the axis are added findings, below are removed ones, coloured by severity. Several snapshots on one day are **summed** into one bar, days without a snapshot are drawn empty, and the chart covers at least the retention window (`vrHistoryMaxAgeDays`, 14 by default), further back if older snapshots exist. Hover for the numbers |
| **Sum Deltas**, **C-Dif … U-Dif** | The total added and removed, and the same per severity, between the first and last snapshot of the window |

A bar of `+3 High, −1 Medium` on a day means that on that day three High CVEs appeared and one Medium CVE disappeared.

### The snapshots (right)

All snapshots of the selected image. The **Moment** column shows two times: when the snapshot was created, and, under *Last Seen*, the last time a scan matched it. Snapshots outside the highlighted window are dimmed, not hidden. The per-severity deltas are next to each. Sort by **Moment** to read how the CVEs evolved.

### Actions on the selected image

| Button | What it does |
|---|---|
| **Image deltas...** | Opens the compare dialog on the **snapshots of this image**, with **Walk left** and **Walk right** to step through them two by two: *what changed between each pair of neighbouring snapshots?* The sides cannot be picked freely |
| **Compare images...** | Opens the compare dialog with free selection, among the images of the **same repository and name** (all their tags) that are in the list. Use it for "old tag against new tag". Because it works on the listed images, the *Status* and *Namespaces* filters decide what can be picked |
| **Image overview** | The [Image overview](Image-Overview). For a stale image with no live report, a toast says there is nothing to show |

The compare dialog works as described in [Comparing Reports](Comparing-Reports). One difference: it compares **all severities**, whatever the toolbar says (in the demo, Medium and Low rows appear while the filter is Critical and High).

> **Screenshot placeholder:** The compare dialog, in Walk mode. Walking through the snapshots of one image, "Only modified" on. (1920×1080, taken at the end.)

## Alerting on new CVEs

A new snapshot with CVE changes, or an earlier CVE state that becomes the latest again, increments a Prometheus counter, `trivyoperatordashboard_history_cve_changes_count_cves_total`, with labels `change_type` (`added` or `dropped`), `severity` and the image (`registry`, `repository`, `tag`). The first snapshot of an image digest has nothing to compare with, so a **new image** (a new tag, usually) is not counted. A rule that fires when a High or Critical CVE is added:

```yaml
groups:
- name: trivy-operator-dashboard-alerts
  rules:
  - alert: TrivyNewHighOrCriticalCVEs
    expr: |
      increase(trivyoperatordashboard_history_cve_changes_count_cves_total{change_type="added", severity=~"high|critical"}[1h]) > 0
      or
      (trivyoperatordashboard_history_cve_changes_count_cves_total{change_type="added", severity=~"high|critical"} > 0
        unless trivyoperatordashboard_history_cve_changes_count_cves_total{change_type="added", severity=~"high|critical"} offset 1h)
    for: 0m
    labels:
      severity: warning
    annotations:
      summary: "New high/critical CVEs detected"
      description: "A new high or critical CVE was added to {{ $labels.registry }}/{{ $labels.repository }}:{{ $labels.tag }} (severity={{ $labels.severity }})."
```

The second half of the expression is needed: a series (one per image) appears only with its first change, and `increase()` does not see that first value. The alert resolves one hour after the change.

More about metrics in [Observability](Observability). Which snapshots are counted is in [History Internals](History-Internals#metrics).

## When something is off

| What you see | Why |
|---|---|
| The history widgets say "not available" | `history.enabled` is off, or the store is not reachable. See [Troubleshooting](Troubleshooting) |
| The page is empty after enabling | History only records from now on. Wait for a scan, or for a change |
| A new image is missing from the list | It is **Fresh** (no change yet). Add *Fresh* in **Status** |
| An image I removed is still there | It is **Stale**. It is deleted after `deleteStaleImagesAfterDays`, when the retention job runs |
| Fewer days than I expected | `keepDays` (60 by default) limits the history window |
| History vanished after a restart | The sidecar has no persistent volume, or the PVC was recreated |
| The pod is *Pending* after install | The default storage class does not exist on your cluster |
| Severity totals differ slightly from the live pages | History keeps the counts of the report **at the time** (every finding entry counts, repeats included); the live pages recompute severities from the shared store. See [Vulnerability Data Internals](Vulnerability-Data-Internals) |

## See also

- [History Internals](History-Internals): the snapshot rules, the delta engine, retention, the Redis ACL.
- [Home Page Widgets](Home-Page-Widgets): the widgets that read history.
- [Comparing Reports](Comparing-Reports): the compare dialog.
- [Image Overview](Image-Overview): the overview of one image.
- [Configuration Reference](Configuration-Reference): all `history.*` values.

