# Home Page Widgets

The Home page is the at-a-glance view. Each widget answers one question about your cluster, and every widget has a **?** button with its own help (answers, good to know, tricky bits).

![Home](https://raw.githubusercontent.com/raoulx24/trivy-operator-dashboard/master/docs/imgs/vr-home.png)

> The screenshot above is from an older version of the page. The widgets below are described from the current code.

## Layout

Six groups, top to bottom:

| # | Widgets |
|---|---|
| 1 | **On a glance**, **Data health** |
| 2 | **Where is… vulnerability / package / check / license** |
| 3 | **New active vulnerabilities**, **Fixes now available**, **Known exploited**, **Exposed secrets** |
| 4 | **History drift**, **New images**, **Reach vs EPSS** |
| 5 | **Image updates**, **Rebuilds**, **Base OS status**, **Oldest running images** |
| 6 | **Compliance**, **Failing checks**, **Fix waiting time**, **Package hotspots** |

## Filters

The filters live in the top bar (on narrow screens they collapse into a **Filters** button). They apply to all widgets; each widget shows a small grey line stating exactly which filters it uses, for example `since 2026-12-05 (UTC) · critical/high · 2 namespaces`.

| Filter | What it does |
|---|---|
| **Changes** | The time window. Options: *Since previous visit*, *Last 24 hours*, *Last 7 days*, *History window*. Used only by **New active vulnerabilities**, **Fixes now available** and **Known exploited**. *Since previous visit* is the previous UTC day on which you opened the Home page (tracked in your browser), never further back than the history window; it is greyed out when there is no earlier visit |
| **Namespaces** | Which namespaces count. Default: all |
| **Severities** | Critical, High, Medium, Low, Unknown. Default: Critical and High; at least one stays selected |
| **History: Active images only** | Default on. Used only by **History drift**: on means the history of images running now; off also includes stale images (no longer running) |
| **Refresh** | Reloads all widgets with the same filters. Each widget also has its own refresh icon |

All dates are **UTC**. The history window is the backend's history retention (14 days if not set).

**Remembered in your browser:** the Changes window (as a choice, not a date), severities, namespaces, and the active-images switch. **Not remembered:** which widget is expanded, and anything inside a widget (search text, sorts, toggles, selected rows).

### Expanding

Most widgets have an expand button (bottom right, from 1024 px wide and up). Only one widget is expanded at a time; it takes about 70% of its group and the others stack beside it. `Esc` collapses it. **On a glance**, **Exposed secrets** and **Compliance** never expand.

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

Links from widgets to report pages always open in a **new browser tab**.

## 1. On a glance

*What changed in my cluster, day by day?* A strip with six lanes, one square per UTC day over the whole history range: **New vulns**, **New fixes**, **Newly exploited**, **Drift**, **New images**, **Rebuilds**. Teal bars below show the days you opened the Home page. An orange corner marks a day with a known-exploited vulnerability. Click a square to expand the widget of that lane on that day.

> **The lanes do not add up.** A new image brings vulnerabilities that other images may already have: they are in *New images*, not *New vulns*. A vulnerability added to a running image is *Drift*. One new vulnerability on three images is 1 in *New vulns* and 3 in *Drift* or *New images*.

Needs history for most lanes, CVE enrichment for *Newly exploited*, digest lifetimes for *Rebuilds*.

## 2. Data health

*Can I trust the other widgets?* Two rings: **watchers** (share of Kubernetes watchers that are green) and **services** (jobs and enrichment sources that run without errors; switched-off ones are not counted), and a verdict, *All good* or *N to look at* (watchers not green, sources with errors, jobs whose last run failed). It also shows how far back history and fix tracking go, a pill when a **new version** is available (or when you run a build newer than the latest release), and a dot per source (KEV, EPSS, EUVD, EOL): green on, amber on with errors, grey off. Expanded: per-report counts and first/last scan, failing watchers with what to do, version info, and the background jobs with their last result and next run.

Job state is in memory, so after a restart all jobs show *not run yet*.

## 3-6. Where is…

Four search widgets: type, press **Enter**. Only the **Namespaces** filter applies, and changing it does not re-run the search (use refresh).

| Widget | Search for | Minimum | Notes |
|---|---|---|---|
| **vulnerability** | the *start* of an id (`CVE-2024-30`, `GHSA-`) | 4 characters | A CVE reported under another id (GHSA, distro advisory) is not found by its CVE. Results show the highest severity, and counts of packages, fixable, images, namespaces and workloads |
| **package** | a name (`openssl`) or the start of a purl (`pkg:npm/axios@1.6`) | 3 characters | One row per version. Without SBOM reports only vulnerable packages are found and there is no license data. Add a version to narrow |
| **check** | a check id (`KSV014`, `KSV-0014` and `AVD-KSV-0014` are the same) or part of its title (`root`) | 3 characters | A *resource* is the owner of the report (for example the Deployment); Trivy reports per resource, not per container. A namespace filter removes cluster-scoped resources |
| **license** | an SPDX id or part of a name (`MIT`) | 2 characters | Needs SBOM reports |

Collapsed they list the first results; click one to expand. Expanded they show up to 500 matches on the left and, for the selected one, where it runs (namespaces, images) with links to the vulnerability report, SBOM report, and Image updates (only when a newer version exists).

## 7. New active vulnerabilities

*Which active vulnerabilities showed up recently?* A row is one vulnerability id with one package. "Active" means still present in running images. A row that existed before history started recording is never new (its age is unknown). Filters: Changes window, severities, namespaces. Shows the number of distinct new ids, how many days earlier had new ids, a stacked bar chart per day by severity (click a bar to open that day's first id), and the severity mix. Expanded: a filterable list (sort by moment, severity or name) and the graph of where the selected id runs. Needs history.

## 8. Fixes now available

*Which active vulnerabilities just got a fix?* Only a fix that appeared **after** the row was first seen counts; a row that arrived with its fix is not here. Shows the number of ids now fixable, new fixes per day, and chips of the packages that fix the most ids ("`openssl 3 ids`": the ones to update first). Expanded: list with *fix appeared* dates and the graph of where each id runs. Needs history.

## 9. Known exploited

*Which running vulnerabilities are exploited in the wild?* Those listed by **CISA KEV** or **ENISA EUVD**, whatever their severity, so the severity filter does not apply (the window and namespaces do). A red **new** pill means it became known-exploited since the window start; new ones come first, then by number of images. Expanded: exploitation data (KEV addition and due date, required action, ransomware use, EUVD date, EPSS percentile) and where it runs. When nothing is exploited it says so calmly. Needs CVE enrichment.

## 10. Exposed secrets

*Which running images contain secrets?* Secret values are **never** shown, only the secret types per image, coloured by severity. Sorted worst first. Only the namespaces filter applies. Each row has buttons to open the exposed secrets report and the Image updates page. When there are none: "No secrets in running images", with how many images were scanned and the last scan time. Tip: rotate the secret first, then rebuild the image.

## 11. History drift

*Did images that were already running get new vulnerabilities without anyone deploying?* The unit is a **pair** (vulnerability id, severity) per UTC day, counted only while still active. A pair counts on every day it is added to some image, so days do not sum to distinct pairs. A new image's first snapshot is not here (see **New images**). A heatmap per day: click a day to filter; a teal corner marks days you visited, an orange corner a day a known-exploited vulnerability was added to a running image. Expanded: a graph of vulnerabilities, images and namespaces, with lines for each pair added to an image; click nodes to isolate what is connected; **Show all** opens a table. Cluster reports (no digest) never appear. Needs history.

## 12. New images

*Which images started running in the range, and what do they carry?* The vulnerabilities shown are **today's**, not those at arrival. An image with no pair in the selected severities is not counted. The first day of history looks inflated, because images already running then count as first seen then. The "Active images only" switch does not apply. Heatmap and expanded graph work like **History drift**. Needs history.

## 13. Reach vs EPSS

*Which vulnerabilities are both likely to be exploited and widespread?* A scatter plot with one point per id: x = number of images (log scale), y = EPSS percentile, colour = severity, a cross = known exploited. Only ids **with** an EPSS score are plotted. The **Include top N%** control keeps only the top share of percentiles (default 20%). Drag to select a region (shift adds one, click clears); click a point to expand. Expanded: the selected ids in a list, with details and fixes. Needs CVE enrichment.

## 14. Image updates

*Which running images have a newer patch or minor tag?* The unit is one tag of a running digest. Shows the number with a newer patch, how many of them have a **published fix** (a fixed version is listed; it does not prove the newer tag has it), a newer minor, and **rebuilt upstream**; a list ranked by published fixes; and a **coverage line** (`Checked 29 of 132 · 103 skipped · 0 failed · 0 pending`) so that a zero cannot be mistaken for "not checked". Expanded: a table with a search and toggles for patch, minor, major and rebuilt. Details of how images are checked are in [Image Updates](Image-Updates).

## 15. Rebuilds

*Which running tags got another image under the same name?* A rebuild is a tag seen under a new digest. It was **found by** the registry check or by the cluster (a vulnerability report), whichever saw it first. Pills: **Ahead** (the registry points the tag to a build that does not run here, for example a cache serving the old one), **Mixed** (two builds of the tag run now), **Floating** (a tag expected to move), **Rescan pending** (a workload's last report predates the rebuild). Heatmap per day (a violet corner marks floating tags rebuilt often). Expanded: a runway with one row per tag and its builds. The range starts at the later of the recording start and the digest-lifetime retention (60 days by default). Severities do not apply. Needs digest lifetimes.

## 16. Base OS status

*Which operating systems do running images use, and how long will they get fixes?* One row per OS cycle (Alpine 3.19 covers 3.19.0 and 3.19.1); cycles with no end-of-life data are not shown. States: **EOL** (end of life passed), **Risky** (EOL in less than 30 days), **EOAS** (active support ended, security fixes only until EOL), **Supported**. A runway bar runs to the end-of-life date; a dashed line is today. Expanded: choose which states to list (default EOL and Risky), with images, namespaces and workloads per cycle, and **Show all images** (table with CSV export, ignoring the namespaces filter). Needs end-of-life data.

## 17. Oldest running images

*Which images have run the longest?* Age counts from when history first saw the **digest**, not from the image build, so it is never longer than the history. The bar colour is the image's highest severity; a dashed line marks 90 days. Counts are **distinct** vulnerability ids in the selected severities over the whole image. Expanded: all images sortable by age, severity, ids or reach, and details with OS and EOL. Needs digest lifetimes.

## 18. Compliance

*How compliant is the cluster?* One ring per cluster compliance report (CIS, NSA, PSS...): the share of controls that pass. It is cluster-wide, so neither namespaces nor severities apply, and there is no "since last visit" (compliance has no history yet). Click a ring for its five worst failing controls, and a button to the Compliance reports page. Needs cluster compliance reports.

## 19. Failing checks

*Which security checks fail across the widest share of the cluster?* From config audit, RBAC and infra assessment reports. **Failing / evaluated is an estimate**: Trivy keeps only failures, so a kind where everything passes is not counted. All workload kinds count as one kind, as do Role and ClusterRole. A faint, dashed bar means fewer than 5 evaluated resources, so the share is shaky. Collapsed: a grid of distinct checks by family (config, rbac, infra) and severity, and the most widespread checks as bars. Expanded: every check with remediation and failing resources.

## 20. Fix waiting time

*Which vulnerabilities could I already fix, and for how long?* "Fix known since" is a **lower bound** of the wait (hence the ≥ sign). Rows without history have no date, go last and are left out of the buckets (shown as "N without date"). An id is in the bucket of its longest-waiting package. Buckets: under 7 days, 7-30, 30-90, 90 and more. Expanded: every id as a bar (log scale), grouped by id, package or image, sorted by wait or reach.

## 21. Package hotspots

*Which packages bring the most vulnerabilities?* Packages are counted **without** their version. A bar is the number of vulnerability ids on one scale: teal has a fix, grey has none yet. The ids of a package are read from its 8 most widespread versions. Expanded: up to 100 packages, and for the selected one its versions with the images running each, and its ids with the fix. Tip: version sprawl hurts; one version fewer is one fewer to patch.

---

*Facts above come from the in-app help and the widget code. Not verified: the exact number of rows visible in some collapsed lists, the default size of the **Reach vs EPSS** list, and the empty state of **Package hotspots**.*
