# SBOM Reports

> **TL;DR** An SBOM is the list of everything inside an image, and what depends on what. This page shows one image at a time: a **package list** on the left, and on the right a **graph** or a **neighbours view** of the dependencies. You can search by package, license or image layer, see which packages carry vulnerabilities, export the SBOM (CycloneDX or SPDX), and compare two SBOMs. It is the one report kind that is not a plain list and details.

![The SBOM page: the package list on the left, the full graph on the right](images/sbom-graph.png)
*One package selected in the list. In the graph, the selected package and its neighbours are red.*

## Good to know

- **One image at a time.** Pick it in the toolbar (the **Image** pill). The picker is a namespace and an image. By default it lists only **active** images, those that also have a vulnerability report. Switch to **All** to see images that have an SBOM and no vulnerability report. The choice is remembered.
- **The vulnerability counts come from the vulnerability report of the same image.** An image without one still shows its packages, with no counts (the columns show `--` or `n/a`).
- **The Severities filter only chooses which counters you see** (list columns, quick info, graph markers). Default: Critical and High. It does not filter the packages themselves, and the **Info** dialog always counts all severities.
- **A link with a digest opens the page with that image already selected** (from Image overview, a Home widget, or the Vulnerability pages).
- **Big images mean big graphs.** Hundreds of packages in one graph are hard to read. Use the search, then **Focus**, or switch to the neighbours view.

![The image picker](images/sbom-image-picker.png)
*The picker, with the Active / All switch.*

## The toolbar

| Control | What it does |
|---|---|
| **Image** | A pill with `name:tag`. A click opens the namespace and image selectors, and the **Active** (images with a vulnerability report) and **All** switch. Esc or a click outside closes it |
| **Filters** | **Severities**, as everywhere (see above) |
| **Actions** | **Detailed**, **Info**, **Export**, **Compare with...**, **Image overview**. They apply to the selected image |
| **Refresh** | Loads the list of images again |

When there is not enough room the controls fold into the **Filters** and **Actions** buttons, as on the other report pages.

## The package list

On the left: one row per **package** (component) of the image, with these columns.

| Column | Meaning |
|---|---|
| **Name**, **Version** | The package. Both can be filtered and sorted |
| **C H M L U** | Vulnerabilities of the package, by severity, from the vulnerability report. Hidden for the severities you filtered out |
| **Level** | Where the package sits **relative to the current root** (see *Dive* below): `Base` (the root), `Child`, `Descendant`, or `Ancestor` (a direct parent of the root, shown for context) |

- **Search** looks in the package **names**, the **licenses**, and the image **layers** (the layer digest of a package). It keeps the matching packages in the list, highlights them in the graph, and dims the others in the neighbours view.
- **Expanding a row** shows the details of the package, including its **Licenses** (`N/A` when none).
- Select a row, and the graph and the neighbours view follow. The *1 selected* chip clears the selection. Another chip shows how many rows are shown out of the total.
- The table remembers its columns, as every table (reset in [Settings](Watchers-Alerts-and-Settings)).

## The right side

A **breadcrumb** on top records where you dived to, a **Quick info** box describes the selected (or hovered) package, and two buttons switch the view: **Full graph view** and **Neighbours view**. The view you choose is remembered.

**Quick info** shows the package URL (purl), its vulnerabilities, how many packages **use** it (*Used by*), and how many it **depends on** (*Depends on*).

### Full graph view

Every package is a node, every dependency an arrow, from a package **to the package it depends on**. Packages are drawn in boxes: group them by **Package type** (for example one box per OS, per npm scope, per Maven group) or by image **Layer** with the switch above the graph.

![The neighbours view](images/sbom-navigator.png)
*The neighbours view, described below.*

The graph toolbar has **Zoom In**, **Zoom Out**, **Fit** (everything in view), **Focus** (zoom to the search matches, or to the selection if there are none), **Hide Node**, **Hide Subtree**, **Undo**, **Redo** and **Show All**. Scroll it if your window is narrow.

| What | Meaning |
|---|---|
| **Red** | The selected node and its neighbours |
| **Blue** | The hovered node and its neighbours |
| **Strong fill** / **light fill** | A **parent** (solid border) / a **child** (dashed border) of the selected or hovered node |
| **Halo** | A circular reference: the node also depends on the selected or hovered one |
| **Dimmed** | Nodes that do not match the search |
| **Dashed outline** | A group, with its name on top |
| **Thicker border** / **pill shape** | A node with children / a leaf |

| Gesture | Does |
|---|---|
| **Click** | Select a node (deselects the others) |
| **Ctrl + click** | Add a node to the selection |
| **Ctrl + drag** from an empty spot | Select every node in the rectangle |
| **Double click** | **Dive**: the clicked node becomes the new root. Only its descendants and its direct parents stay |
| **Hide Node** | Hides the selected node (and the orphans that leave behind) |
| **Hide Subtree** | Hides the selected node and its descendants (and the orphans) |

### Neighbours view

A table and a small tree, for one package at a time, without the weight of the full graph.

- The **table** lists the packages that **use** the selected one (arrow up) and the ones it **depends on** (arrow down). Each row has **Dive** (make it the new root) and **Select** (select it in the list on the left; disabled for a package outside the current dive).
- The **tree** under it shows the package in the middle, and the two small badges on each node count how many packages use it (▲) and how many it depends on (▼).

### Dive

A **dive** re-roots the page on one package. The list, the graph and the neighbours view then show only that package, its descendants and its direct parents, and the **Level** column is counted from it. The breadcrumb records every dive: click an earlier crumb to go back. It is the quickest way to answer "what pulls this library in?" and "what does it pull in?".

## Actions

| Action | What it does |
|---|---|
| **Detailed** | Opens the Detailed page in a new tab: one row per image, with every column, and a bulk export |
| **Info** | A dialog with the SBOM in numbers (see below) |
| **Export** | Downloads the SBOM of the selected image: **CycloneDX JSON**, **CycloneDX XML** or **SPDX** (JSON). The file is named `sbom_<format>_<image:tag>.<ext>` |
| **Compare with...** | Compares this SBOM with another image's. See [Comparing Reports](Comparing-Reports) |
| **Image overview** | Opens the [Image overview](Image-Overview) |

SPDX export is the newer of the two and was marked experimental in 1.9. Treat it as a convenience, and check it with your own tools if you rely on it.

### Info

![The Info dialog](images/sbom-info.png)

- **S-BoM**: the number of **nodes** (packages) and **edges** (dependencies), and the vulnerabilities by severity (all severities, whatever the Severities filter says).
- **Resources**: the workloads that use the image (name, kind, container).
- **Licenses**: each license with the number of packages that carry it. Expand one to see which.
- **Properties**: every property Trivy attaches to the packages (`PkgType`, `LayerDigest`, `SrcName`, the image labels…), each with the number of packages that have it. Expand a property to see its values and, under each, the packages. A handy pivot for "which packages come from which layer", or "which ones are Go binaries".

## The Detailed page

All images, one row each, in one table. The toolbar has **Export SBOMs**: **All** downloads the SBOMs of every row, **Selected** only the rows you ticked. The result is **one zip** (`sboms.exports.<date>.zip`) with one JSON SBOM per image. A toast says the request was sent, because a large export can take a while.

## Compare

Compare matches packages by their **package URL without the version** (or by name when there is no purl), so a package that changed version is one row with the two versions side by side, not a removal and an addition. How the dialog reads is in [Comparing Reports](Comparing-Reports).

## Cluster-level SBOMs

The **Cluster Level → SBOMs** page is the same layout for SBOMs of cluster-scoped resources. Its toolbar has **Info** and **Compare with...** only.

## When something is off

| What you see | Why |
|---|---|
| The image I want is not in the picker | The picker shows **Active** images by default. Switch to **All** |
| No vulnerability numbers | The image has no vulnerability report, or the severity is filtered out in **Filters** |
| The graph is unreadable | Use the search and **Focus**, **dive** into one package, or switch to the neighbours view |
| A license looks split or odd | License expressions such as `MIT OR Apache-2.0` are split into their terms, and the `AND` / `OR` meaning is dropped. `X WITH Y` stays one label. A package with no license data at all shows `N/A` |
| The page is empty | SBOM reports are switched off (`enabledTrivyReports.sbomReport`), or Trivy Operator has not produced any yet |

## See also

- [Browsing Reports](Browsing-Reports): the other report pages.
- [Comparing Reports](Comparing-Reports) and [Image Overview](Image-Overview): the compare dialog and the overview.
- [Configuration Reference](Configuration-Reference): `enabledTrivyReports.sbomReport`.

*Verified in the 2.0 code and on the demo: the toolbar, the image picker and its Active/All switch, the Severities filter, the columns, the views, the graph toolbar and in-app help, the Actions menu, the Info dialog, the export file names and the Detailed bulk export. Not verified: that the severity filter reaches every counter in the graph, how a very large SBOM behaves in the browser, the SPDX export's correctness, and the cluster-level page (read from the code only).*
