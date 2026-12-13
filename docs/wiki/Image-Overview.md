# Image Overview

> **TL;DR** One dialog with everything the dashboard knows about **one image** (one digest): which reports exist and how many findings they hold, which workloads run it, how its vulnerabilities changed over time, and whether it is outdated. It opens from the Vulnerability, Exposed Secrets, SBOM and History pages, and every box has a button that jumps to the full report in a new tab. It replaces the "Dependency tree" of 1.9.

![Image overview of one image](images/image-overview.png)
*The overview of one image, every box filled in.*

## Opening it

The dialog is titled **Image overview for `<image:tag>`**. It is resizable and can be maximised; close it with `Esc` or a click outside.

| Page | How to open |
|---|---|
| Vulnerability Reports | select a row, then **Image overview** in the header of the details (next to *Compare with...*) |
| Exposed Secret Reports | the same button |
| SBOM Reports | **Image overview** in the actions of the page |
| Vulnerability Reports History | the **Image overview** button beside *Inspect image deltas...* and *Compare images...* |

The button is disabled until a row is selected, and works on the selected image's digest. On the History page, if the digest no longer has a live report (a *stale* image), a toast says **No Trivy Reports found for the selected digest.** and the dialog does not open.

It is **not** offered on Config Audit pages (a config audit belongs to a resource, for example a ReplicaSet, that may hold several containers and so several images) or on the cluster-level pages.

Pages opened from a link with a digest preselect that row, so the button works at once.

## What is in it

### The image box

The image name and tag, the digest on the right (`sha256:` and the first 12 characters, with a button to copy the full one), then `registry/name:tag` and the operating system when known. Small tags tell the state at a glance:

| Tag | Meaning |
|---|---|
| **OS support** | Trivy's *end of service life* flag and the [endoflife.date](https://endoflife.date) data, side by side. Labels include *EOSL · expired ...*, *EOL · expired ...*, *Risky · ends ... (in N days)*, *EOAS · security fixes only, ends ...* and *Supported to ...*. When the two sources disagree, a warning mark is shown and the tooltip explains. The dashboard shows the disagreement and leaves the judgement to you. Nothing is shown if neither source says anything |
| **KEV/EUVD · N** | N findings whose CVE is **known exploited** (CISA KEV or ENISA EUVD). Shown only when N > 0, and never when CVE enrichment is off. Click to open the vulnerability report |
| **Update** | A newer tag of this image exists (see [Image Updates](Image-Updates)). Click to open that page filtered on the digest. Not shown when image updates are off or there is nothing newer |
| **Running N days** | How long this digest has been seen in the cluster. `Running ≥ N days` means it was first seen right after recording started, so it may have run longer |

Tags with an external-link icon open another page in a **new browser tab**.

### Reports

Three cards: **Vulnerability**, **Exposed secrets** and **SBOM**, each with an open button. A report that does not exist for the image is dimmed and says *Not available*.

All counts are **Trivy findings, not distinct CVEs**: the same CVE in two packages counts twice. This matches what the report pages show.

- **Vulnerability:** pills for Critical, High, Medium, Low and Unknown, and two meters. **All** is the findings per severity as a share of the total. **Fixable** counts only the findings with a fixed version, on the same scale, so you see what share of the total an update can remove. No findings: a shield and *None found*. Counts are recomputed from the report's findings, so a finding whose detail is missing counts as Unknown.
- **Exposed secrets:** pills for Critical to Low and one meter. *None found* when empty.
- **SBOM:** the number of components; a meter of the four biggest ecosystems by package type (`deb`, `npm`…), with the rest as *other* and components without a package URL as *no purl*; the **most depended-on component** (by direct dependents) and how many components have **no license**.

**Tricky:** a license expression such as `MIT OR Apache-2.0` is split into its terms, and each term counts as a license of the component. The `AND` / `OR` meaning is dropped on purpose: the labels say which licenses are present, not how they combine. `X WITH Y` (a license with an exception) stays one label.

### Referring workloads

A table of the workloads that the image's reports name as owner: namespace, kind, name, then buttons for that workload's **VR** (vulnerability), **ES** (exposed secrets), **SBOM** and **CAR** (config audit) reports, and the config audit severities.

- The title shows the totals (*12 workloads · 3 namespaces*). At most five rows show; the rest scroll.
- One row per namespace, kind and name. A workload's containers share a row.
- A button is disabled when that report does not exist for the workload.
- A listed workload may no longer run: an old ReplicaSet scaled to zero whose reports Trivy kept.

### Vulnerability history

Shown only when history has snapshots for the image: the first-seen date and the number of entries, the **last drift** (the latest snapshot that added or removed findings) and the **sum of all drifts**, each as a severity grid (arrow up added, arrow down dropped), and a mini bar chart of the snapshots. A button opens the full History page. See [History](History). With history off, or without snapshots, the box is not shown.

## Buttons and links

Every "open" button opens the target in a **new browser tab**, filtered on the image's digest (or on the report for a config audit). The dialog stays open in the original tab.

## When something is off

| Situation | What you see |
|---|---|
| CVE enrichment off | No KEV/EUVD tag |
| End-of-life data off or missing | The OS tag shows only Trivy's EOSL flag, if any |
| Image updates off | No Update tag |
| History off | No history box |
| A report kind missing or disabled | Its card says *Not available*, and its buttons in the workloads table are disabled |
| Image never seen by the digest tracker | No Running tag |
| The digest has no vulnerability, exposed-secret or SBOM report | The dialog cannot load (the server answers *not found*) |

> **Known rough edge.** When the overview cannot load, the dialog body stays empty, with no message and no toast. The error goes to the browser console only.

## See also

- [Browsing Reports](Browsing-Reports): where the dialog is opened.
- [Comparing Reports](Comparing-Reports): putting two reports side by side.
- [History](History), [Image Updates](Image-Updates), [CVE Enrichment and End of Life](CVE-Enrichment-and-End-of-Life): the sources of its tags and boxes.

*Verified on the demo (2026-12-13): the layout of the dialog shown above. Verified in the code: the entry points, the counts and the meters as described. Not verified: the details other than those visible in the screenshot.*
