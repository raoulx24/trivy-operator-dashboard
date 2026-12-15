# Comparing Reports

> **TL;DR** **Compare** puts two reports next to each other and shows what differs: a new tag against the old one, before and after a patch, two namespaces. It opens from the report pages. One trap: it compares **what the page loaded**, so the page's severity filter applies. To see everything about one image instead, use the [Image overview](Image-Overview).

> **Screenshot placeholder:** Compare dialog: two builds of one image. Two builds of the same image, with "Only modified" on. (1920×1080, taken at the end.)

## Opening it

Select a row on a browse page, then press **Compare with...** in the header of the details. The selected report is the first side. The dialog is resizable, can be maximised, and closes with `Esc` or a click outside.

It exists on the Vulnerability, Exposed Secrets, Config Audit, RBAC and Infra pages (the cluster-level ones too) and on the SBOM page. The History page has its own two compare modes, see [History](History). A [Scan On Demand](Scan-On-Demand) result opens it with the first side locked (a padlock and the image name instead of the selectors).

## The bar

| Control | What it does |
|---|---|
| **Compare** | The first side: a namespace and an image |
| **With** | The second side: the same two selectors. Any two reports of the page can be compared, not only two tags of one image |
| **Swap** | Exchanges the sides (disabled until both are selected) |
| **Search** | Looks in a few columns, which depend on the report kind (the table below). It applies after a short pause, or at once on Enter |
| **Only modified** | On: only the rows that differ. **On by default**, and remembered per report kind |

### What Search looks in

| Report kind | Searched fields |
|---|---|
| **Vulnerabilities** | the package, the CVE id and the title |
| **Exposed secrets** | the rule id, the category, the title and the target |
| **Config audit, RBAC, infra** | the check id and the title |
| **SBOM** | the component name |

The match is on the **text of those columns** only, case-insensitive; a version or a severity is not searched.

## Reading the table

One row per **finding that exists on at least one side**. The first two columns say where:

- **1st** and **2nd**: *True* or *False*, whether the finding is in that report.
- A small **2x** badge on a pill means the finding is in that report twice or more (see *tricky* below).
- Columns that can differ (installed version, fixed version, title, score, dates) show **stacked values**, `1st:` over `2nd:`, with a coloured bar on the left. `N/A` means "not on that side".
- **Severity** is shown side by side with an arrow when it differs (for example *High ⮝ Medium*), or *N/A* when the finding exists on one side only.

A row is **modified** when any of these is true: it is on one side only, it is a different number of times on each side, or any of its compared values differs. Everything else is hidden by *Only modified*.

The compare of **exposed secrets**, **config audit**, **RBAC** and **infra** checks is the same dialog: the same bar (Compare, With, Swap, Search, Only modified) and the same **1st** and **2nd** columns, followed by the columns of that kind's findings.

## What makes two rows "the same finding"

Rows are matched by a **match key**, which is different for each report kind. It decides what shows up as "changed" and what shows up as "gone and new".

| Report kind | The key is | So a change in… | shows as |
|---|---|---|---|
| **Vulnerabilities** | CVE id + package (type, namespace, name), **without** version and **without** the distro release | version, fixed version, score, severity | one row, values side by side |
| **Exposed secrets** | severity + category + rule + target | severity | two rows: the old one missing on the 2nd side, the new one missing on the 1st |
| **Config audit, RBAC, infra** | severity + check id | severity | two rows, as above |
| **SBOM** | the package url (or the name), without the version | version | one row, values side by side |

The distro part is dropped on purpose: two scans of an image on different point releases of the distro (for example `debian-12.11` and `debian-12.13`) report the same package, and that is still the same finding.

## Good to know

- **Compare only knows what the page loaded.** The list on the page is loaded with the toolbar's severities (Critical and High by default) and namespaces, and Compare reads that same data. To compare Medium and Low as well, add them in the **Severities** filter of the page first, then open Compare. This is how the page is built: Compare is handed the same list the page shows.
- **Only modified is on by default.** A compare that shows an empty table means "no difference", not "nothing loaded". Switch it off to see all rows.
- **A report that has no findings cannot be compared.** If the selected row has none (after the severity filter), a message says so instead of opening the dialog.

## Tricky

- **Duplicates are real.** The same CVE can appear several times for one package in one report: the component really exists more than once in the image, or Trivy Operator reports it twice. The dashboard merges them into one row, shows the count (**2x**), and merges the versions and targets. When two sides differ only by that count, the row is "modified". The raw Trivy report is the source of truth when something looks odd.
- **The severity of a merged row is the most severe one, and the score the highest one.**


## See also

- [Browsing Reports](Browsing-Reports): where Compare is opened.
- [Image Overview](Image-Overview): everything about one image in a single dialog.
- [SBOM Reports](SBOM-Reports): comparing two SBOMs.
- [History](History): the two compare modes over time.

