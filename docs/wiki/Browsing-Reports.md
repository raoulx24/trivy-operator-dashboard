# Browsing Reports

> **TL;DR** Every Trivy report kind has a **browse page** (a list on the left, the details of the selected row on the right) and a **Detailed page** (one big table, made for CSV export). This page explains how to read both, what the toolbar filters do, and why the numbers you see can differ from what you expect. The short version: **the browse pages show only Critical and High by default.**

> **Screenshot placeholder:** The Vulnerability Reports browse page. One image selected, with the default filters (Critical, High). On the right, the header of the details holds Compare with... and Image overview. (1920×1080, taken at the end.)

## Which page do I open?

The menu groups the pages by scope: **Namespaced** and **Cluster Level**. A *row* is not always the same thing, which matters when you count:

| Menu entry | A row in the list is | Details on the right |
|---|---|---|
| **Vulnerabilities** | one **image** (one digest): identical images are grouped, across namespaces and workloads | the vulnerabilities of the image |
| **Exposed Secrets** | one **image** (grouped like the vulnerabilities) | the secrets found |
| **Config Audits** | one **resource** (for example a Deployment or a ReplicaSet), in a namespace | the failed checks |
| **RBAC Assessments** | one **resource** in a namespace | the failed checks |
| **Infra Assessments** | one **resource** in a namespace | the failed checks |
| **SBOMs** | see [SBOM Reports](SBOM-Reports) (a table and a graph instead) | |
| **Vulnerabilities History** | see [History](History) | |
| **Cluster Level** entries | the same, for resources that have no namespace (nodes, cluster roles…) | |
| **Compliance** (cluster level) | one **control** of a compliance spec | see [Compliance](#compliance) below |

A menu entry of a report kind or a feature that is off is **greyed out**, not hidden. This covers a kind switched off in the chart, a kind you hid in **Settings → Trivy Reports States**, and History, Scan on Demand and Image Updates when those are off. Home, Watcher Status, Log Messages, Settings and About are always active.

Menu entries for a report kind that is switched off do not appear. The switch is `enabledTrivyReports.*` on the backend, and the **Trivy Reports States** panel in [Settings](Watchers-Alerts-and-Settings) for your own browser.

## Good to know

- **Why one row per image.** Trivy Operator writes a report per workload container, so the same image shows up many times. The findings belong to the **image**, not to the pod: the dashboard keeps them once per digest, merges where the image runs into the *Used By* and *Namespace(s)* fields, and shows one row. Counts on these pages are therefore per image.
- **The severity counters are recomputed.** The numbers you see are the image's findings with the **current** severity of each (CVE, package), which can differ slightly from the summary inside Trivy's own report, for example after a CVE was reclassified. In short: severity is stored once per (CVE, package) and shared by all images, to save memory. The long version, and what it changes, is in [Vulnerability Data Internals](Vulnerability-Data-Internals).

- **Critical and High is the default, and it is applied by the server.** Pick other severities in the toolbar and the list is asked for again. The counters and the details are then recomputed **as if Trivy only knew the selected severities**. A column of a severity you filtered out is hidden. Your choice is remembered per page, in your browser.
- **Namespaces and severities are not the same as column filters.** The toolbar filters change what is *loaded*. The funnel icons on the column headers only narrow what is *already loaded*.
- **The search box only looks at what is loaded** (so only at the selected severities and namespaces). It looks in the image, the workloads, the CVE ids and the packages, and dims the non-matching rows of the details.
- **Detailed pages ignore the toolbar filters.** They always load every severity and every namespace.
- **Tables remember their state** (column order and width, sorts, column filters). If a table looks wrong, reset it: **Settings → Table States**. After an upgrade this is worth doing once, see [Upgrading](Upgrading).
- **Links that go to another page open in a new tab.**

## The toolbar

The toolbar sits in the top bar and reads left to right: **Namespaces**, **Severities**, then **Actions** and **Refresh**.

| Control | What it does |
|---|---|
| **Namespaces** | Multi-select, with a search. Empty means all. The list holds only namespaces that have reports of this kind. Cluster-level pages have no such control |
| **Severities** | Multi-select, each with its colour. At least one stays selected. Default: Critical and High. The security assessments (config audit, RBAC, infra) have no *Unknown* |
| **Actions** | **Detailed** opens the Detailed page in a new tab. **Compare with...** is in the header of the details on every page; **Image overview** only on the Vulnerability and Exposed Secrets pages |
| **Refresh** | Loads the reports again with the same filters |

When there is not enough room, the filters fold behind a **Filters** button (its badge counts the filters that differ from the defaults), the actions fold into one **Actions** menu, and on a narrow window everything is behind one button.

The search box is not in the toolbar: it is in the header of the list.

> **Screenshot placeholder:** The Severities dropdown open, when Critical and High are ticked, while the Filters badge shows a changed count. (1920×1080, taken at the end.)

## The browse page

A **list** on the left and the **details** of the selected row on the right, with a splitter in between. Drag it to change the ratio; it is remembered. **Double click** the splitter to fit the list to its table: the left panel takes the natural width of its columns (between 10 % and 90 %), and the new size is remembered. On a narrow or portrait window the two stack, and a double click returns to the default 50/50.

- **List header.** The search box and, on the right, chips: how many rows are selected, and how many rows are shown out of the total. Click the "shown" chip to clear the column filters (not the search: the box clears it).
- **No export on the browse page.** Export to CSV exists on the **Detailed** pages (see below) and in the expanded "show all" tables of some Home widgets.
- **Columns.** You can reorder them by dragging, resize them, sort them (**click** a header to sort by it; **Ctrl+click** (Cmd on a Mac) to add more columns to the sort), and filter them with the funnel icon: text, or a list of values (namespaces, severities, tags).
- **Expanding a row.** On the image pages, the chevron opens the **Image Digest**, **Registry**, **Update Moment**, **Used By**, **Namespace(s)**, **OS Family** (with an *End of Service Life* badge when Trivy says so), the **Update** state with a button to the [Image Updates](Image-Updates) page, and the CVE ids that are **KEV/EUVD** (known exploited). The last two appear only when there is something to say. Another button opens the **image usage** dialog, which lists the workloads that use the image. A *collapse all* button appears above the chevrons while a row is open.
- **Details.** One row per finding. The columns of the vulnerability details include severity, resource, title, installed and fixed version, publish and modify dates, score and CVE. The other kinds have their own columns.

**Tricky:**

- On the image pages, counts are **findings per image**, not distinct CVEs: the same CVE in two packages counts twice.
- On the image pages, a row is an **image digest**, not a pod. The same image in three namespaces is one row, with three namespaces.

## The Detailed page

All the data of the reports in **one flat table**, one row per finding, with every column of the image and of the resource next to the finding. It is meant for the cases where you need the data outside the app.

- **No toolbar filters** (see above): you get everything. Use the column filters to narrow it.
- **Export to CSV** opens a small panel: a **file name** and two buttons, **Filtered rows** (what the column filters show, disabled when no filter is active) and **All rows**. The default file name is kept in Settings (*CSV File Names*).
- The SBOM Detailed page has **Export SBOMs** (all, or only the selected rows) instead of a CSV of the table. See [SBOM Reports](SBOM-Reports).

> **Screenshot placeholder:** The Vulnerability Reports Detailed page, when a column filter is active, while the Export to CSV panel is open. (1920×1080, taken at the end.)

## Compliance

The compliance page is a single table of the **controls** of one spec (CIS, NSA, PSS…). Its toolbar has a **Spec** selector (with the spec's name and the number of checks), a **Failed only** switch, and the severities. The chevron on the toolbar opens the details of the spec: description, platform, type, version, how many checks failed versus passed, the cron schedule and the last update. The search looks in the control id and name.

## When something is off

| What you see | Why |
|---|---|
| Fewer rows or smaller counts than you expect | The default severities are Critical and High. Open **Severities** and add the others. A chip or badge shows when filters differ from the default |
| A severity column is missing | That severity is filtered out in the toolbar |
| The Detailed page has more rows than the browse page | The Detailed page ignores the toolbar filters |
| A namespace is missing from the list | It has no reports of this kind, or the report kind is off. Check [Watchers, Alerts and Settings](Watchers-Alerts-and-Settings) |
| A table has odd column widths, or a column is missing | A saved table layout. **Settings → Table States → Clear Selected / Clear All** |
| A row you expect is gone after a refresh | Trivy Operator replaced or deleted the report. The dashboard only shows what exists now. For the past, see [History](History) |
| No **Image overview** button | Config audit pages and cluster-level pages do not have it: a config audit belongs to a resource that can hold several images |

## See also

- [Comparing Reports](Comparing-Reports) and [Image Overview](Image-Overview): the **Compare with...** and **Image overview** buttons.
- [Vulnerability Overview](Vulnerability-Overview): opened from the **(i)** button of a vulnerability id, or from its **KEV/EUVD** and **EPSS** chips.
- [SBOM Reports](SBOM-Reports): the one report kind that is a table and a graph.
- [History](History): how the vulnerability snapshots change over time.

