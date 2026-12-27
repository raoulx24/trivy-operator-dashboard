# Implementation grading

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25. Replaces the grading of 2026-11-29 (commit `d69abcc0`).
- **Stance:** independent review, as critical as the evidence allows. Every grade names its evidence, here or in the
  [map](existing-system-map.md); nothing is graded on taste alone. The short paths are explained in
  [README.md](README.md).
- **Status:** an assessment, not a decision. It authorizes no work, and it does not replace a review by a human.

---

## 0. Method and limits

The basis is the reading recorded in the map and its companion documents, the small test programs named there, and
these measurements:

| Check | 2026-11-29 | 2026-12-25 |
|-------|-----------|------------|
| Tests | 0 | **0**, for 54,806 lines of C# and 60,904 lines of frontend source |
| Backend build | 0 warnings, 0 errors | **Not checked:** the packages are not on this machine, and nothing was downloaded |
| Frontend type check | — | **Not checked:** the packages installed here are still those of Angular 21 |
| ESLint | clean | clean, and no `eslint-disable` in hand-written code. Indicative only: the Angular rules were 21.4.0, 22.8.0 is pinned |
| Prettier | 212 files differ | 7 files differ. Indicative only: 3.9.9 was used, 3.10.3 is pinned |
| `catch (Exception` in the backend | 62 | 70, in 47 files; 26 of them with a filter |
| `async void` | 2 | 2, both in dead code (`Application/Alerts/Internals/`) |
| Blocking calls (`.Result`, `.Wait()`) | 8, harmless | 5, harmless: the tasks have already finished |
| `TODO`, backend and frontend | 10 and 3 | 8 and 3 |
| Backend files over 500 lines | 7, the largest 1515 | 10, the largest 1898 (`HomeService.cs`) |
| Frontend sources over 500 lines | — | 16, the largest 978 (`trivy-table.component.html`) |
| Async actions that take a cancellation token | about 94 of 120 | 109 of 127 |
| Commits since v1.9.0 | 343 | 420 in six months, 413 by one author; median 12 files, 10% above 53, the largest 932 |

**Limits.** Nothing ran against a cluster, a real Redis, or an identity provider, and there was no load test. What the
map calls "inferred" is reasoned from the code; if one of those proves wrong, the grade for correctness rises. Parts of
the home page logic and of the widgets were sampled, not read (see "Not read" in the map).

**Scale.** A from 8.5, B from 7.0, C from 5.5, D from 4.0, F below. Within a band, the lower, middle, and upper third
get `-`, no sign, and `+`: D- from 4.0, D from 4.5, D+ from 5.0. An F gets a `+` from 3.0. The scale and the weights are
those of the last grading, so the numbers can be compared.

---

## 1. Verdict

| Lens | Before | Now |
|------|--------|-----|
| **Engineering design:** ideas, structure, behaviour on failure | B- (7.0) | **B (7.5)** |
| **Release readiness of 2.0:** the weighted score below | D (4.6) | **D (4.95)** |

**What got better.** The findings that weighed most are gone: the history no longer loses the data of running images,
its metric counts new snapshots, the retry loop waits between two tries, and a changed digest leaves nothing behind. The
layers are five projects that the compiler keeps apart. The chart knows the 2.0 settings. There is a wiki of 31 pages
that says openly what was never tried.

**Why the score hardly moves.** The review found new defects about as fast as old ones were fixed, and small programs
confirmed most of these:

- the chart cannot run three of the things it offers (own kubeconfig, file repository, OpenTelemetry without a port),
  and it still installs the 1.9 image;
- an initial list can start over for ever without an alert;
- an alert never leaves an open page, which worked in 1.9;
- a metric that should cover all report stores shows one.

All of them are of the kind that a first test, or one installation of the chart, would have shown. There is still no
test, and the maintainer's own list says that the chart was never installed on a cluster
(`docs/work/to-be-tested.md:13`). That, more than any single defect, is the grade.

**The strongest case against this grade:**

- It is a small open-source project, 2.0 is not released, and "release readiness" punishes work in progress.
- The owners write down what is untested and what is wrong (`docs/work/to-be-tested.md`,
  `docs/work/wiki-review.md:70-86`).
- One instance is a conscious, documented choice (`docs/wiki/Installation.md:119-121`), not an oversight.

These points are fair. The grade stays, because a release branch is where readiness is judged, because a known gap is
still a gap, and because only one of the defects above, the old image, is on those lists.

---

## 2. Scorecard

| # | Dimension | Weight | Before | Now | Grade | In one line |
|---|-----------|-------:|-------:|----:|-------|-------------|
| 1 | Architecture and design | 14 | 7.0 | 7.5 | B | Layers enforced, explicit modes, staged pipeline; type-name switches, ambient context |
| 2 | Correctness and reliability | 15 | 4.0 | 5.0 | D+ | The history bugs are fixed; Redis can still stop everything, and new defects were confirmed |
| 3 | Testing and verification | 12 | 1.0 | 1.0 | F | No test, no gate |
| 4 | Security | 12 | 5.5 | 5.5 | C- | Strong sign-in, off by default; no authorization; trusting defaults |
| 5 | Performance and scalability | 8 | 4.5 | 4.5 | D | Careful with memory; scans of the whole Redis keyspace; one measurement in all |
| 6 | Maintainability | 10 | 5.5 | 6.0 | C | Clean, formatted, commented; the largest files grow |
| 7 | Operability | 7 | 5.0 | 5.0 | D+ | Rich states and job reports; readiness stub, metrics that mislead |
| 8 | Deployment and delivery | 8 | 3.5 | 4.0 | D- | The chart covers 2.0, but three modes fail in it; never installed; no gate |
| 9 | Data and migrations | 5 | 4.5 | 5.0 | D+ | Retention is right; the migration has no way back |
| 10 | Frontend | 4 | 6.5 | 6.0 | C | Modern and tidy; two defects in shared code |
| 11 | Documentation | 3 | 5.0 | 6.0 | C | A good wiki next to documents that contradict the code |
| 12 | Process | 2 | 3.5 | 3.5 | F+ | A branch of six months, commits too large to review |
| | **Weighted total** | **100** | **4.6** | **4.95** | **D** | |

The frontend score falls although the frontend improved: the earlier grading missed two defects that were already there.

---

## 3. The dimensions

### 3.1 Architecture and design: B (7.5)

**For:**

- **The layers are real.** Domain refers to no other project, Application only to Domain, and the API never to the
  infrastructure (the five project files under `src/backend/`).
- **Modes are explicit.** Each feature has a resolver that picks a mode, and a null implementation where it is off, so
  no consumer asks "is it on?" (`Composition/History/HistoryServiceRegistrationExtensions.cs:49-69`).
- **The failure rules of the watchers** are thought through and written down
  (`Infrastructure/Kubernetes/EventPipeline/Services/WatchSessions/KubernetesWatchSession.cs:18-23`).
- **The order of processing is explicit.** Priority stages replaced an order that only happened to work
  (`Application/Shared/EventPipeline/EventDispatchers/EventDispatcher.cs:14-17`).
- **Memory is part of the design:** light reports, shared details, compressed entries, bounded queues
  (`Infrastructure/BackgroundQueues/BackgroundQueue.cs:14-24`; [architecture.md](architecture.md) §5).

**Against:**

- **Wiring by type name.** One file of 1426 lines has 11 `switch` statements on the name of the report type and 106
  `case nameof(…)` labels (`Composition/Trivy/TrivyReportServiceRegistrationExtensions.cs:353-1399`). A forgotten case
  is found at startup, not by the compiler.
- **The stores take their context from the surroundings,** not from the event
  (`Infrastructure/Caching/InMemory/TrivyReports/InMemoryEntityCache.cs:28`). The owners list this among the things that
  matter before several contexts can run (`docs/work/feature-multi-context-notes.md:49-54`).
- **The other modes are poor relations.** Multi-context and file repository lose the home page, the history, the scans,
  and the watcher states.
- **One instance is assumed everywhere:** sessions, scans, migrations, and all stores.

### 3.2 Correctness and reliability: D+ (5.0)

**For:** updates without locks in the stores
(`Infrastructure/Caching/InMemory/TrivyReports/InMemoryTrivyReportCache.cs:20-80`); optimistic transactions for the
delicate writes to Redis; a sign-in that refuses to start when misconfigured; a guarded state machine for the scans
(`Domain/ScanOnDemand/Entities/OnDemandScan.cs`); and four of the five history findings of the last grading fixed, the
fifth withdrawn (the status table in the map).

**Against,** with the numbers of the map's risks:

1. **A lasting Redis problem stops the vulnerability pipeline,** then restarts the pod, then keeps it from starting (7).
   The reports that need no Redis go down with it. This is now the worst finding.
2. **An initial list can start over for ever,** without turning red and without an alert (6, reproduced).
3. **File repository mode reads a random part of the reports** when it is set through the chart (4, reproduced).
4. **An alert never leaves an open page** (20, reproduced), and **a late answer can overwrite a newer one** (21).
5. **The history can miss a namespace** (8), and **images without a digest share one timeline** (10).
6. **A processor that throws loses the event.** It is logged, not repeated (`EventDispatcher.cs:90-110`), so a store can
   differ from the cluster until the next full list.
7. **The readiness check always says ready** (13).
8. Smaller: two requests at the same moment can both pass the limit on queued scans, as the comment admits
   (`Application/ScanOnDemand/Services/OnDemandScanService.cs:41-57`), and a timeout in the startup checks of the scans
   stops the app (18).

### 3.3 Testing and verification: F (1.0)

- **There is no test.** Karma is set up and has nothing to run (`src/frontend/package.json:13`,
  `src/frontend/src/test.ts`).
- **No workflow builds, lints, or tests a change.** Both workflows are started by hand
  (`docker-publish.yml:3-7`, `helm-publish.yml:3-4`).
- **What needs tests most** is what is hardest to check by eye: the timeline of the history, the retention, the merges
  in the stores, the retry rules of the watchers, the migration, the sign-in session, and the modes of the chart. A
  first set would be cheap: a dozen throwaway programs, none longer than about 130 lines, were enough to confirm
  defects named in this document.
- **The credit:** a clean ESLint, and an honest list of what was never tried (`docs/work/to-be-tested.md`).

### 3.4 Security: C- (5.5)

**For:** authorization code with PKCE, server-side sessions with two timeouts, no token in the browser, `__Host-`
cookies, checked return addresses, a same-origin check that covers WebSockets, and audit lines
([backend.md](backend.md) §12). Scan pods get no account token, run without rights, and have a deadline
(`Infrastructure/ScanOnDemand/Kubernetes/ScanPodSpecBuilder.cs:39-136`). No real credential was found in the files read.
The image is non-root and has no shell. New since the last grading: an SBOM of the shipped npm packages
(`build/dockerfile:8-13`), `npm ci`, and a waiting time of three days for new npm releases (`src/frontend/.npmrc:2`).

**Against:**

- **Everything is public by default.** The ingress is on and sign-in is off (`values.yaml:100,306`), so whoever reaches
  the host sees every finding and exposed secret report, and can restart watchers, rebuild caches, and reprocess the
  history (`Api/History/Controllers/VulnerabilityReportsHistoryController.cs:124`). The repository's README recommends a
  sign-in proxy (`README.md:76-79`); the chart neither turns a sign-in on nor warns that there is none.
- **Signed in means allowed.** There are no roles (`docs/work/oidc-authentication.md:468`), so everybody who can sign in
  can start pods when Scan on Demand is on, by default from any registry (`values.yaml:210-229`).
- **Trusting defaults:** forwarded headers from anybody, with a warning in the log only when sign-in is on
  (`Composition/Api/ApiServiceRegistrationExtensions.cs:103-110`); `allowAnyCve: true` in the chart (`values.yaml:190`);
  the whole app on the metrics port ([kubernetes.md](kubernetes.md) §9); the image update check calls every registry
  that a workload names.
- **A pod that the `restricted` standard rejects,** and a rotated secret that does not reach it
  ([kubernetes.md](kubernetes.md) §3, §5).
- **Only a small part of a content security policy,** as the code says
  (`Infrastructure/WebSecurity/SecurityHeadersMiddleware.cs:8`).
- **Supply chain:** no NuGet lock file, floating base images, a signature by tag instead of digest, and five actions
  pinned by tag (the others are pinned by commit).

### 3.5 Performance and scalability: D (4.5)

**For:** the memory design, paged and throttled lists with a page size per kind, precompressed files, and one table that
all home widgets share (`Application/Home/Services/ActiveVulnerabilityTableCache.cs:5-45`). The owners measured a real
effect: about 500 MB with the old size of the SBOM pages, about 320 MB with the new one (`docs/wiki/Sizing.md:9`).

**Against:**

- **Every history lookup walks the whole Redis keyspace,** once per digest, and the history page does it one digest
  after the other (map, risk 9). The cost grows with the product of images and keys.
- **Whole datasets go to the browser;** there is no paging or filtering on the server (map, risk 16).
- **Data health still decodes most kinds** just to read their dates
  (`Application/Home/Queries/Services/HomeService.cs:119-131`). Only the SBOMs were fixed.
- **Every restart starts from nothing:** all reports are listed and all feeds downloaded again.
- **The capacity is unknown.** The installation guide calls 500 images an "educated guess"
  (`docs/install-doc.md:363`), and the size of the cluster behind the one measurement was not recorded
  (`docs/wiki/Sizing.md:9`).

### 3.6 Maintainability: C (6.0)

**For:** a clean lint, one format for the whole repository, the same folders for every feature, immutable domain types,
one service for everything the browser stores (it replaced some 60 scattered calls), and about 3,100 comment lines, many
of which give the reason and not only the fact.

**Against:**

- **The largest files grow:** `HomeService.cs` from 1515 to 1898 lines, the wiring file from 1282 to 1426.
- **70 blocks catch every exception,** 44 of them without a filter. Many are right at the edge of a loop, but the two
  worst findings in §3.2 are of this kind: an error that will not go away is caught and tried again without a limit.
- **Defaults live in three places** and differ in a dozen cases ([configuration.md](configuration.md) §3).
- **Leftovers:** two generators of random alerts, 30 JSON contexts that are never used, the Polly package, the `test1`
  page, commented-out timers (`Infrastructure/Trivy/CacheEntryBuilders/VulnerabilityReportCacheEntryBuilder.cs:36-41`),
  and unused components and pipes ([frontend.md](frontend.md) §12).
- **18 of 127 async actions cannot be cancelled,** among them the full lists of vulnerability, exposed secret, and
  cluster SBOM reports.

### 3.7 Operability: D+ (5.0)

**For:** watcher states with a reason and advice, a report of every background job, startup errors that name the wrong
setting, eight metrics of its own, the signed-in user on the log lines of a request, and one warning instead of many for
a broken report ([operations.md](operations.md)).

**Against:**

- **The probes say too little or act too hard.** Readiness means nothing, and liveness restarts the pod for a problem of
  Redis.
- **The metrics mislead** ([operations.md](operations.md) §3): one shows one report store as if it were all, another
  drops its labels after 2,000 series, and no response time can be read from the histograms.
- **Turning on OpenTelemetry the way the documents advise stops the app** (map, risk 1).
- **No metric shows a stalled queue, a red watcher, or a failed job.** Only the user interface and the logs do.

### 3.8 Deployment and delivery: D- (4.0)

**For:** the chart now has nearly every setting, with the rights and the namespace checks for the scans. The image is
built for two architectures, signed without keys, and repeatable on the npm side: it uses `npm ci`, so the npm packages
are the locked ones.

**Against:**

- **Three advertised modes fail through the chart:** the own kubeconfig, the file repository, and OpenTelemetry without
  a Prometheus port. Scan on Demand without history is a fourth (map, risks 1-4).
- **The version is wrong.** The chart is still 1.9.0 and installs the 1.9.0 image, and publishing it from this branch
  would replace the released chart (map, risk 5).
- **It was never installed,** only rendered. The static manifest is still the one of 1.9.
- **The default storage class exists only on AKS** (`values.yaml:68`).
- **No gate.** Whatever is checked out becomes the image. The .NET side of a build is not repeatable, as there is no
  NuGet lock file and the base images float.
- **An upgrade is a downtime,** with a storage migration that has no way back (§3.9).

### 3.9 Data and migrations: D+ (5.0)

**For:** the retention keeps the images that still run and a minimum of snapshots, each entry names its codec, and an
interrupted migration of the history goes on where it stopped
(`Infrastructure/History/Migrations/VulnerabilityReportsHistoryV2Migration.cs:225-241`).

**Against:**

- **No way back and no backup.** The first start of 2.0 rewrites the history and deletes the old keys
  ([upgrading.md](upgrading.md) §4). Neither the app nor the chart makes a copy first.
- **Part of the migrated history is deleted on the first day:** that of images gone for 3 to 14 days, which 1.9 still
  kept ([upgrading.md](upgrading.md) §3.1; reproduced). The user guide does not say so.
- **No lock,** and migrations with the same order run in random order
  (`Infrastructure/History/Migrations/Migrator/PersistenceMigrationRunner.cs:99-104`): fine for finding hidden
  dependencies in development, not for production.
- **No index leads from an image to its snapshots.** `vr:digests` lists only the images, so each lookup is a scan
  (§3.5).
- **A crash of the sidecar can lose changes of any age,** as long as fewer than 100 are waiting
  ([kubernetes.md](kubernetes.md) §6).
- **Neither documented set of Redis rights is enough to start the app** (inferred; [kubernetes.md](kubernetes.md) §6).

### 3.10 Frontend: C (6.0)

**For:** current Angular (signals instead of `@Input` and `@Output`, 94 of 135 components with `OnPush`), a client
generated from the contract, a start that waits for the backend, connections that repair themselves, and saved settings
with a version and migrations ([frontend.md](frontend.md)).

**Against:** no test; two defects in the shared code that every report page uses (map, risks 20 and 21); whole datasets
in memory; 16 files over 500 lines; 38 uses of `any`; and a playground page in production.

### 3.11 Documentation: C (6.0)

**For:** the wiki has 31 pages, is written for users, and marks what was not tested. The design notes in `docs/work/`
state limits and rejected options.

**Against:** the older documents were not brought along (map, risk 19). The repository's README says that sign-in,
history, and scans are out of scope (`README.md:63-66`), the history rules describe another model
(`docs/main-doc.md:103-105,142`), and the installation guide has watchers, chart versions, and Redis rights of the past.
There are no release notes for 2.0. The same facts are in two places, and the wiki is the better one.

### 3.12 Process: F+ (3.5)

- **The branch is six months old:** 420 commits and 2,072 changed files against `master`.
- **Commits are too large to review.** The largest move or reformat whole layers (932, 856, and 671 files), but one
  commit in ten touches more than 53 files.
- **The history does not explain itself.** Among 416 commits, only nine lines are not subject lines, and the median
  subject has 37 characters.
- **Agents contribute, and nothing checks the result by itself** (commit `3971e2ca`: `from the "other" agent`). Tests
  and a pipeline matter most exactly there.
- **Not visible in git:** whether somebody reviewed the changes. Please verify; it would raise this grade.

---

## 4. What moves the grade most

Ranked by effect. The lift is the weight times the points that the dimension could gain; the points are an estimate.
This is not an authorization, and each item needs its own decision.

| Rank | Change | What it lifts | Lift |
|------|--------|---------------|-----:|
| 1 | A test project and a workflow that builds, lints, and tests every push: start with the retry rules, the timeline, the retention, the migration, and a render of the chart in each mode | Testing to 5, Process, Maintainability | +0.6 |
| 2 | Repair the chart (map, risks 1-5), give it its version, and install it once on a cluster | Deployment to 6.5, Correctness, Operability | +0.3 |
| 3 | Repair three defects with a small and known cause: the list that starts over, the alert that stays, the late answer that wins (map, risks 6, 20, 21) | Correctness, Frontend | +0.2 |
| 4 | Decide what a Redis failure may stop, and bound the retry accordingly | Correctness, Operability | +0.1 |
| 5 | Safer defaults: no anonymous ingress, no open CVE proxy, no scans without sign-in, a pod that passes `restricted` | Security | +0.1 |
| 6 | Give the history an index from image to snapshots, so that a lookup needs no scan, and measure once with a known cluster size | Performance | +0.1 |
| 7 | A real readiness check, and metrics that say what their names promise | Operability | +0.1 |
| 8 | A copy of the history before the migration; correct or remove the old documents | Data, Documentation | +0.1 |

The first four would bring 2.0 from **D (4.95)** to about **C (6.1)**, all eight to about **C+ (6.5)**. A B needs tests
that have grown with the code, and an answer to the questions about one instance and many clusters (map, open questions
7, 9, and 10).
