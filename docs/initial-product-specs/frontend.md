# Frontend (Angular SPA)

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25
- **Status:** describes what exists; it authorizes no work. Evidence, risks, and open questions are in
  [existing-system-map.md](existing-system-map.md). The short paths are explained in [README.md](README.md).
- **Not read line by line:** the home widgets (`features/dashboard`, 19k lines) and `shared/ui` (23k lines), beyond
  their structure, their base classes, and the parts cited here. Nothing was run in a browser.

---

## 1. Stack

| Concern | Choice | Evidence |
|---------|--------|----------|
| Framework | Angular 22.3.4: standalone components, signals, zone change detection with event coalescing. 94 of the 135 components are `OnPush` | `src/frontend/package.json:27-34`; `src/frontend/src/app/app.config.ts:30` |
| UI kit | Optimus UI 2.2.3 (it replaced PrimeNG on 2026-12-09) with an own preset; OpenNG icons, and Material Symbols names in the menu | `src/frontend/package.json:36-38`; `app.config.ts:49-61`; `core/layout/nav-menu/nav-menu.items.ts:23-83` |
| Styling | Tailwind 4 through PostCSS, and SCSS. CSS layers: `tailwind, optimus, app-layer` | `src/frontend/package.json:56-57,81`; `src/frontend/.postcssrc.json`; `app.config.ts:55-58` |
| Graphs | Cytoscape with the fcose layout, and an own layered graph, for the SBOMs | `src/frontend/package.json:39-40`; `shared/ui/cytoscape-graph`; `shared/ui/layered-graph` |
| Real-time | `@microsoft/signalr` 10 | `src/frontend/package.json:35` |
| Markdown | `ngx-markdown`, for release notes and OSV descriptions; sanitized by Angular | `src/frontend/package.json:41`; `shared/ui/advisory-record/advisory-record.component.ts:68` |
| API client | Generated from `backend-api.yaml` by ng-openapi-gen | `src/frontend/build/preBuild.js`; [development.md](development.md) §4 |
| Tooling | TypeScript 6.0 in strict mode with strict templates, ESLint 9 with angular-eslint, Prettier, Karma and Jasmine | `src/frontend/package.json:46-83`; `src/frontend/tsconfig.json:16,29-34` |

The versions are exact, without ranges. Path aliases are `@core/*`, `@shared/*`, `@features/*`, `@api/*`, and `@demo/*`
(`src/frontend/tsconfig.json:6-12`).

## 2. Source layout

```text
src/frontend/src/
  api/                      generated client (ignored by git; made by `npm run prebuild`)
  app/                      500 files, 61k lines
    app.config.ts           providers: HTTP and interceptors, router, storage, logging, initializer, theme
    app.routes.ts           top-level routes, all lazy
    app.variant-providers.ts   empty hook; the demo build swaps in its own file
    core/           46 files, 3.2k   app-wide singletons
      interceptors/         http-error-logging, kubernetes-context, session-expired
      layout/               nav menu, toolbar, viewport
      logging/              LogService, sinks (console, toast, memory), global error handler
      migration/            changes to the saved table layouts, by app version
      persistence/          PersistenceService and its localStorage implementation
      services/             init, settings, dark mode, alerts, current user, session redirect, scan-on-demand hub
      signalr/              ResilientHubConnection and its factory
      state/                selected Kubernetes context, CVE enrichment, image updates
    features/       212 files, 31k   pages: dashboard (home), trivy-reports, history-reports, image-updates,
                                     scan-on-demand, alerts, watcher-state, log-messages, settings, about, playground
    shared/         235 files, 26k
      abstracts/            base classes of the report pages
      pipes/, utils/        formatting; retry policy, search, severity, version helpers
      ui/                   57 folders: trivy-table, charts, SBOM graphs, image and vulnerability overviews, ...
    themes/                 the Optimus preset
  demo/                     1.7k lines: a fake backend in an interceptor, for the static demo build
  environments/             baseUrl './'
```

## 3. Bootstrap

```mermaid
sequenceDiagram
    participant Idx as index.html (boot screen)
    participant Init as MainAppInitService
    participant BE as Backend

    Idx->>Init: provideAppInitializer
    Init->>Init: storage init, dark mode, saved settings
    par each retried for ever (0.5 s to 10 s backoff, 10 s timeout)
        Init->>BE: GET api/backend-settings
        Init->>BE: GET api/app-versions/current-version
        Init->>BE: GET api/auth/me
    end
    Note over Idx,Init: while the backend is away: "Server unavailable, retrying (attempt n)…"
    Init->>Init: merge the enabled reports with the user's saved choice
    Init->>Init: migrate the saved table layouts (saved version -> current version)
    Init-->>Idx: the app replaces the boot screen
```

Evidence: `core/services/main-app-init.service.ts:42-98,141-176`.

- **The backend's settings drive the UI.** Every optional feature (history, CVE and advisory details, enrichment, end of
  life, image updates, Scan on Demand) starts as off until `backend-settings` answers, so nothing flashes (lines 21-39).
- **The user's report choice is layered over the backend's.** The user can hide enabled kinds. A kind the backend
  enables later is added by itself, because the previous defaults are saved too (lines 141-156).
- **A 4xx other than 408 and 429 stops the start** with a message on the boot screen (lines 90-97). A 401 also starts
  the sign-in redirect (§5).

## 4. Navigation and routes

| Menu section | Entries |
|--------------|---------|
| (top) | Home |
| Namespaced | Vulnerabilities, Vulnerabilities History, SBOMs, Config Audits, Exposed Secrets, RBAC Assessments, Infra Assessments |
| Cluster Level | Vulnerabilities, SBOMs, RBAC Assessments, Compliance, Config Audits, Infra Assessments |
| Tools | Scan on Demand, Image Updates |
| System | Watcher Status, Log Messages, Settings, About |

Evidence: `core/layout/nav-menu/nav-menu.items.ts:21-83`.

- **Disabled, not hidden.** An entry whose report kind or feature is off is greyed out (line 111). The routes themselves
  are not guarded: a typed URL opens the page, which then shows whatever the backend answers.
- **"Detailed" pages** (one row per finding) have no menu entry. The toolbar of a report page opens them in a new tab
  (`shared/abstracts/pages/trivy-report-data-page-base.ts:67-74,204-206`).
- **Lazy routes:** `src/frontend/src/app/app.routes.ts:3-63`, `features/trivy-reports/trivy-reports.routes.ts:3-189`,
  and `features/history-reports/history-reports.routes.ts:3-20`. `open-trivy-rep` opens one report from query
  parameters. Unknown paths go to Home.
- **A playground page ships to production** under `test1` (`app.routes.ts:45-49`; map, risk 18).
- **The context selector** is in the drawer, and only when there is more than one context
  (`core/layout/nav-menu/nav-menu.component.html:106-113`).

## 5. Talking to the backend

The root URL is `./` (`src/frontend/src/environments/environment.prod.ts:3`) and `index.html` has `<base href="./">`, so
the app works under any ingress path. The generated client uses relative paths ([development.md](development.md) §4).

**Interceptors**, in this order (`src/frontend/src/app/app.config.ts:32-40`):

| Interceptor | Behaviour | Evidence |
|-------------|-----------|----------|
| `httpErrorLoggingInterceptor` | Logs every failed call to the console and the Log Messages page, without a toast | `core/interceptors/http-error-logging.interceptor.ts:8-19` |
| `kubernetesContextInterceptor` | Adds `X-Kubernetes-Context` when a context is selected; the call that lists the contexts never carries it | `core/interceptors/kubernetes-context.interceptor.ts:6-21` |
| `sessionExpiredInterceptor` | On a 401 from the backend, starts the sign-in redirect; a 403 is left to the page | `core/interceptors/session-expired.interceptor.ts:11-27` |
| variant interceptors | None; in the demo build, the fake backend | `src/frontend/src/app/app.variant-providers.ts:8-13` |

**Session gone.** `SessionRedirectService` sends the browser to `<base>auth/login?returnUrl=~/<current page>`, once per
page. A second 401 within 30 seconds shows an error that stays, instead of a redirect loop
(`core/services/session-redirect.service.ts:22-52`).

**Selected context.** `KubernetesContextStateService` starts with the first HTTP call and reads
`api/kubernetes-contexts` with retries. It takes the saved context if it still exists, otherwise the backend's current
one (`core/state/kubernetes-context-state.service.ts:17-27,47-69`). Requests sent before that answer carry no header,
so the backend uses its own current context. Every page loads again when the context changes
(`shared/abstracts/pages/data-page-base.ts:22-33`); the pages with a master-detail view do it twice, because that
component asks for a refresh too (`shared/ui/generic-master-detail/generic-master-detail.component.ts:116-127`).

## 6. Report pages and tables

```text
DataPageBase                                loader, loading flag, reload on context change
├── NamespacedDataPageBase                  "detailed" pages: one flat list, all rows
└── TrivyReportMasterDetailDataPageBase     master and detail, toolbar filters, search, compare
    ├── ClusteredScoped…                    cluster-level kinds
    ├── NamespacedResource…                 one row per resource (config audit, RBAC, infra)
    └── NamespacedAggregate…                one row per image digest (vulnerabilities, exposed secrets)
```

Evidence: `shared/abstracts/pages/*.ts`. The SBOM, compliance, and history pages build on `DataPageBase` themselves.

- **Filters in the toolbar.** Namespaces and severities go to the backend, which answers "as if" only those existed;
  they are saved per page. The search runs in the browser on the loaded rows
  (`trivy-report-data-page-base.ts:39-50,146-166`).
- **Only Critical and High are shown at first**, on the report pages, SBOM, compliance, history, and Home, until the
  user picks more (`shared/ui/page-toolbar/page-toolbar.types.ts:50`).
- **No server-side paging.** A page loads every row of its kind, and the browser sorts, filters, and compares (map,
  risk 16). Virtual scrolling keeps the rendering cheap
  (`shared/ui/trivy-table/trivy-table.component.html:25-26`).
- **`trivy-table`** wraps the Optimus table: column filters, multiple sort, reordering and resizing, CSV export, row
  expansion, and the state saved per table.
- **Table state** reaches `PersistenceService` through a directive that replaces the table's `getStorage()` method on
  the instance (`shared/ui/trivy-table/persisted-table-state.directive.ts:5-29`). That method is not a documented
  extension point, and the comment says it was checked against Optimus 1.0.2 and must be checked again on upgrades; the
  app is on 2.2.3. Not certain, please verify: that the saved layouts still work after an upgrade.

## 7. Home

`features/dashboard` holds 21 widgets in 6 groups, with the filters (window of changes, namespaces, severities, active
images only) in the toolbar (`features/dashboard/dashboard.component.html:1-201`):

| Row | Widgets |
|-----|---------|
| 1 | Since last visit; data health |
| 2 | "Where is" searches: vulnerability, package, check, license |
| 3 | New vulnerabilities; new fixes; known exploited; exposed secrets |
| 4 | History drift; new images; reach against EPSS |
| 5 | Image updates; rebuilds; base OS (end of life); oldest images |
| 6 | Compliance; failing checks; fix waiting; package hotspots |

Every widget extends `HomeWidgetBase` (one widget per group can be expanded;
`features/dashboard/home-widget-base/home-widget.base.ts:27-137`) and loads its data with Angular's `rxResource`, which
drops the answer of an outdated request. Nothing refreshes by itself: the user presses the refresh button.

## 8. Real-time

`ResilientHubConnection` wraps SignalR (`core/signalr/resilient-hub-connection.ts:28-164`): it retries the first start,
reconnects with a 1-30 second backoff, starts over when SignalR gives up, and shows a toast only from the third failure
in a row. On a 401 it stops for good and starts the sign-in redirect.

| User | Behaviour | Evidence |
|------|-----------|----------|
| `AlertsService` (the bell) | Clears its list when the connection drops; the hub sends every current alert again after a reconnect | `core/services/alerts.service.ts:26-38`; `Api/Alerts/Hubs/AlertsHub.cs:9-20` |
| `ScanOnDemandHubService` | Connects only when Scan on Demand is on. Each "changed" message makes the page read its list again; without the hub, the page polls every 5 seconds while a scan is open | `core/services/scan-on-demand-hub.service.ts:25-43`; `features/scan-on-demand/scan-on-demand.component.ts:223-261` |

Report data is not pushed. A page shows what it loaded until the user refreshes.

## 9. Client-side logging

`LogService` gives each entry to three sinks (`core/logging/provide-logging.ts:9-16`): the console, a toast (warnings
and errors by default; errors stay until closed), and memory (the last 500 entries, shown on the Log Messages page;
`core/logging/sinks/memory.sink.ts:8`).

- **Storm protection:** equal warnings or errors within 5 seconds are dropped and counted
  (`core/logging/log.service.ts:21-25,84-99`).
- **A failing sink** is reported to the console and does not stop the others (lines 127-136).
- **Uncaught errors** reach the same service through the global error handler
  (`core/logging/global-error-handler.ts:8-18`).
- **Nothing is sent to the backend:** an error in a user's browser is known only to that user.

## 10. Browser storage

Everything goes through `PersistenceService`; the implementation is `localStorage`, and a store on the backend could
replace it in one provider (`core/persistence/persistence.service.ts:1-10`;
`core/persistence/local-storage-persistence.service.ts:6-40`; `src/frontend/src/app/app.config.ts:43`). Errors are
swallowed: without storage the app works, and forgets.

| Key or prefix | Content | Evidence |
|---------------|---------|----------|
| `trivyTable.*`, `csvFileName.*` | State per table; last CSV name per table | `persistence.service.ts:11-12` |
| `pageToolbar.<page>.*` | Namespaces and severities per page | `trivy-report-data-page-base.ts:229-231` |
| `home.*` | Filters of Home | `features/dashboard/dashboard.component.ts:101-104` |
| `settings.appVersion` | The version the saved state belongs to | `main-app-init.service.ts:168-176` |
| `settings.selectedKubernetesContext` | The selected context | `kubernetes-context-state.service.ts:13` |
| `backendSettings.trivyReportConfig*` | The user's report choice, and the last defaults of the backend | `main-app-init.service.ts:132-138` |
| `mainSettings.isDarkMode` | Theme; absent means "follow the system" | `core/services/dark-mode.service.ts:16,94-100` |
| `scanOnDemand.submitForm`, `imageUpdates.*`, `splitter.*`, ... | Form values and layout of single pages | `features/scan-on-demand/scan-on-demand.constants.ts:23`; `features/image-updates/image-updates.component.ts:39-40` |
| last visits per page | The last 20 days the page was opened, for "since last visit" | `features/history-reports/access-tracking.service.ts:8-40` |
| `tod.session-redirect-at` (`sessionStorage`) | Guard against a sign-in loop | `session-redirect.service.ts:16-17` |

**Migrations.** At each start, `MigrationService` applies the steps between the saved and the current version
(`core/migration/migration.service.ts:38-159`). For 2.0 there are 30 steps: renamed and removed columns, and "starts
with" text filters turned into "contains" (`core/migration/migration.constants.ts:16-167`). There is no way back: after
a downgrade, a 1.9 app reads layouts of 2.0.

## 11. Build output

- **Builder:** `@angular/build:application` (esbuild). The initial bundle warns at 1 MB and fails at 5 MB; the style of
  a component warns at 3.5 kB and fails at 4 kB (`src/frontend/angular.json:25-64`).
- **Demo variant:** `ng build --configuration demo` replaces `app.variant-providers.ts`, adds the recorded data, and
  uses `#/` URLs, so any static host can serve it (`src/frontend/angular.json:65-95`;
  `src/frontend/src/demo/app.variant-providers.demo.ts:13-50`). No demo code is in the normal bundle.
- **Image:** the Docker build makes gzip (level 9) and brotli (level 11) copies of the js, css, and svg files
  (`build/dockerfile:15-21`), and the backend serves them from `wwwroot`.
- **Caching:** files with a hash in their name are kept for 30 days as immutable, other files are checked on each use,
  and `index.html` is never stored (`Composition/Api/ApiApplicationPipelineExtensions.cs:97-141`).

## 12. Defects and limits

Found by reading the code against this document; the numbers are local to this list.

1. **A removed alert stays in the browser.** The bell removes an alert by comparing `emitterKey` with `!==`
   (`core/services/alerts.service.ts:97-99`). In 2.0 that field is a list, and two lists parsed from two messages are
   never the same object, so nothing is removed (reproduced with the same filter in Node.js). *Failure:* a watcher fails
   and recovers; the bell keeps counting the alert, and a second failure adds it again, until the hub reconnects or
   the page is reloaded. In 1.9 the field was a string and this worked.
2. **The last answer wins, not the last request.** The base class subscribes to each load without cancelling the one
   before (`shared/abstracts/pages/data-page-base.ts:41-48`), and every filter or context change starts a load
   (`trivy-report-data-page-base.ts:97-110`). The SBOM page does the same per selected image
   (`features/trivy-reports/sbom/sbom-reports/sbom-reports.component.ts:101-113`). *Failures (inferred):* the user adds
   "Low" (a big answer) and takes it away again (a small one); the big answer arrives last, and the table shows findings
   the toolbar says are filtered out. Or the user switches from cluster A to B while A is still answering, and sees A's
   reports under B's name. A failed load has the same effect: the old rows stay, and only a toast tells
   (`data-page-base.ts:60-63`). Other components do cancel (`shared/ui/cve-record/cve-record.component.ts:136`).
3. **The bell does nothing on the Alerts page.** It raises a refresh signal
   (`core/layout/nav-menu/nav-menu.component.ts:183-189`) whose only reader has an empty effect
   (`features/alerts/alerts.component.ts:77-79`). The open page also does not follow new alerts; its own refresh button
   works.
4. **A report opened from another page pulls the selection back** (inferred, minor). The digest it was opened with is
   never forgotten, so each refresh or filter change selects that image again
   (`shared/abstracts/pages/namespaced-trivy-report-data-page-base.ts:63-82`).
5. **Leftovers** (found by searching for the names):
   - the `test1` page;
   - components no route or template uses: `features/dashboard/widgets/cluster-rbac`,
     `features/trivy-reports/sbom/cluster-sbom-reports-detailed` (a generated stub that says "works!"), and the home
     widget placeholder and namespaces footer;
   - unused helpers: `shared/pipes/cell-row-array.pipe.ts`, `shared/pipes/line-height.pipe.ts`, and
     `color.utils.ts`, `cron.utils.ts`, and `trivy-table.utils.ts` in `shared/utils/`;
   - the unused `multiline` cell type (`shared/ui/trivy-table/trivy-table.component.html:506-508`), and commented-out
     code (`features/watcher-state/watcher-state.component.ts:71-84`).

## 13. Tests and quality

- There are no tests: no `*.spec.ts` file, although Karma is set up (`src/frontend/src/test.ts`;
  `src/frontend/karma.conf.js`).
- `npm run lint` runs ESLint and a Prettier check, by hand ([development.md](development.md) §6).
- The Docker build is the only build in CI.
