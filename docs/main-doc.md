# Trivy Operator Dashboard Documentation

## Trivy Reports

Trivy Reports can be seen in three ways: Overview mode (in Home), 
Inspect mode (Browse) and Detailed. Each is described in detail below.

> **Note:** All examples in this documentation are from Vulnerability Reports pages, as all Trivy Reports related pages are similar as layout and functionalities, with one big exception, SBOM Reports.

## Home - Overview mode

It is the "at-a-glance" page, where various statistics related to Trivy Reports can be seen.

On the left are some tables related to various statistics **(1)**, and on the right (where applicable) are some graphs **(2)** to give an idea how they stand.

![](imgs/vr-home.png)
<br>*Main Overview page*

Also, some other info can be seen here, by pressing the `More` buttons **(3)**.

![](imgs/vr-home-details.png)
<br>*More on Severities*

The `Refresh Data` button **(4)** reloads data from the backend.

The `Distinct values` **(5)** groups identical values in order to provide a clearer understanding of the reports; i.e. in Vulnerability Reports Statistics, severities are shown as distinct (unique) values, which means that if the same Vulnerability is found in many containers, it will be counted as one.

## Inspect mode (Browse)

The layout is a classic master **(1)** - details **(2)** one. This page groups reports to simplify inspection, if needed. Between the two tables, there is a splitter **(3)**, that allows fast changing of their ratio/size.

![](imgs/vr-dark.png)
<br>*Inspect (browse) page*

In all tables you can find various action buttons **(4)**, most of the columns can be filtered and sorted **(5)**.  If **(6)** is a Split Button, then the popup can be used to filter the data directly from the server. This can be useful, as an example, if you're a developer and want to view only severities that are Critical, High and Medium from a specific namespace.

![](imgs/vr-filter.png)
<br>*Server-side filter*

Also, most of the **Inspect mode (Browse)** pages have a **Multi action** button, which provides access to various Trivy Report–specific actions, beside standard ones, like `Clear sort/filters` or `Collapse all`. As an example, in the case of Vulnerability Reports, as specific actions, we have `Go to Detailed`, `Dependency tree` and `Compare`.

> **Note:** A '⧉' icon next to a menu item indicates that the action will open in a new browser tab.

Depending on the case, some tables support row expansion **(7)**, if more info can be displayed **(8)**. In the case of Vulnerability Reports, identical images are grouped to avoid duplication, and their usage by Replicasets, Statefulsets, Jobs etc. can be seen by accessing **(9)**.

![](imgs/vr-image-usage.png)
<br>*Image usage in namespace*

## Detailed

In this mode, all data is denormalized in a single large table, with all info from Reports. Filtering, sorting and CSV export are available. This view is ideal when data needs to be accessed or used outside the application.

![](imgs/vr-detailed.png)
<br>*Detailed page*

## Vulnerability Reports History

This page provides historical visibility into how Vulnerability Reports evolve over time. CVEs change frequently - severities shift, packages are updated, and new issues appear or disappear. Tracking these changes manually is difficult, so this view consolidates all snapshots of each Vulnerability Report and highlights meaningful differences across time.

![](imgs/vr-hist.png)
<br>*Vulnerability Reports History page*

At the top, you will find the standard action buttons, along with several controls specific to history analysis. There are two comparison options, as well as `Go to Detailed` and `Dependency tree`.

The first option, `Inspect image deltas`, disables image selection for comparison and allows only incremental comparisons between snapshots that belong to the same digest, based on their `Modify Moment`.

The second option, `Compare images`, allows image selection, but only for images with the same repository and name. It is intended for comparing different versions of the same image.

The `Highlight Days` **(1)** control defines the time window used for computations and visual emphasis. Values range from 0 days (today only) up to the maximum configured history window. All snapshots within this period are considered “highlighted” and are shown normally; older ones remain visible but dimmed.

The two `Last Visits` **(2)** indicators display the previous two days (excluding today) on which the page was accessed, enabling correlation with changes made since the last inspection. During the initial visit, no historical data is available, so it is hidden; they begin populating starting with the second day of access. When the page is opened multiple times within the same day, only the most recent visit for that day is recorded, as all same‑day visits are collapsed into a single entry.

The `Main table` groups snapshots by `Namespace` and `Image` (repository, name, tag, and digest) **(3)**. For each image, the table shows the first and last snapshots within the `Highlight Days` window with their severities **(4)**, together with an `In Use`**(5)** indicator. An image is considered `Active` if a `Vulnerability Report` currently exists for that digest in that namespace. It is marked `Stale` if no such report exists at the moment - for example, if the workload disappeared or the previous report expired and the operator has not yet produced a new one.

The `Last Moment` column displays the timestamp of the most recent scan that matched this snapshot.

The `Count` **(6)** column shows how many snapshots fall inside the `Highlight Days` window, out of the total number of retained snapshots for that digest (e.g., 3/7). The denominator includes all retained snapshots, even those outside the `Highlight Days` window.

The `Delta History` **(7)** column provides a compact, per‑day stacked bar chart summarizing added and removed CVEs. Bars above the axis represent added CVEs; bars below represent removed ones. Severities are color‑coded. Multiple snapshots occurring on the same day are aggregated into a single daily bar. When hovered over, a tooltip displays the count of relevant severities for that day.

> **Note:** If an image shows +3 `High` and –1 `Medium` in the `Delta History`, it means that in that day, three High‑severity CVEs appeared and one Medium‑severity CVE was removed.

Per‑severity delta columns (`C‑Dif`, `H‑Dif` etc.) **(8)** show the exact number of CVEs added or removed for each severity between the First and Last snapshots in the `Highlight Days` window. `Sum Deltas` zone aggregates all added and removed CVEs across severities within the `Highlight Days` window.

The `Details table` lists all snapshots for the selected image. Snapshots outside the `Highlight Days` window are dimmed but remain visible. The `Moment` **(9)** column displays two stacked timestamps: the time when the snapshot was created, and the last time it was observed (i.e., when the system last matched a scan to this snapshot). Sorting and filtering behave as in other pages, and sorting by creation time is typically the most useful when analyzing how CVEs evolved.

### Business Rules Specification

Each Trivy scan triggers an evaluation of the current vulnerability state against the previous **snapshot**. A new **snapshot** is created only when a meaningful change is detected. The comparison uses a **compound key** consisting of **severity**, **CVE**, **resource name**, **installed version**, and **target** (currently empty).

If any of these fields differ from the previous snapshot, a new **snapshot** is created. If the **compound key** matches, extended fields such as **fixed version** or **score** are compared instead. Changes only to these extended fields update the existing **snapshot** rather than creating a new one. If no fields change, only `LastSeenAt` is updated.

This approach avoids noise from metadata churn and ensures snapshots represent actual vulnerability state changes.

When a scan produces a **CVE hash** that already exists in the history, the existing snapshot is reused and its position is determined by `LastSeenAt`. If its chronological position has not changed, the snapshot is simply updated and its deltas recomputed against its previous snapshot. If its position has changed, the snapshot is moved to its new position by rewriting it, while the snapshot that followed its old position and the snapshot that follows its new position are independently recomputed against their new predecessors. A new CVE hash is inserted at its chronological position, with its deltas computed against the preceding snapshot and the following snapshot recomputed accordingly. This preserves a history of distinct vulnerability states while ensuring that CVE deltas always describe the transitions between the states currently shown in chronological order.

**Examples:**

`A - B - C` -> `A - B - C - D` **D** is new and is appended; only **D**'s deltas are calculated against **C**. This is the normal case, when new scans appear  
`A - B - C - D` -> `A - B - C - E - D` **E** is new and inserted between **C** and **D**; **E**'s deltas are calculated against **C**, and **D**'s deltas are recalculated against **E**  
`A - B - C - D - E - F` -> `A - C - D - E - B - F` **B** already exists but reappears later; **B** is moved between **E** and **F**, **C**'s deltas are recalculated against **A**, **B**'s against **E**, and **F**'s against **B**. This is an hypothetical rare case - only when the vulnerabilities are rollbacked to a prev version by trivy. 

> **Note:** The first snapshot created for a digest within a namespace will have all CVE delta values set to 0, as there is no previous snapshot to compare it against.

> **Note:** Comparisons are performed within the same **namespace** and **image digest** scope.

> **Important:** To ensure consistent comparisons, all vulnerability entries sharing the same **compound key** are collapsed into a single record before processing. This compensates for an observed Trivy Operator behavior where the same CVE for the same resource may occasionally be reported multiple times, even though the resource exists only once. As a result, CVE delta counts remain accurate and vulnerability state changes are not missed. In rare cases, however, the displayed severity totals may differ slightly from the raw scan output because duplicate entries are removed during normalization.

A Prometheus metric, `trivyoperatordashboard_history_cve_changes_count_cves_total`, is incremented whenever a new **snapshot** is created, or an existing one becomes the latest again; the first snapshot of a digest is not counted. It records `added` or `dropped` CVEs by `severity` and image (`registry`, `repository`, `tag`) and is intended primarily for alerting on meaningful vulnerability changes.

Vulnerability Report Snapshot Lifecycle Data Flow Diagram
```mermaid
flowchart TD

MAIN[<b><em>Trivy Operator Scan</em></b><br/>Produces VR] 
COMPUTE[<b><em>Normalize VR</em></b><br/>extract compound key<br/>sev, CVE, res, ver]

COMPARE{Compare with<br/>previous snapshot<br/><em>per ns & digest</em><br/>Same key?}

NEWKEY[<b><em>New Snapshot<hr/>Delta Engine<hr/>Metric Update</em></b><br/>]

OLDKEY{Extended fields<br/>changed?}
UPDATEFULL[Update existing snapshot<br/>Set LastSeenAt = now]
UPDATELASTSEEN[Only set LastSeenAt = now]

SAVE[<b><em>Save Snapshot</em></b><br/>store in history]

MAIN --> COMPUTE
COMPUTE --> COMPARE

COMPARE --> |Yes| OLDKEY
COMPARE --> |No| NEWKEY

OLDKEY --> |Yes| UPDATEFULL
OLDKEY --> |No| UPDATELASTSEEN

UPDATEFULL --> SAVE
UPDATELASTSEEN --> SAVE

NEWKEY --> SAVE
```
A **retention service** periodically removes older snapshots based on two backend parameters: the `Retention period` and the `Minimum number of snapshots to keep`. Retention is applied per digest within each namespace. Snapshots newer than the retention period are always kept. If there are enough newer snapshots to satisfy the minimum count, all older ones are removed. Otherwise, the oldest snapshots beyond the retention period are kept until the minimum count is reached, and the rest are deleted. Snapshots removed by retention are permanently deleted and no longer appear in charts or tables.

> **Important:** The `Minimum number of snapshots to keep` is fixed at 2 to ensure that at least two snapshots remain available for diff‑based comparison, even when one of them lies far outside the `Retention period` window.

Retention Service Flow Diagram
```mermaid
flowchart TD

R1[<b><em>Retention Engine</em></b><br/>evaluate snapshots] --> R2{Retention rule}

R2 -->|All older than RP| R3[<b><em>RULE 1</em></b><br/>Delete all]
R2 -->|Newer >= MS| R4[<b><em>RULE 2</em></b><br/>Delete older snapshots]
R2 -->|Else| R5[<b><em>RULE 3</em></b><br/>Keep minimum snapshots]

R3 --> EXIT
R4 --> EXIT
R5 --> EXIT
EXIT[Done]
```

## Compare Trivy Reports

If needed, two Trivy Reports can be compared to quickly identify differences between scans. The comparison is performed by displaying report details side by side and matching entries using a **compound key**.

> Example: For Vulnerability Reports, the **compound key** consists of the Severity, CVE, Resource Name, and Installed Version. Entries sharing the same compound key are considered the same vulnerability instance and are compared directly. Entries that exist in only one report are marked as present only in that report.

![](imgs/vr-compare.png)
<br>*Vulnerability Reports Compare page*

The comparison view includes two presence columns (`1st` and `2nd`) **(3)** indicating whether a **compound key** exists in the first report, the second report, or both. Navigation controls **(3)** can be used when direct selection is unavailable, while `Swap items` can be used when free selection is enabled - **(1)** and **(2)**. The `Only Modified` filter **(5)** can be used to display only entries containing differences.

If multiple entries share the same **compound key** within a report, a duplicate indicator is displayed **(6)**. When severity values differ between reports, they are shown side by side **(7)**. Other modified fields are displayed as stacked values with a visual marker **(8)**. When multiple values exist for the same field under a shared **compound key**, the values are displayed as a list **(9)**.

> **Example:** In the provided image, first two lines are the same CVE, same Resouce, but different Installed version - resulting in separate comparison entries; also, for the first line, there are 8 lines in Trivy Report, with 2 Scores (same for third line). On fourth line, the severity dropped from High to Medium, and also the score. On sixth line, a new severity appeared (same for seventh line). On last line, only score changed.

> **Important:** In some cases, the same CVE may appear multiple times for the same Resource and Installed Version. This can occur because the affected component genuinely exists multiple times within the image, or due to an observed Trivy Operator behavior where duplicate entries may be reported for the same vulnerability. In rare cases, these entries may even contain different score values. The application displays the data as reported by the scanner and applies normalization only where necessary to improve comparison accuracy and reduce duplicate noise.

> **Note:** When investigating unexpected entries, the raw Trivy Report should be considered the source of truth.

## Trivy Reports Dependency

To get an "at-a-glance" view of all Trivy Reports related to an image within a namespace, you can use Trivy Reports Dependency. This view allows easy navigation to specific Trivy Reports using the `Open` button.

![](imgs/trivy-report-dependency.png)
<br>*Trivy Reports Dependency page*

> **Note:** Since the dependency tree is centered around the container image, it is accessible from Vulnerability Reports, Vulnerability Reports History, Exposed Secrets Reports, and SBOM Reports. However, it is not available from Config Audit Reports, as a single audit report may be associated with a resource (e.g., a ReplicaSet) that includes multiple containers - and therefore, multiple images.

## SBOM Reports

Unlike other reports, SBOM Reports are not well-suited for a simple master-detail view. Due to their structure, they are more effectively displayed as a table **(1)** and a graph **(2)**.

![](imgs/sbom.png)
<br>*SBOM page*

The table includes Image selection **(3)**, `Refresh` button **(4)**, Multi action button **(5)** and the list of BomRefs - for any of them, properties can be visualized **(6)**. Whenever possible, info from related Vulnerability Report is provided also here.

![](imgs/sbom-img-selection.png)
<br>*Image Selection **(3)*** - The shield icon next to the image name indicates that a Vulnerability Report is also available

**Multi action** button contains many useful actions. Specific to SBOM:
- `Info` will display an in-depth information page. See *Info page* below
- `Dive In` will change the current root element in table and in graph (with redraw)
- `Export to CycloneDX` (XML or JSON) and `Export to SPDX` (JSON)

> **Note:** SBOMs can be exported in CycloneDX format (XML and JSON) on both the Inspect/Browse and Detailed/Denormalized pages (bulk export). SPDX format (JSON) is available only on the Inspect/Browse page and is currently experimental.

### Info Page

It has 4 sections:
- SBOM and Vulnerabilities (if available)
- Image usage info
- License usage per component
- A BomRef property pivot displayed as a tree structure, showing each Property Name, its corresponding Values, and the BomRefs associated with those values

![](imgs/sbom-info.png)
<br>*SBOM Info Page*

### Graph

It consists of 3 sections:

![](imgs/sbom-graph-toolbar.png)
<br>*SBOM Graph*
1. Toolbar. Here, various actions can be performed over the graph:
    - `Zoom In`, `Zoom Out` and `Fit` - These actions are self-explanatory
    - search for nodes by a string in their name
    - "edit" part of the graph. More info a bit down, in *Interaction with Graph* 
2. Navigation - History of **Dive In** actions performed on the graph. A **Dive in** action is drawing only the part of the graph that contains the descendants (direct or indirect) of the selected node that becomes the new root
3. The graph. A synthetic graph is as follows:

![](imgs/sbom-graph.png)
<br>*SBOM Graph*

#### Colors

- **Red** - Selected node and adjacent nodes (neighbors)
- **Blue** - Hovered node and adjacent nodes (neighbors)
- **Gray** - Group of nodes. It appears slightly transparent.
- **Other colors** - Nodes with specific roles. Non-white colors signal functional distinctions

#### Shapes

- **Rectangle** - Nodes with children
- **Rounded Rectangle** - Leaf nodes (nodes without children)
- **Container with nodes** - A container that groups nodes. Usually, it is based on something similar to namespaces or package repositories

#### Color Intensity

- **Darker (red or blue)** - Parent of selected/hovered node
- **Lighter (red or blue)** - Child of selected/hovered node
- **Gradient (red or blue)** - Selected/hovered node. These nodes are also emphasized using a strong contrasting border
- **Haloed (red or blue)** - Circular reference. Those nodes also depend on selected/hovered node
- **Dimmed** - Unhighlighted Nodes. Their names do not include the searched term

#### Interaction with Graph

- **Click** - Select a node. Any previously selected nodes will be deselected
- **Ctrl + Click** - Select additional nodes
- **Ctrl + Mouse Drag** - If dragging starts in empty space, all nodes within the selection range will be selected
- **Dbl Click** - Dive into the graph. The clicked node becomes the new root; only its descendants (of any kind) and direct parents will be displayed 
- **Hide Node** - The selected node will be hidden. If orphans remain (nodes with no parents or children), they will also be hidden
- **Hide Subtree** - The selected node and all its direct descendants will be hidden. If orphans remain (nodes with no parents or children), they will also be hidden

## Others

### Watchers Status

The backend uses Kubernetes Watchers to get the changes in real-time. Their states (running, errors) can be seen here with remediation solutions.

![](imgs/watcher-status.png)
<br>*Watcher Status*

> **Notes:**
> - If any watcher is in an error state, an alert will be triggered, and a Notification Bell appears in the top menu bar
> - Although watchers are monitored by a Watchdog, they can be forcefully recreated from this interface if necessary, as a last resort

### Alerts

If any alerts are triggered, you can access them by clicking the Notification Bell in the top menu bar. Alerts are organized in a tree format **(1)**, beginning with their severity level, issuer, and subsequent hierarchy levels. Each line includes a count **(5)**, and levels can also be expanded or collapsed using control **(2)**. For **Info**

- when a node is expanded, but it is not a leaf **(3)**, only the categories and their counts are shown.
- when a node is collapsed **(4)**, all children and categories with their respective counts are displayed in a stacked view.
- when a node is a leaf **(5)**, the actual alert message and its category are displayed, also stacked.

![](imgs/alerts.png)
<br>*Alerts*

> **Note:** The above image displays synthetic data generated for illustrative purposes.

### Settings

It consists of four main sections:
- Table States - all tables from the app persist their states (column order and size, sorts, filters etc.). Here you can clear the saved state as needed.
- CSV File Names - all file names used for exports to CSV are persisted. If you wish to change their defaults, here it is the place to do it
- Trivy Reports States - here sections related to a Trivy Report can be (in)activated in the frontend (i.e. there is no need to use Config Audit Reports). Also, if inactivated in the backend, it will also be reflected here.
- Display Settings - here you can choose how the severities count are displayed. You can also preview your selection

![](imgs/settings.png)
<br>*Settings Page*

### About

The page provides essential information about the app, including version details, release notes, and acknowledgments.

**Version Check** allows users to see their current version and whether an update is available.

**Backend features** shows main backend settings

**Release Notes** document recent updates, including improvements and bug fixes.

**Credits** lists the technologies and frameworks that support the app.

![](imgs/about.png)
<br>*About Page*

### Dark/Light Mode

The application fully supports Dark/Light mode. It can be switched on the fly at any desired moment and persists between sessions. By default, the application uses the mode provided by the browser/system.

![](imgs/vr-combined.png)
<br>*Dark/Light Mode*