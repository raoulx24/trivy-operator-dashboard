# Home Page Widgets

> **TL;DR** The Home page is 21 small widgets, each answering one question about your cluster ("what changed since yesterday?", "which running image carries a known-exploited CVE?"). This page tells you which widget answers which question, what the filters do, and the one or two things per widget that are easy to misread. Every widget also has a **?** button with the same help inside the app.

> **Screenshot placeholder:** The full Home page, all six groups visible, when the demo data is loaded, while no widget is expanded. (1920×1080, taken at the end.)

## Which widget answers my question?

| I want to know… | Look at |
|---|---|
| What changed, day by day | [On a glance](#1-on-a-glance) |
| Whether I can trust what I see | [Data health](#2-data-health) |
| Where a given CVE, package, check or license is | [Where is…](#3-where-is) |
| Which vulnerabilities are new | [New active vulnerabilities](#4-new-active-vulnerabilities), [New images](#9-new-images) |
| Which vulnerabilities got a fix | [Fixes now available](#5-fixes-now-available), [Fix waiting time](#18-fix-waiting-time) |
| What is exploited in the wild | [Known exploited](#6-known-exploited), [Reach vs EPSS](#10-reach-vs-epss) |
| Whether secrets leaked into images | [Exposed secrets](#7-exposed-secrets) |
| Whether running images drifted | [History drift](#8-history-drift) |
| Which images to update or rebuild | [Image updates](#11-image-updates), [Rebuilds](#12-rebuilds), [Oldest running images](#14-oldest-running-images) |
| Which operating systems are running out of support | [Base OS status](#13-base-os-status) |
| Compliance and misconfiguration | [Compliance](#15-compliance), [Failing checks](#16-failing-checks) |
| Which packages to patch first | [Package hotspots](#17-package-hotspots), [Fixes now available](#5-fixes-now-available) |

## Good to know

- **Most widgets need something switched on.** History widgets need `history.enabled`; CVE data needs `cveEnrichment.enabled`; and so on. A widget that cannot work says why, in its status line (see [Unavailable widgets](#status-line-and-unavailable-widgets)).
- **All dates are UTC.** The history window is your history retention (60 days if you did not set one). See [History](History).
- **Links from widgets always open in a new browser tab**, so you keep your place on Home.
- **Nothing here is a verdict.** Counts are of vulnerability ids, images or pairs, and each widget says which. When two numbers look inconsistent, the unit differs (see the tricky bits per widget).

## Filters

The filters are in the top bar (on narrow screens they collapse into a **Filters** button). They apply to all widgets. Each widget shows a small grey line stating exactly which ones it used, for example `since 2026-12-05 (UTC) · critical/high · 2 namespaces`.

| Filter | What it does |
|---|---|
| **Changes** | The time window: *Since previous visit*, *Last 24 hours*, *Last 7 days*, *History window*. Used only by **New active vulnerabilities**, **Fixes now available** and **Known exploited**. The first two list only what appeared **in** the window. **Known exploited** is different: it lists everything exploited **now**, and the window only decides which entries are marked **new** |
| **Namespaces** | Which namespaces count. Default: all |
| **Severities** | Critical, High, Medium, Low, Unknown. Default: Critical and High. At least one stays selected |
| **Refresh** | Reloads all widgets with the same filters. Each widget also has its own refresh icon |

**Tricky:**

- *Since previous visit* means the previous **UTC day** on which you opened Home (tracked in your browser), never further back than the history window. It is greyed out when there is no earlier visit.
- Your browser remembers the Changes window (as a choice, not a date), severities, namespaces and the active-images switch. It does **not** remember which widget is expanded or anything inside a widget (search text, sorts, toggles, selected rows).

> **Screenshot placeholder:** The top filter bar open, when the Changes dropdown is expanded, while the severities are Critical and High. (1920×1080, taken at the end.)

### Expanding a widget

Most widgets have an expand button (bottom right, from 1024 px wide). Only one widget is expanded at a time: it takes about 70% of its group and the others stack beside it. `Esc` collapses it. **On a glance**, **Exposed secrets** and **Compliance** never expand.

### Status line and unavailable widgets

Under each widget: *Loading...*, *Error: ...*, *Received: ...* or *Not available: <reason>*. A widget is not available when its feature is off:

| Reason shown | Switch it on with |
|---|---|
| Vulnerability reports are not enabled | `enabledTrivyReports.vulnerabilityReport` |
| Vulnerability reports history is not enabled | `history.enabled` |
| Digest lifetimes are not enabled (they need the distributed cache) | `history.enabled` with Redis/Valkey |
| CVE enrichment is not enabled | `cveEnrichment.enabled` |
| End of life is not enabled | `endOfLife.enabled` |
| Image updates are not enabled | `imageUpdates.enabled` |
| Cluster compliance reports are not enabled | `enabledTrivyReports.clusterComplianceReport` |
| Exposed secret reports are not enabled | `enabledTrivyReports.exposedSecretReport` |
| No security assessment reports (config audit, RBAC, infra) are enabled | any of those report kinds |
| SBOM reports are not enabled | `enabledTrivyReports.sbomReport` |
| The home page data is available only for the default context | use the default context and no file repository |

All keys are described in [Configuration Reference](Configuration-Reference).

---

## 1. On a glance

**Answers:** *What changed in my cluster, day by day?*

A strip with six lanes, one square per UTC day over the whole history range: **New vulns**, **New fixes**, **Newly exploited**, **Drift**, **New images**, **Rebuilds**. Teal bars below show the days you opened Home. An orange corner marks a day with a known-exploited vulnerability. Click a square to expand the widget of that lane on that day.

**Tricky:** the lanes do not add up. A new image brings vulnerabilities that other images may already have: they count in *New images*, not in *New vulns*. A vulnerability added to a running image is *Drift*. One new vulnerability on three images is 1 in *New vulns* and 3 in *Drift* or *New images*.

**Needs:** history for most lanes, CVE enrichment for *Newly exploited*, digest lifetimes for *Rebuilds*.

## 2. Data health

**Answers:** *Can I trust the other widgets?*

Two rings: **watchers** (share of Kubernetes watchers that are green) and **services** (jobs and enrichment sources that run without errors; switched-off ones are not counted). The verdict reads *All good* or *N to look at*. It also shows how far back history and fix tracking go, a pill when a **new version** is available (or when you run a build newer than the latest release), and one dot per source (KEV, EPSS, EUVD, EOL): green is on, amber is on with errors, grey is off.

Expanded: per-report counts with first and last scan, failing watchers with what to do, version info, and the background jobs with their last result and next run.

**Tricky:** job state is kept in memory, so after a restart every job shows *not run yet* until it runs again.

## 3. Where is…

**Answers:** *Where does this CVE, package, check or license appear in my cluster?*

Four search widgets: type, press **Enter**. Only the **Namespaces** filter applies, and changing it does not re-run the search (use refresh).

| Widget | Search for | Minimum | Notes |
|---|---|---|---|
| **vulnerability** | the *start* of an id (`CVE-2024-30`, `GHSA-`) | 4 characters | A CVE reported under another id (GHSA, distro advisory) is not found by its CVE. Results show the highest severity and the counts of packages, fixable, images, namespaces and workloads |
| **package** | a name (`openssl`) or the start of a purl (`pkg:npm/axios@1.6`) | 3 characters | One row per version. Without SBOM reports only vulnerable packages are found, and there is no license data. With them, cluster-scoped reports (e.g. of the nodes) are not searched; the widget says so. Add a version to narrow |
| **check** | a check id (`KSV014`, `KSV-0014` and `AVD-KSV-0014` are the same) or part of its title (`root`) | 3 characters | A *resource* is the owner of the report (for example the Deployment): Trivy reports per resource, not per container. A namespace filter removes cluster-scoped resources |
| **license** | an SPDX id or part of a name (`MIT`) | 2 characters | Needs SBOM reports. Cluster-scoped reports are not searched |

Collapsed, they list the first results; click one to expand. Expanded, they show up to 500 matches on the left and, for the selected one, where it runs (namespaces, images) with links to the vulnerability report, the SBOM report, and Image updates (only when a newer version exists).

The **(i)** button and the **KEV/EUVD** and **EPSS** chips of a result open the [Vulnerability overview](Vulnerability-Overview). It looks at all namespaces, and counts images by digest, so its image counts can differ from this widget, which groups them by image name.

> **Screenshot placeholder:** The "Where is… vulnerability" widget expanded, when a CVE prefix has been searched, while one result is selected and its images are listed. (1920×1080, taken at the end.)

## 4. New active vulnerabilities

**Answers:** *Which active vulnerabilities showed up recently?*

A row is one vulnerability id with one package. "Active" means still present in running images. The widget shows the number of distinct new ids, how many days earlier had new ids, a stacked bar chart per day by severity (click a bar to open that day's first id), and the severity mix.

Expanded: a filterable list (sort by moment, severity or name) and the graph of where the selected id runs.

**Tricky:** a row that existed before history started recording is never "new", because its age is unknown. Right after you enable history, this widget is quiet by design.

**Filters:** Changes window, severities, namespaces. **Needs:** history.

## 5. Fixes now available

**Answers:** *Which active vulnerabilities just got a fix?*

Shows the number of ids now fixable, new fixes per day, and chips of the packages that fix the most ids (`openssl 3 ids` means updating openssl fixes three ids: start there). Expanded: a list with *fix appeared* dates and the graph of where each id runs.

**Tricky:** only a fix that appeared **after** the row was first seen counts. A row that arrived with its fix already known is not here: for those, see [Fix waiting time](#18-fix-waiting-time).

**Needs:** history.

## 6. Known exploited

**Answers:** *Which running vulnerabilities are exploited in the wild?*

Those listed by **CISA KEV** or **ENISA EUVD**, whatever their severity. It shows **two things at once**: the whole current list (*now*), and, marked with a red **new** pill, the ones that became known-exploited since the window start. The window therefore does **not** shrink the list, it only highlights what is new; new ones come first, then by number of images. The small line under the widget says it, for example *1 ids, 1 new since 2026-10-14*. Expanded: exploitation data (KEV addition and due date, required action, ransomware use, EUVD date, EPSS percentile) and where it runs. When nothing is exploited it says so calmly.

**Tricky:** the severity filter does **not** apply here (the window and namespaces do). A "Low" that is being exploited is still shown. See [CVE Enrichment and End of Life](CVE-Enrichment-and-End-of-Life).

**Needs:** CVE enrichment.

## 7. Exposed secrets

**Answers:** *Which running images contain secrets?*

Secret **values are never shown**, only the secret types per image, coloured by severity, sorted worst first. Each row has buttons to open the exposed secrets report and the Image updates page. When there are none it says "No secrets in running images", with how many images were scanned and the last scan time. Only the Namespaces filter applies.

**Tip:** rotate the secret first, then rebuild the image. Rebuilding alone leaves a valid secret in the old image.

**Needs:** exposed secret reports.

## How the heatmap widgets work

[History drift](#8-history-drift), [New images](#9-new-images) and [Rebuilds](#12-rebuilds) share a look: a heatmap per day, where you click a day to filter, a teal corner marks days you visited, and an orange corner marks a day on which a known-exploited vulnerability was added. Expanded, they show a graph or a runway of the details. The next sections explain how each one counts.

## 8. History drift

**Answers:** *Did images that were already running get new vulnerabilities without anyone deploying?*

The unit is a **pair** (vulnerability id, severity) per UTC day, counted only while still active. Expanded: a graph of vulnerabilities, images and namespaces, with a line for each pair added to an image. Click nodes to isolate what is connected; **Show all** opens a table.

The **Active images only** switch is in the widget's top row. On (the default): the history of images running now. Off: also images no longer running. It is not saved: each visit starts with it on.

**Tricky:**

- A pair counts on every day it is added to some image, so the days do not sum to the number of distinct pairs.
- A new image's first snapshot is not here (it belongs to [New images](#9-new-images)).
- Cluster reports (no digest) never appear.

**Needs:** history.

## 9. New images

**Answers:** *Which images started running in the range, and what do they carry?*

Heatmap and expanded graph work like History drift.

**Tricky:**

- The vulnerabilities shown are **today's**, not those at arrival.
- An image with no pair in the selected severities is not counted.
- The first day of history looks inflated: images already running then count as first seen then.
- The "Active images only" switch does not apply.

**Needs:** history.

## 10. Reach vs EPSS

**Answers:** *Which vulnerabilities are both likely to be exploited and widespread?*

A scatter plot, one point per id: x is the number of images (log scale), y is the EPSS percentile, colour is severity, and a cross means known exploited. The **Include top N%** control keeps only the top share of percentiles (default 20%). Drag to select a region (shift adds one, click clears); click a point to expand. Expanded: the selected ids in a list, with details and fixes.

**Tricky:** only ids **with** an EPSS score are plotted. A missing point means "no score", not "no risk". The widget asks the server for at most **500** ids, the highest EPSS first.

**Needs:** CVE enrichment.

> **Screenshot placeholder:** The Reach vs EPSS scatter plot, when the default top 20% is on, while a region is selected by dragging. (1920×1080, taken at the end.)

## 11. Image updates

**Answers:** *Which running images have a newer patch or minor tag?*

The unit is one tag of a running digest. The widget shows the number with a newer patch, how many of them have a **published fix**, a newer minor, and **rebuilt upstream**. A list is ranked by published fixes. A **coverage line** (`Checked 29 of 132 · 103 skipped · 0 failed · 0 pending`) makes sure a zero cannot be mistaken for "not checked". Expanded: a table with a search and toggles for patch, minor, major and rebuilt.

**Tricky:** "published fix" means the vulnerability report lists a fixed version. It does not prove that the newer tag contains it.

How images are checked, and why some are skipped: [Image Updates](Image-Updates).

**Needs:** Image updates enabled.

## 12. Rebuilds

**Answers:** *Which running tags got another image under the same name?*

A rebuild is a tag seen under a new digest. It was **found by** the registry check or by the cluster (a vulnerability report), whichever saw it first. Pills:

| Pill | Meaning |
|---|---|
| **Ahead** | The registry points the tag to a build that does not run here (for example a cache serving the old one) |
| **Mixed** | Two builds of the tag run now |
| **Floating** | A tag expected to move (`latest`, `main`) |
| **Rescan pending** | A workload's last report predates the rebuild |

The heatmap has a violet corner for floating tags rebuilt often. Expanded: a runway with one row per tag and its builds.

**Tricky:** the range starts at the later of the recording start and the digest-lifetime retention (60 days by default). Severities do not apply.

**Needs:** digest lifetimes.

## 13. Base OS status

**Answers:** *Which operating systems do running images use, and how long will they get fixes?*

One row per OS cycle (Alpine 3.19 covers 3.19.0 and 3.19.1). A runway bar runs to the end-of-life date; a dashed line is today.

| State | Meaning |
|---|---|
| **EOL** | End of life has passed |
| **Risky** | EOL in less than 30 days |
| **EOAS** | Active support ended; security fixes only until EOL |
| **Supported** | None of the above |

Expanded: choose which states to list (default EOL and Risky), with images, namespaces and workloads per cycle, and **Show all images** (a table with Export to CSV, ignoring the namespaces filter; other expanded widgets with a "show all" list have it too).

**Tricky:** cycles with no end-of-life data are not shown. A missing row is not a "Supported" row.

**Needs:** end-of-life data. See [CVE Enrichment and End of Life](CVE-Enrichment-and-End-of-Life).

## 14. Oldest running images

**Answers:** *Which images have run the longest?*

The bar colour is the image's highest severity; a dashed line marks 90 days. Expanded: all images sortable by age, severity, ids or reach, and details with OS and EOL.

**Tricky:**

- Age counts from when history first saw the **digest**, not from the image build. It is never longer than the history.
- Counts are **distinct** vulnerability ids in the selected severities, over the whole image.

**Needs:** digest lifetimes.

## 15. Compliance

**Answers:** *How compliant is the cluster?*

One ring per cluster compliance report (CIS, NSA, PSS...): the share of controls that pass. Click a ring for its five worst failing controls and a button to the Compliance reports page.

**Tricky:** it is cluster-wide, so neither namespaces nor severities apply, and there is no "since last visit" (compliance has no history yet).

**Needs:** cluster compliance reports.

## 16. Failing checks

**Answers:** *Which security checks fail across the widest share of the cluster?*

From config audit, RBAC and infra assessment reports. Collapsed: a grid of distinct checks by family (config, rbac, infra) and severity, and the most widespread checks as bars. Expanded: every check with remediation and failing resources.

**Tricky:**

- **Failing / evaluated is an estimate.** Trivy keeps only failures, so a kind where everything passes is not counted.
- All workload kinds count as one kind, as do Role and ClusterRole.
- A faint, dashed bar means fewer than 5 evaluated resources, so the share is shaky.

## 17. Package hotspots

**Answers:** *Which packages bring the most vulnerabilities?*

A bar is the number of vulnerability ids on one scale: teal has a fix, grey has none yet. Expanded: up to 100 packages and, for the selected one, its versions with the images running each, and its ids with the fix.

**Tricky:**

- Packages are counted **without** their version.
- The ids of a package are read from its 8 most widespread versions, so a long tail of rare versions can add ids that are not shown.

**Tip:** version sprawl hurts. One version fewer is one fewer to patch.

## 18. Fix waiting time

**Answers:** *Which vulnerabilities could I already fix, and for how long?*

Buckets: under 7 days, 7-30, 30-90, 90 and more. Expanded: every id as a bar (log scale), grouped by id, package or image, sorted by wait or reach.

**Tricky:**

- "Fix known since" is a **lower bound** of the wait (hence the ≥ sign).
- Rows without history have no date, go last and are left out of the buckets (shown as "N without date").
- An id is in the bucket of its longest-waiting package.

---

## See also

- [History](History): what the history widgets are built from and how long it is kept.
- [Image overview](Image-Overview): where several widgets jump to.
- [Vulnerability overview](Vulnerability-Overview): what the (i) button and the KEV/EUVD and EPSS chips of an id open.
- [Configuration Reference](Configuration-Reference): every switch mentioned above.
- [Troubleshooting](Troubleshooting): a widget stays empty or reports an error.

