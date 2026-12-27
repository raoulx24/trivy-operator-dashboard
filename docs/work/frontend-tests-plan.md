# Frontend tests plan

Status: slices 0 to 5 done, with all the extractions (section 6).

Paths are relative to `src/frontend/src/app`, unless they say otherwise.

## 1. Test runner

**Recommendation: Vitest, through Angular's own `@angular/build:unit-test` builder, with jsdom.**

| Option | For | Against | Verdict |
|---|---|---|---|
| **Vitest + jsdom** | Angular's default for new projects; no browser needed, also in CI; the builder is already installed (`@angular/build` 22.3.2) | jsdom has no layout, `matchMedia` or View Transitions: they need stubs, or a real browser | **chosen** |
| Vitest, browser mode (Playwright) | same runner and same specs, real layout and CSS | downloads a browser; slower | later, only for the specs that need it |
| Karma + Jasmine (configured before) | still supported by Angular; real browser | Karma itself is deprecated: no new features or general bug fixes (its README) | drop |
| Jest | widely known | not a runner of the Angular builder (it offers `vitest` and `karma`), so it needs third-party glue | no |
| Playwright end-to-end | tests real pages; the static demo build could feed it without a backend | does not replace unit tests; the demo fixtures are not committed, so CI does not have them | separate decision, after P1 |

There are no specs to migrate, so changing the runner now costs only configuration.

## 2. Setup (slice 0, done)

The steps as planned. What came out different: the test target names `zone.js` as its polyfill (inheriting `src/polyfills.ts` gave a build warning); the specs import from `vitest` instead of using global types; `istanbul-lib-instrument` and `@angular-devkit/build-angular` were unused and are gone; no coverage package yet.

1. Add `vitest` and `jsdom` as dev dependencies (pinned, like the others), and `@vitest/coverage-v8` if coverage is wanted.
2. `angular.json`: the `test` target uses `@angular/build:unit-test`. Its current options (`main`, `karmaConfig`, `assets`, `styles`...) go away; polyfills, so zone.js too, are inherited from the build target.
3. `tsconfig.spec.json`: types `vitest/globals` instead of `jasmine`; remove `src/test.ts` from `files`.
4. Delete `karma.conf.js` and `src/test.ts`; remove the `karma*`, `jasmine-core` and `@types/jasmine` packages. `istanbul-lib-instrument` and `@angular-devkit/build-angular` look removable too: check that nothing else uses them.
5. `package.json`: add `"pretest": "node build/preBuild.js"`. `src/api` is generated and git-ignored, so on a clean checkout the specs would not compile without it.
6. A setup file with the shared stubs (`matchMedia`, `ResizeObserver`), plus two helpers: an in-memory `PersistenceService` and a fake `HubConnectionLike`.
7. CI: the job `test-frontend` in `tests.yml`, started by hand, apart from the image build. Update "Running unit tests" in `DEV_NOTES.md`.

Done when one trivial spec and one `TestBed` spec pass, with `npm test` and in a single run (`ng test --no-watch`).

A spec can render a component with Optimus UI (`TrivyTableComponent`), and cytoscape runs headless. **Not verified yet:** a spec that renders `ngx-markdown`, and the CI job on GitHub.

### Conventions

- `x.spec.ts` next to `x.ts`.
- Test through the public API; do not make members public only for a test. Move pure logic to its own file instead.
- Vitest fake timers, not `fakeAsync` (Angular recommends this for Vitest).
- Fix the clock and the time zone in every spec about dates.
- No snapshots of whole templates: they break on each visual tweak.

## 3. How to read the tables

- **Priority**: P0 = a mistake loses user data, shows wrong security data, or breaks the whole app. P1 = logic with real rules, a wrong result is visible on one page. P2 = useful, but costlier to set up or less harmful when wrong.
- **Cases**: estimated number of test cases.
- **Effort**: S = plain calls, little or no setup. M = stubs, fake timers or `TestBed`. L = renders a component with Optimus, or the logic must be extracted first.

| Priority | Cases | Share |
|---|---|---|
| P0 | ~193 | 31% |
| P1 | ~265 | 42% |
| P2 | ~170 | 27% |
| **Total** | **~628** | |

If Claude writes them, the writing itself is about 3 minutes for P0 and 10 minutes for everything (assuming ~130 tokens per case), plus test runs and fixes, which cannot be estimated before slice 0. Your review will take longer than the writing, so the slices below are sized for review.

## 4. P0

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `AlertsService` | `core/services` | add, remove by emitter + key (the bug of 8.1), same alert sent twice, cleared on reconnect | 8 | S |
| `MigrationService`, `trivyMigrations`, `VersionUtils` | `core/migration`, `shared/utils` | every action; version bounds; widths with and without the expander column; filters and sorts carried or dropped; running twice changes nothing; a real 1.x saved state brought to 2.0 | 30 | M |
| `TrivyReportCompareService` | `shared/ui/generic-reports-compare` | only first / only second / both; counts; grouped values joined and sorted; `modified`; missing values as `N/A`; `\|` and `_` inside values | 18 | M |
| `vulnerability-reports-history.mapper` | `features/history-reports/...` | first + added - dropped = last; severities left out (`-1`); window start in UTC; unsorted details; no deltas | 16 | M |
| `PersistenceService`, `LocalStoragePersistenceService` | `core/persistence` | conversions, invalid JSON, JSON that is not an object, storage that throws, prefix lookup | 16 | S |
| `RetryPolicy`, `retryWithBackoff`, `isTransientError` | `shared/utils` | backoff, cap, jitter bounds, retries exhausted, which statuses are retried | 14 | S |
| `ResilientHubConnection` | `core/signalr` | first start retried; restart after close; stop; 401 stops and calls back once; toast only from the n-th failure; quiet mode | 16 | M |
| `MainAppInitService` | `core/services` | saved report types merged with the backend's; "none enabled" is not "nothing saved"; new types added; retry; non-transient error; migrations and saved version | 16 | M |
| `SessionRedirectService` and the 3 interceptors | `core/services`, `core/interceptors` | one redirect for many 401s; loop guard; return URL under an ingress path; other hosts and 403 ignored; context header set or not; error rethrown | 16 | M |
| `KubernetesContextStateService` | `core/state` | saved context valid / gone; fallback to the backend's; unknown context refused; load error | 9 | S |
| `ReportSearchUtils` | `shared/utils` | match in row or details, dimmer rules, compared rows with separators | 16 | S |
| `TrivyReportMasterDetailDataPageBase` and the namespaced bases | `shared/abstracts/pages` | restored filters; query params; reload only on a real change; vanished namespace dropped; hidden columns; search; compare options | 18 | M |

Notes:

- `SessionRedirectService` calls `window.location.assign`, which jsdom does not let a spec replace. It now takes the document from Angular's `DOCUMENT` token, which a spec provides.
- `ResilientHubConnection` builds its `HubConnection` itself: the spec replaces `HubConnectionBuilder.prototype.build`.

## 5. P1

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `CronPipe` | `shared/pipes` | table of expressions: steps, ranges, lists, names, macros, Sunday as 7, invalid input | 24 | S |
| `PurlPartsPipe` | `shared/pipes` | npm scope, maven, golang, deb/apk/rpm, encoded values, qualifiers, not a purl | 12 | S |
| `public-record.utils` | `shared/utils` | CWE and CVE/OSV links, GHSA/CGA casing, text unwrapping, CVSS version | 16 | S |
| `tag-builds.utils` | `shared/utils` | segments, overlapping builds in stripes, awaiting rescan, handed over digests, markers, tip lines | 18 | M |
| `eol-runway.state`, `imageOsTag` | `shared/ui/eol-runway`, `shared/ui/image-overview` | state boundaries (today, 30 days), relative text, Trivy and end of life data disagreeing | 20 | S |
| `VulnerabilityTagsPipe`, `ExploitedLabelPipe`, `exploitedCveIds` | `shared/ui/trivy-table` | KEV / EUVD / both; only status `Ok`; EPSS below 1%; not a CVE | 12 | S |
| `generic-sbom.grouping`, `generic-sbom.severity` | `shared/ui/generic-sbom` | group per package type, layers, worst severity with a filter | 16 | S |
| `scan-on-demand.constants` (functions) | `features/scan-on-demand` | duration, missing types, previous digest, message, which buttons are disabled | 18 | S |
| `image-updates.constants` (functions), `ImageUpdateUtils` | `features/image-updates`, `shared/utils` | check label, exclusions, floating tag, newer tags, tag to scan, has update | 20 | S |
| `HomePivotState`, `home-pivot-graph` | `features/dashboard/home-pivot` | selects narrowing each other, toggle, heatmap day; nodes, edges and counts | 20 | M |
| `home-list-sort`, `home-list-filter`, `home-collapsed` | `features/dashboard` | three-click cycle, ties keep their order, missing moments last, day ranges | 18 | S |
| `LogService`, `normalizeError`, `MemorySink` | `core/logging` | repeats dropped and counted, sweep, failing sink isolated, 500 entries limit | 16 | S |
| `CveEnrichmentStateService`, `ImageUpdatesStateService`, `ScanOnDemandHubService` | `core/state`, `core/services` | loads once, does nothing when disabled, keys, error, reload on reconnect | 14 | S |
| `AccessTrackingService` | `features/history-reports` | one entry per UTC day, 20 kept, unreadable value | 6 | S |
| `CvssExplanationService` | `shared/ui/cvss-vector-details` | one vector per version (2, 3.x, 4), unknown metric, `X` values, radar | 10 | S |
| `SeverityUtils` and the severity pipes | `shared/utils`, `shared/pipes` | names, ids, gray / hidden options, input array left untouched (see 8.3) | 18 | S |
| `OptimusTableStateUtil` | `shared/utils` | each "clear" on a real saved state | 7 | S |

## 6. P2

| Class | Where | What to test | Cases | Effort |
|---|---|---|---|---|
| `TrivyTableComponent` | `shared/ui/trivy-table` | third click removes the sort; hidden column loses filter and sort; CSV without hidden columns; Showing chip; header actions; selection | 22 | L |
| `GenericReportsCompareComponent` | `shared/ui/generic-reports-compare` | walk, swap, only modified, severity cells, DTOs requested | 12 | M |
| `ToolbarService` (`fit`) | `core/layout/toolbar` | collapse and expand order, margin, no flipping, new page starts over | 10 | M |
| `NavBarVisibilityService` | `core/services` | several owners, scroll up reveals, at the top, hover | 10 | S |
| `GraphDeleteHistory`, graph navigation | `shared/ui/cytoscape-graph` | delete, undo, redo, show all (cytoscape runs headless) | 14 | M |
| `DashboardComponent` (window and filters) | `features/dashboard` | start of each window, clamped last visit, invalid saved filters | 10 | M |
| Grouping in the home widgets: fix waiting, history drift, base OS, `home-where-is.base` | `features/dashboard` | groups, order, totals; **move the pure part to its own files first** | 24 | L |
| `GenericSbomComponent` (parents, children, filters) | `shared/ui/generic-sbom` | dependency walk, cycles, severity filter | 12 | M |
| `CurrentPageService`, `DarkModeService`, `SettingsService` | `core/services` | titles, restore, system theme change, invalid saved value | 14 | S |
| Small pipes with a rule: `FriendlyTimePipe`, `VulnerabilityCountPipe`, `UnPascalCasePipe`, `WeekdayNamePipe`, `GenericObjectArraySummaryPipe` | `shared/pipes` | a few values each, UTC and local | 16 | S |
| Chart maths: scatter scales and lasso, heatmap levels, layered graph order | `shared/ui` | ticks, point in polygon, thresholds; **needs extraction** | 16 | M |
| `ScanOnDemandComponent` | `features/scan-on-demand` | submit errors, polling only while the hub is down, Esc | 10 | M |

Notes:

- `TrivyTableComponent` is tested with its template and the real Optimus table, as it relies on the internals of that table (`_columns`, `_multiSortMeta`, `_filter`): an Optimus upgrade that changes them fails these specs. Without virtual scroll, which needs a layout.
- The other components are tested by their class, with an empty template: a mistake in their templates is not caught.
- `VulnerabilityCountPipe` was already covered with `SeverityUtils` (P1).

### Extractions

Done. Each one only moved code, with its specs.

| # | New file | Functions | Taken from |
|---|---|---|---|
| 1 | `shared/ui/heatmap-levels.ts` | `quantileThresholds(values, levels)`, `levelOf(value, thresholds)` | `activity-heatmap` and `matrix-heatmap`, which had the same code twice |
| 2 | `shared/ui/scatter-select/scatter-select.scale.ts` | `buildScale`, `linearTicks`, `logTicks`, `isInside` (the lasso) | `scatter-select.component.ts`: were already functions outside the class |
| 3 | `features/dashboard/home-fix-waiting/home-fix-waiting.groups.ts` | `toWaitGroups(rows, by, todayMs)`, `sortWaitGroups(groups, by)`, `waitBucketOf(days)`, `waitGroupDetails(group)` | `home-fix-waiting.component.ts` |
| 4 | `features/dashboard/home-history-drift/home-history-drift.boxes.ts` | `toDriftItems(dto)`, `toPairStats(items)`, `toDriftBoxes(items, stats)` | the computed values of `home-history-drift.component.ts` |
| 5 | `shared/ui/layered-graph/layered-graph.order.ts` | `buildGraph(nodes, edges, columnCount)`, `capColumns(...)`, `reach(graph, id)`, `nodesOnPath(graph, selected)`, `nextSelection(graph, current, id)`, `mergeEdges(...)`, `reduceCrossings(...)` | `layered-graph.component.ts` (was 894 lines) |
| 6 | `features/dashboard/home-where-is-base/home-where-is.filter.ts` | `allowedNamespaces(...)`, `allowedImages(...)` | `home-where-is.base.ts` |

Base OS is left out: its rules are the end of life states, already covered (P1), and what remains is one sort and the layout of the boxes.

## 7. Not worth it (low priority)

| What | Why |
|---|---|
| `src/api` (generated client) | generated; the compiler already checks its use |
| Column definitions (`*.constants.ts` of the reports, `cytoscape-graph.styles.ts`) | configuration; a spec would only repeat it. The functions in such files are listed above |
| The report pages (`*-reports.component.ts`) and their detailed versions | thin; their logic is in the page bases (P0) |
| Drawing of the chart components (heatmaps, timelines, gauges, bars, radar) | SVG output: better judged by eye. Only their maths is in P2 |
| `app-logo`, `app-wordmark`, `icon`, `network-fill`, skeletons, `corner-marker` | decoration |
| Popover, splitter, scroller, virtual scroller, view transitions, motion | depend on real layout: jsdom would only test the stubs. Browser mode, if they ever break |
| Dialog wrappers (`*-dialog.component.ts`), `trivy-box`, theme and user switchers | almost no logic |
| `themes/*.preset.ts`, `environments`, route files, `app.config.ts` | configuration |
| `CapitalizeFirstPipe`, `CounterIconPipe`, `NumberStringUtil`, other one-liners | too simple to break unnoticed |
| `features/playground` | not a product feature |
| `src/demo` | not production code. Exception to consider: `DemoReportFilter`, because it copies backend rules and can drift |
| `CronUtils`, `ColorHelper`, `TrivyTableUtils`, `ComputedHeightPipe`, `CellRowArrayPipe`, `SeverityUtils.getCssColorHover` | no use found in `src/app`: delete rather than test |

## 8. Found while reading the code

Found by reading, not by running the app. Decide on each before its spec is written, so the spec does not record a bug as expected behaviour.

1. **Removed alerts stayed in the list (bug, fixed).** `AlertsService.removeAlert` compared `emitterKey`, a `string[]`, with `!==`, so nothing was removed until a reconnect or a page reload. It now compares the values, and a spec covers it.
2. **An alert could show twice (bug, fixed, rare).** An alert raised while a page connects comes both in the list the hub sends on connect and as a new one. `AlertsService.addAlert` now replaces the alert with the same emitter and key. (Updated alerts, feared at first, are not a case: the backend raises each alert once until it is removed.)
3. **`SeverityUtils.getNames` sorted the array it receives (bug, fixed).** Displaying the selected severities of a table filter reordered them. It sorts a copy now.
4. **Pre-release versions equal the final one.** `VersionUtils.parseVersion` reads `2.0.0-beta.1` as `2.0.0`. A browser that already ran a beta skips any `2.0` migration step added after that beta, and the About page does not offer 2.0.0 to a beta user. **By design**: the betas are not public.
5. **"Rescan pending" counts as an update.** `ImageUpdateUtils.hasUpdate` ignores `awaitingRescan`, although a newer build of the tag was already seen in the cluster, and only a new scan can tell whether the old one still runs. The Home counter of rebuilt tags leaves these images out, the update pills do not. **Kept as is** (decided): the specs should expect it.
6. **A compared row could be marked as modified when nothing differs (bug, fixed, rare).** `TrivyReportCompareService.mergeValues` set `modified` when values were merged within one side. The sides are now compared only once complete.
7. **The SBOM compare did not pair the versions of a package (fixed).** The match key had the version in it, so an upgraded package showed as two rows. The backend now makes it from the package without its version and distro (`PackageKey`, as for the vulnerabilities): one row per package, with all its versions on each side. With several versions, which one became which is not guessed. The recorded demo data still has the old keys, until it is recorded again.
8. **An older answer could replace a newer one (bug, fixed).** `DataPageBase.getTableDataDtos` now cancels the request before it. The same was done for the SBOM of the chosen image (SBOM reports) and for the full SBOMs of the cluster page.
9. **A change of Kubernetes context asked for the reports twice (fixed).** The page (`DataPageBase`) and the component in it (`GenericMasterDetailComponent`, `GenericSbomComponent`) both reacted. Only the page does now, as a full refresh, so the namespaces offered are read again too.
10. **A refresh brought back the image the page was opened for (bug, fixed).** The image is now selected only until the user chooses something. Vulnerability, exposed secret and history reports.
11. **A report with only unknown vulnerabilities could not be compared (fixed).** `hasSeverities` counts the unknown ones too, so such a report can be compared and is offered in the compare dialog.
12. **`ResilientHubConnection` started again while a retry waits would start twice (not reachable today).** Nothing in the app stops and starts a hub again.
13. **`CronPipe` described some unusual schedules wrongly (bug, fixed).** A step past the end of its range leaves only the first value (`*/90 * * * *` is "every hour"), and a step of 1 is any value.

14. **The third click did not remove a restored sort (bug, fixed).** Only when the table was created with its data already there: Optimus restores its state before `trivyTable` is set, so `TrivyTableComponent.onTableStateRestore` read no sort. It now reads it from the state the event brings.
15. **The graph of the SBOM could show the severity badges of the image before (bug, fixed).** `GenericSbomComponent.graphNodeSeverities` was made again only when the severities filter changed, and the graph put it over the severities of the new nodes. It is now dropped when the nodes are built again.
16. **A package hidden in the graph kept its old badge (bug, fixed, minor).** Hidden, then the severities filter changed, then shown again. A change of the filter now covers the hidden packages too.

No `it.fails` spec is left. Such a spec holds a known bug: it passes while the bug is there. Once it is fixed the spec fails, and `.fails` is to be removed.

## 9. Order of work

Each slice ends with all tests green and a stop for review.

| Slice | Content | Cases |
|---|---|---|
| 0 | setup and CI, two sample specs | 2 |
| 1 (done) | P0, plain logic: compare, history mapper, persistence, retry, search, migrations | 208 (estimated ~110; many are one-line table rows, 76 of them for the 19 migrated tables) |
| 2 (done) | P0, services: alerts, hub connection, app init, session and interceptors, context, page bases | 93 |
| 3 (done) | P1 | 289 (estimated ~265) |
| 4 (done) | P2 without the extractions | 144 (estimated ~130) |
| 5 (done) | P2, the extractions with their specs | 61 |

Suggested minimum before the 2.0.0 release: **slices 0 to 2**. Migrations matter most there, because they run once on every user's saved tables.

No coverage threshold at first. After slice 3, a threshold on `core` and `shared/utils` only would make sense; one for the whole app would push towards the tests of section 7.

## 10. To decide

1. The minimum before 2.0.0: slices 0 to 2?

## Sources

- [Angular: Testing](https://angular.dev/guide/testing), [Migrating from Karma to Vitest](https://angular.dev/guide/testing/migrating-to-vitest), [Karma and Jasmine](https://angular.dev/guide/testing/karma)
- Karma's deprecation: the README of the `karma` package (6.4.4)
- Builder options: `node_modules/@angular/build/src/builders/unit-test/schema.json`
