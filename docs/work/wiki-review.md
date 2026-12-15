# Wiki review: closing the footers and caveats

Pass 1 of the cleanup. Every wiki page ends with an italic "Read in the code / Not verified" footer, and about 25 pages carry caveats in the body. This file lists what is open. Nothing has been deleted yet.

**Kinds**
- **B: I can settle it** by reading code or config, or by looking at the public demo with the screenshot tool. I do these first and report; the caveat then goes.
- **C: only you can settle it** (a cluster, a real test, or a decision). Fill the *Your answer* column: `confirmed`, `keep caveat`, `rewrite as ...`, or `drop`.
- **Provenance** ("Read in the 2.0 code: ..."): no reader value. Deleted from every footer in pass 3, no discussion needed.

## 1. Settled by me (B): done

Result: **held** = the claim was right, caveat can go; **changed** = the wiki text was corrected; **moved** = turned out to need a run, now in section 2.

| # | Page | Result |
|---|---|---|
| B1 | Air-Gapped, Image-Updates, Troubleshooting, Watchers-Alerts, Browsing | **changed.** Menu entries are **greyed out**, never hidden (report kinds off in the chart or hidden by the user, History, Scan on Demand, Image Updates). Home, Watcher Status, Log Messages, Settings and About are always active. The "missing from the menu" wording is fixed everywhere |
| B2 | Architecture, CVE-Enrichment | **held**, now a fact: the only source of end-of-life subjects is a watch-pipeline processor, so in the other two models it has nothing to look up |
| B3 | Architecture | **held.** File repository with `useDefaultContext` left true: the Watcher Status service is registered, no watcher is started (empty page) |
| B4 | Browsing-Reports | **held**, claim dropped: columns differ per kind, said so instead of listing them |
| B5 | Browsing-Reports | **changed.** Several-column sort needs **Ctrl/Cmd+click**; a plain click sorts by one column (from the table component's source) |
| B6 | Browsing-Reports | **changed.** The browse pages have **no** Export to CSV; it exists only on the Detailed pages (and the Home widget tables) |
| B7 | Browsing-Reports | **held.** Narrow window: the panels stack, double click gives 50/50 |
| B8 | CVE-Enrichment | **changed.** An empty value disables a family (invalid product id); family matched case-insensitively; env is read at start, the file reloads; names with dots or spaces cannot be set through the environment, only through the file |
| B9 | CVE-Enrichment | **changed, a real error.** The KEV/EUVD and OS tags are in the **Image overview**, not in the compare dialog. Fixed in two places |
| B10 | Comparing-Reports | **held** by code: the dialog gets the page's own loaded list (loaded with the toolbar's severities and namespaces). Not tried on a live page |
| B11 | Comparing-Reports | **held.** Exposed secrets and the check kinds use the same dialog: same bar, 1st and 2nd columns, then that kind's columns |
| B12 | Configuration-Reference | **done.** Key prefixes listed: `vr:`, `fv:`, `dl:`, `sod:`, `persistence:migrations` |
| B13 | Configuration-Reference, History-Internals | **changed.** The ACL on the page was the **1.9** one and wrong for 2.0. Replaced with a derived **candidate** 2.0 ACL (keys and commands), clearly marked untested. Verifying it needs a run (C23) |
| B14 | Configuration-Reference | **done.** `helm lint` and `helm template` (helm 3.17.4) pass for the defaults and for history off, Scan On Demand on, authentication on, file repository on, ingress off. Default render: image tag 1.9.0, ingress rendered, Valkey sidecar 7.2, `INMEMORYCACHE__EXPIREINMINUTES` set, no sidecar when history is off |
| B15 | History-Internals, History, FAQ, Troubleshooting | **changed, a real error.** History does **not** collapse duplicates: every finding entry counts (a CVE in two packages is two), deltas count occurrences. Only the **scores** of repeats are unified (the highest) so the hash is stable. Three pages said "duplicates are merged before comparing"; fixed |
| B16 | History | **changed.** The Delta History chart is one bar per **UTC day**, snapshots of one day are **summed**, empty days are drawn, and it covers at least `vrHistoryMaxAgeDays` |
| B17 | History, History-Internals | **changed.** The chart's sidecar volume is **always a PVC** (no emptyDir option); Valkey runs `--save 60 100` (RDB), so a crash can lose the last changes. A flush empties history, fix tracking, digest lifetimes and scan results, and re-runs the migration on an empty store |
| B18 | Home-Page-Widgets | **partly.** Reach vs EPSS asks for at most 500 ids, highest EPSS first (added). The "rows visible in collapsed lists" and "empty state" caveats are not worth documenting and are dropped in pass 3 |
| B19 | Image-Overview | **held.** The tags (OS, KEV/EUVD only when N>0, Update, Running with the "≥" case), the OS labels, the workloads table (5 rows then scroll), "None found", "Not available" all match the code |
| B20 | Image-Updates-Internals, Observability | **moved to C23.** The exported Prometheus names need a real `/metrics`; the rule is known, only one name is confirmed |
| B21 | SBOM-Reports | **held.** The Severities filter hides counters (columns, quick info, graph badges), does not filter packages. The cluster-level SBOM page is the same component |
| B22 | Scan-On-Demand | **fixed by you.** Delete now removes the scan and, when it is the scan the result came from, the result. Wiki text (yours) matches; P11 is closed |
| B23 | Vulnerability-Data-Internals | **held.** The severity filter selects reports by the stored (summary) counters, `HasAnyOf`, then returns hydrated reports; the SBOM list takes the vulnerability counters from the summaries |
| B24 | Watchers-Alerts-and-Settings | **changed.** The Alerts toolbar is a "Visible levels" selector, shown only when there are alerts. The "no activity" filter hides a watcher that is **green and has never had an event** (per watcher, not per kind) |
| B25 | Watchers-and-Cache | **held.** The flat `INMEMORYCACHE__EXPIREINMINUTES` binds to nothing (no such property); the slice variables use the standard binding |

## 2. Only you can settle (C)

| # | Page | Open item | Your answer |
|---|---|---|---|
| C1 | Air-Gapped-Clusters | An install with all egress denied | Open: needs an environment with egress denied (see closing message) |
| C2 | Air-Gapped-Clusters | Any internal mirror (KEV, EPSS, EUVD, CVE details, endoflife.date) | Open: same, needs a mirror |
| C3 | Air-Gapped-Clusters | An outbound proxy through `HTTPS_PROXY` / `NO_PROXY` (the Kubernetes client in particular) | Open: needs a proxy to test through |
| C4 | Authentication, OIDC-and-Sessions, Recipes | ADFS (`allatclaims` and the whole guide) | Closed: wiki says not tested, written blind |
| C5 | Authentication, OIDC-and-Sessions | Entra groups overage (many groups in the token) | Closed: wiki says not applicable while the groups claim is off |
| C6 | Recipes | The Entra CLI scripts (bash and PowerShell) were never run | Closed: PowerShell tested, bash not (on the page) |
| C7 | Recipes, Scan-On-Demand | The pod templates (OpenShift, mesh, nodes) and the template mounting | Closed: partially tested (on the page) |
| C8 | CVE-Enrichment | A fetch from the real services; the NVD provider | Closed: works, caveat removed |
| C9 | History-Internals | The migration on real 1.9 data; a very long timeline | Closed: tested, caveat removed |
| C10 | History-Internals, Observability, Troubleshooting | The CVE-changes counter regression: confirm or refute on a real change | Open: stays in the wiki (History-Internals box) |
| C11 | Image-Updates, Image-Updates-Internals | The list of tested registries and the Elastic figures (from the earlier page) | Closed: the list on the page is the tested one |
| C12 | Image-Updates | Docker Hub limits, ECR and `subPath` remarks, mirror caveats (earlier page) | Closed: stated as limits from the documentation |
| C13 | Observability | The Serilog file sink through `extraEnvValues` and a volume | Closed: can be done, ingest console logs (on the page) |
| C14 | SBOM-Reports | A very large SBOM in the browser; SPDX export correctness | Closed: large SBOM works, exports checked against SPDX and CycloneDX tools; caveat removed |
| C15 | Scan-On-Demand, Scan-On-Demand-Internals | A scan in a real cluster; a restart in the middle of a scan; the size of a stored SBOM result | Partly: sizes read from the dev Redis (small images only); on the page |
| C16 | Scan-On-Demand | The cloud-registries remark and the Deployment trick (earlier page) | Closed: works; pause image mentioned beside alpine |
| C17 | Security-Model | A narrower role than the group wildcard | Closed: "should work" on the page |
| C18 | Security-Model | Whether Trivy masks the secret value in exposed-secret findings | Closed: first characters shown, secret masked with asterisks (on the page) |
| C19 | Security-Model | HSTS header on the wire; no network policy or penetration test | Open: HSTS on the wire not tested (code uses UseHsts in production) |
| C20 | Watchers-and-Cache, Watchers-Alerts-and-Settings | A quiet cluster keeps watchers green through bookmark and reconnect events; a real failing watcher; the alerts page with data | Open: one-line "Not tested" on both pages |
| C21 | Sizing | The ~500 MB measurement has no cluster size recorded | Closed: current cluster counts added to Sizing (assumption: it is the measured one) |
| C23 | Observability, Image-Updates-Internals, Configuration-Reference | Run once with a real `/metrics` (exported metric names) and with the candidate Valkey ACL (watch for NOPERM) | Metrics: done on a live /metrics (names confirmed). ACL: not run, no Valkey ACL test done |
| C22 | Architecture | The multi-context and file repository models against a cluster | Open: one-line "Not tested" on Architecture |

## 3. Product follow-ups the wiki exposed (not wiki caveats)

These are things I found in the product. The wiki states them as fact; whether they are fixed is your call.

| # | Finding | Where it is stated |
|---|---|---|
| P1 | The chart's `image.tag` is still `1.9.0` on the 2.0 branch | Configuration-Reference, Installation |
| P2 | Chart default `allowAnyCve: true`, application default false | CVE-Enrichment, Configuration-Reference |
| P3 | The chart's ingress is on by default and sign-in is off | Security-Model |
| P4 | `forwardedHeaders` empty means trust everybody | Security-Model |
| P5 | `/metrics` is not behind sign-in | Security-Model, Observability |
| P6 | `inMemoryCache.expireInMinutes` is ineffective (only the four slices are read) | Watchers-and-Cache |
| P7 | `/healthz/ready` always answers ready (and the startup probe uses it) | Watchers-and-Cache |
| P8 | The chart's default sidecar storage class is Azure-only | History, Troubleshooting |
| P9 | `values.yaml` advises 384Mi memory while your measurement is about 500 MB | Sizing |
| P12 | New: the History hash and deltas count entries (a CVE in two packages counts twice) while the live pages show recomputed severities: two sources of "the number" | History, Vulnerability-Data-Internals |
| P13 | New: the Valkey sidecar saves with `--save 60 100` and has no AOF; a crash can lose up to a minute of changes | History |
| P10 | The History CVE-changes counter may undercount new snapshots | History-Internals, Observability |
| P11 | ~~An orphan Scan On Demand result after the last scan row is deleted~~ fixed by you | Scan-On-Demand |

## How pass 2 and 3 go

1. I do all of section 1 and report each as *held* (caveat removed) or *changed* (text corrected).
2. You fill section 2 in one go. Anything you cannot settle yet becomes a one-line "Not tested: ..." in the body, and stays in this file.
3. I delete the provenance footers and the closed caveats everywhere, add one "Status of this wiki" list on Home for the open items, and rerun the link check.
