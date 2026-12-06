# Image Overview

The Image overview puts everything the dashboard knows about **one image** (one digest) in a single dialog: which reports exist, how many findings they hold, which workloads refer to the image, how its vulnerabilities changed over time, and whether it is outdated. From there you jump to the full report pages.

It replaces the older "Dependency tree" (also called "Trivy Reports Dependency") dialog.

## Opening it

The dialog is titled **Image overview for `<image:tag>`**. It is resizable and can be maximised; close it with `Esc` or a click outside.

| Page | How to open |
|---|---|
| Vulnerability Reports | select a row, then the **Image overview** button in the details header (next to *Compare with...*) |
| Exposed Secret Reports | the same button |
| SBOM Reports | **Image overview** in the multi-action menu |
| Vulnerability Reports History | the **Image overview** button beside *Inspect image deltas...* and *Compare images...* |

The button is disabled until a row is selected, and works on the selected image's digest. On the History page, if the digest has no live report any more (a *stale* image), a toast says **No Trivy Reports found for the selected digest.** and the dialog does not open.

It is **not** offered on Config Audit Reports: a config audit report belongs to a resource (for example a ReplicaSet) that may hold several containers, so several images. It is not offered on the cluster-wide report pages either.

Pages opened from a link with a digest (`?digest=...`) preselect that row, so the button works at once.

## What is in it

### The image box

The image name and tag, with the digest on the right (`sha256:` plus the first 12 characters). Hover shows the full digest, and a button copies it. Below it: `registry/name:tag`, and the operating system when known.

Small tags give the state of the image at a glance:

| Tag | Meaning |
|---|---|
| **OS support** | Trivy's *end of service life* flag and the [endoflife.date](https://endoflife.date) data, side by side. Labels include *EOSL · expired ...*, *EOL · expired ...*, *Risky · ends ... (in N days)*, *EOAS · security fixes only, ends ...* and *Supported to ...*. When the two sources disagree, a warning mark is shown and the tooltip explains: the dashboard shows the disagreement and leaves the judgement to you. Nothing is shown if neither source says anything |
| **KEV/EUVD · N** | N findings whose CVE is listed as **known exploited** (CISA KEV or ENISA EUVD). Shown only when N > 0, and never when CVE enrichment is off. Click to open the vulnerability report |
| **Update** | a newer tag of this image exists (see [Image Updates](Image-Updates)). Click to open that page filtered on the digest. Not shown when image updates are off or there is nothing newer |
| **Running N days** | how long this digest has been seen in the cluster. `Running ≥ N days` means it was first seen right after the recording started, so it may have run for longer. The tooltip has the first-seen date |

Tags with an external-link icon open another page in a **new browser tab**.

### Reports

Three cards: **Vulnerability**, **Exposed secrets** and **SBOM**, each with an open button. A report that does not exist for the image is dimmed and says *Not available*.

All counts are **Trivy findings, not distinct CVEs**: a vulnerability in a package is one finding, so the same CVE in two packages counts twice. This matches what the report pages show.

- **Vulnerability**: pills for Critical, High, Medium, Low and Unknown. Two meters:
  - **All**: the findings per severity, as a share of the total.
  - **Fixable**: only findings that have a fixed version, drawn on the same scale as *All*, so you see what share of the total can be fixed by updating.
  - With no findings it shows a shield and *None found*.
  - Counts are recomputed from the report's findings, not taken from Trivy's stored counters. A finding whose detail is missing is therefore counted as Unknown.
- **Exposed secrets**: pills for Critical, High, Medium and Low, and one meter. *None found* when empty.
- **SBOM**: the number of components, a meter of the four biggest ecosystems by package type (`deb`, `npm`, ...) with the rest as *other* and components without a package URL as *no purl*, and two facts: the **most depended-on component** (counted by direct dependents, each once), and how many components have **no license**. License expressions such as `MIT OR Apache-2.0` are not mapped yet, so those components currently count as "without a license".

### Referring workloads

A table of the workloads that the image's reports name as owner: namespace, kind, name, then buttons for that workload's **VR** (vulnerability), **ES** (exposed secrets), **SBOM** and **CAR** (config audit report) report, and the config audit severities.

- The title shows the totals, for example *12 workloads · 3 namespaces*. At most five rows show; the rest scroll.
- One row per namespace, kind and name; a workload's containers share a row.
- A button is disabled when that report does not exist for the workload.
- A listed workload may no longer run, for example an old ReplicaSet scaled to zero whose reports Trivy kept.

### Vulnerability history

Shown only when history has snapshots for the image. It gives the first-seen date and the number of entries, the **last drift** (the most recent snapshot that added or removed at least one finding) and the **sum of all drifts**, each as a severity grid (arrow up for added, arrow down for dropped), plus a mini bar chart of the snapshots. A button opens the full Vulnerability Reports History page (how it works is described under [History in Configuration](Configuration#history)). With history off, or without snapshots, the box is not shown.

## Buttons and links

Every "open" button opens the target in a **new browser tab**, filtered on the image's digest (or on the report for a config audit). The dialog stays open in the original tab.

## When something is off

| Situation | What you see |
|---|---|
| CVE enrichment off | no KEV/EUVD tag |
| End-of-life data off or missing | the OS tag shows only Trivy's EOSL flag, if any |
| Image updates off | no Update tag |
| History off | no history box |
| A report kind missing or disabled | its card says *Not available*, and its buttons in the workloads table are disabled |
| Image never seen by the digest tracker | no Running tag |
| The digest has no vulnerability, exposed-secret or SBOM report | the dialog cannot load (the server answers *not found*); see the note below |

> **Known rough edge.** If the overview cannot load, the dialog body stays empty, with no message and no toast; the error goes to the browser console only.
