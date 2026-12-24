# Implementation grading

- **Commit:** d69abcc070be3e1a0b2a193f57d6730e97614e34 (branch `release/2.0.0`)
- **Date:** 2026-11-29
- **Reviewer stance:** asked to be as critical as possible. Every grade below cites evidence from this folder or the
  code; nothing is graded on taste alone.
- **Status:** assessment, not a decision. It authorizes no work. Its findings need a human's review like any other
  draft.

---

## 0. Method and limits

**Basis:** the deep read recorded in [existing-system-map.md](existing-system-map.md) and the companion documents,
plus these measurements taken on 2026-11-29:

| Check | Result |
|-------|--------|
| `dotnet build src/backend/TrivyOperator.Dashboard.sln -c Release` | **0 warnings, 0 errors** |
| `npx eslint .` (frontend) | **clean**, exit 0, no `eslint-disable` |
| `npm run lint` (ESLint && Prettier check) | **fails**: "Code style issues found in 212 files" |
| Tests | **0** test files (no `*.spec.ts`, no .NET test project) |
| `catch (Exception` in the backend | 62 |
| `async void` in the backend | 2, both in unregistered demo alert generators (`Application/Alerts/Internals/*BucketTimedHostedService.cs`) |
| Blocking calls (`.Result` / `.Wait()`) | 8 hits, essentially all on already-completed batch tasks (benign) |
| `TODO` (backend / frontend) | 10 / 3 |
| Commented-out code lines (backend, rough pattern) | 23 |
| Null-forgiving `!` uses (rough) | 55 |
| Backend files over 500 lines | 7; the largest is `HomeService.cs` at 1515 |
| Frontend `any` uses | 36 |
| Frontend subscriptions | 37 `.subscribe(`, 64 `DestroyRef`, 68 `resource(`/`rxResource` |
| History since v1.9.0 | 343 commits over about 5 months on one release branch; median 12 files per commit, p90 48, max 856 |

**Limits.** Nothing was run against a cluster, Redis, or an identity provider. There was no load test and no
profiling. Bugs marked "inferred" in the map are reasoned from code and still need verification; if any turn out
wrong, the correctness grade rises. Large parts of the Home query logic and of the frontend widgets were sampled, not
read (see the map's "Not read" list).

**Scale.** A ≥ 8.5, B 7.0-8.4, C 5.5-6.9, D 4.0-5.4, F < 4.0. Within a band, the lower, middle, and upper third get -,
no sign, and + (for example D- 4.0-4.4, D 4.5-4.9, D+ 5.0-5.4; F+ 3.0-3.9).

---

## 1. Verdict

| Lens | Grade | Score |
|------|-------|-------|
| **Engineering design** (ideas, structure, failure semantics) | **B-** | 7.0 |
| **Release readiness of 2.0** (weighted, below) | **D** | 4.6 |

The design is better than most projects of this size. The composition root with explicit modes and null objects, the
watch-session failure semantics, the memory-conscious slim/detail storage, the BFF-style OIDC with server-side
sessions, and the scan pod isolation all show deliberate, careful thinking. Most of it is explained in comments that
say *why*.

The implementation is not verified at all, though. Ninety-three thousand lines carry no tests. The flagship 2.0
feature, vulnerability history, has at least three likely data-correctness bugs and one liveness hazard that can stall
the main pipeline. The deployment artifacts silently contradict the code. The shipped defaults are unsafe: everything
anonymous, a private Redis IP, a pod-creating endpoint open to anyone. The quality of the thinking is not matched by
any mechanism that would catch regressions, so every refactor of this subtle code is a gamble.

**The strongest case against this grade:**

- This is a small open-source project (two authors in the 1.9→2.0 history), and the branch is unreleased work in
  progress, so grading "release readiness" penalizes WIP.
- The owner documents many of these limits openly (`docs/work/oidc-authentication.md:466-479`,
  `docs/work/feature-multi-context-notes.md`).
- Single-instance is a conscious, documented trade-off, not an oversight.

All three points are fair. I keep the grade because:

- A release branch is exactly where readiness should be judged.
- Documenting a missing test suite does not reduce its risk.
- The correctness and deployment issues are not documented anywhere.

---

## 2. Scorecard

| # | Dimension | Weight | Grade | Score | One line |
|---|-----------|-------:|-------|------:|----------|
| 1 | Architecture and design | 14 | B- | 7.0 | Strong composition and pipeline design; layering unenforced; stringly typed mega-wiring; modes make multi-context second-class |
| 2 | Correctness and reliability | 15 | D- | 4.0 | Careful watch semantics, undermined by history bugs, dropped events, a stub readiness check, and a spec drift |
| 3 | Testing and verification | 12 | F | 1.0 | Zero tests; no CI gate; even the lint script fails |
| 4 | Security | 12 | C- | 5.5 | Excellent auth mechanics when on, but off by default; no authorization; open pod creation; trust-all proxies |
| 5 | Performance and scalability | 8 | D | 4.5 | Memory-aware storage, but `SCAN` per event, full decodes, full datasets to the browser, single instance |
| 6 | Maintainability and code quality | 10 | C- | 5.5 | Clean build and ESLint, readable intent; 1.5k-line files, dead code, defaults that diverge, Prettier drift |
| 7 | Operability and observability | 7 | D+ | 5.0 | Watcher states, job registry, and fail-fast startup are good; readiness stub, a broken history metric, no queue or job alerting |
| 8 | Deployment and delivery | 8 | F+ | 3.5 | The chart contradicts the code; manual-only CI; no lock files; a destructive migration without backup |
| 9 | Data management and migrations | 5 | D | 4.5 | Codec per entry and optimistic transactions are good; one-way migration, retention that deletes active images, `SCAN` lookups |
| 10 | Frontend | 4 | C+ | 6.5 | Modern Angular, resilient bootstrap and hubs; no tests, full-dataset pages, large components |
| 11 | Documentation | 3 | D+ | 5.0 | Rich user docs and excellent design notes; a contradictory README, a stale history spec, outdated install docs |
| 12 | Process and governance | 2 | F+ | 3.5 | A 5-month release branch, large unreviewable commits, terse messages, AI-agent work without gates |
| | **Weighted total** | **100** | **D** | **4.6** | |

---

## 3. Dimension details

### 3.1 Architecture and design: B- (7.0)

**Earns credit:**

- **Composition by mode with null objects.** No null checks leak into consumers, and the decisions are logged at
  startup (`Composition/*/*CompositionResolver.cs`; `Composition/History/HistoryServiceRegistrationExtensions.cs:49-65`).
- **Explicit watch semantics.** Data is flushed only on 410 or stop, a failed page is retried in place, and timeouts
  are jittered (`KubernetesWatchSession.cs:17-21,235-272`).
- **A memory design that fits the stated constraint:**
  - slim reports with shared detail stores;
  - Brotli+MemoryPack entries;
  - paged lists with a throttle.
  
  Evidence: `TrivyReportServiceRegistrationExtensions.cs:119,193-251`; `docs/work/feature-multi-context-notes.md:61`.
- **Image-centric domain with immutable records and merge rules** (`Domain/Trivy/Entities/VulnerabilityReport.cs:37-59`).
- **Backpressure by a bounded channel** rather than unbounded buffering (`BackgroundQueue.cs:17-22`). The 1.9 queue
  capacity of 5000 dropped to 100.

**Loses credit:**

- **Layers are folders in one assembly.** "Domain must not depend on Infrastructure" is a convention nothing enforces,
  for a codebase that names itself DDD (`Domain/DDD.md` is just a link).
- **Stringly typed wiring.** `switch (typeof(TReport).Name)` and `case nameof(...)` across a 1282-line registration
  file (`TrivyReportServiceRegistrationExtensions.cs:681-1260`). Adding a report kind means editing about eight
  `switch` statements; the compiler catches none of a forgotten case.
- **Ambient context.** Stores take their context from an ambient resolver, not from the event
  (`InMemoryEntityCache.cs:28`). That design choice is now the main blocker for multi-context, as the owner notes
  (`docs/work/feature-multi-context-notes.md:47-57`).
- **Mutually exclusive modes.** Multi-context and file-repository modes lose Home, History, Scan on Demand, and
  watcher state. Three code paths per report kind exist mainly to support a degraded product.
- **Implicit ordering contract.** `DetailsCollector` must run before the store updater, but the dispatcher runs
  processors concurrently. It works only because the in-memory processors happen to complete synchronously
  (`DetailsCollector.cs:12`; `EventDispatcher.cs:59-62`).
- **Single instance is load-bearing everywhere:** sessions, the scan runner, the migrator, and every store. No
  seam was left to relax it later.

### 3.2 Correctness and reliability: D- (4.0)

**Earns credit:**

- lock-free compare-and-swap updates (`InMemoryTrivyReportCache.cs`, `InMemoryDetailRepository.cs`);
- optimistic Redis transactions on the delicate writes (`DistributedCacheVulnerabilityReportsHistoryStore.cs:221-259`);
- fail-closed authentication configuration (`AuthenticationServiceRegistrationExtensions.cs:91-115`);
- a guarded state machine for scans (`Domain/ScanOnDemand/Entities/OnDemandScan.cs`).

**Loses credit**, mostly in the feature that 2.0 is built around:

1. **A retry loop with no limit or delay.** It catches everything, including cancellation, and it sits on the critical
   path of the VulnerabilityReport pipeline (`VulnerabilityReportsHistoryRefresher.cs:104,292-303`). One persistent
   failure can freeze vulnerability data for the whole cluster. This is the single worst finding.
2. **The history metric's main case is never published** (`VulnerabilityReportsHistoryRefresher.cs:305-308`). The
   release notes advertise it for alerting (`RELEASE_NOTES.md:9`), so alerts built on it would not fire for new
   snapshots.
3. **Unchanged rescans never refresh `lastSeenAt`, and retention then deletes the history of still-running images**
   (`VulnerabilityReportsHistoryRefresher.cs:122-125`; `VulnerabilityReportsHistoryRetentionService.cs:43-50`). The
   history feature would destroy data for the most stable images.
4. **The history identity ignores installed version and target, contradicting the documented compound key**
   (`VulnerabilityHashExtensions.cs:11-52` vs `docs/main-doc.md:89-91`).
5. **Phantom occurrences** can remain when a CR's digest changes (`InMemoryTrivyReportCache.cs:20-75`).
6. **Processor exceptions drop the event** for that processor, with no retry or dead letter (`EventDispatcher.cs:57-85`).
   A store can silently diverge from the cluster until the next 410 or restart.
7. **The readiness check always says ready** (`WatchersReadinessHealthCheck.cs:11`).
8. **Smaller items:**
   - the dispatcher's "already started" check ignores faulted tasks (`EventDispatcher.cs:14`);
   - concurrent scan submits can both pass the queue check (`OnDemandScanService.cs:40`);
   - the deny-by-default for `EnabledTrivyReports` in the composition contradicts the allow-by-default in the options
     class ([configuration.md](configuration.md) §3).

Items 1-5 are inferred and unverified. Two of them (2 and 3) contradict the project's own written spec, which makes
them more likely to be real defects than intended behaviour.

### 3.3 Testing and verification: F (1.0)

- **No tests at all.** That is 0 test files for about 45k backend and 47k frontend lines. Karma is configured but
  has nothing to run (`src/frontend/package.json:10`).
- **The code most in need of tests** is exactly the code here:
  - the timeline placement with neighbour recomputation;
  - retention rules;
  - compare-and-swap merge loops;
  - watch failure classification and resume;
  - the destructive migration;
  - session expiry;
  - the scan lifecycle.
- **No CI job builds, lints, or tests** (`.github/workflows/docker-publish.yml` runs only on manual dispatch and only
  builds the image).
- **Lint fails.** `npm run lint` fails today on 212 files, which shows the existing lint script is not part of
  anyone's loop.
- **Governance mismatch.** The project's own rules require a regression test for every bug fix and passing
  tests/lint/build before a PR (`.claude/CLAUDE.md`). None of that is possible as the repository stands.
- **Only credit:** the Release build is warning-free and ESLint is clean, so static hygiene is actively kept.

### 3.4 Security: C- (5.5)

**Earns credit, and the mechanics are strong:**

- code + PKCE, `form_post` in production, no tokens kept;
- `__Host-` HttpOnly cookies, server-side tickets with idle and absolute timeouts and audit lines;
- `IsLocalUrl` on return URLs;
- a same-origin middleware that covers WebSocket upgrades, with a precisely scoped OIDC callback exemption;
- security headers;
- the scan pod's never-ending init container, no service-account token, and a deadline;
- no secrets in the repo.

Evidence: [backend.md](backend.md) §12; `Infrastructure/WebSecurity/SameOriginRequestMiddleware.cs:1-15`.

**Loses credit, and the posture is weak:**

- **Anonymous by default, including a pod-creating endpoint** that pulls any image from any registry (an empty allow
  list), plus rebuild, recreate, and reprocess endpoints. Calls without an Origin header skip the same-origin check,
  so any in-cluster client can use them (`appsettings.json:20,120`; `SameOriginRequestMiddleware.cs:12-14`).
- **No authorization model**, even with authentication on (`docs/work/oidc-authentication.md:468`).
- **`X-Kubernetes-Context`** lets any caller pick any kubeconfig context (`HttpHeaderKubernetesContextResolver.cs:11`).
- **Insecure-by-default settings:**
  - forwarded headers are trusted from anyone;
  - `AllowAnyCve=true` turns the service into an open proxy to CVE.org or NVD;
  - metrics are unauthenticated;
  - there is no full CSP.
- **Supply chain:** actions are pinned by tag; images use floating tags; NuGet restores have no lock; cosign signs by
  tag; there is no NetworkPolicy and no SBOM of the dashboard itself. That is ironic for a security tool.
- **Docs vs default:** the README tells users to put an external auth proxy in front (`README.md:76-79`). That is
  sound advice, but it does not excuse a default that ships Scan on Demand-capable, unauthenticated endpoints. Scan on
  Demand itself is off by default, which limits the damage.

### 3.5 Performance and scalability: D (4.5)

**Earns credit:** the memory design (§3.1), summaries-first filtering (`TrivyQuerySupport.cs:11-90`), paged and
throttled initial lists, and the 30-second shared home table (`ActiveVulnerabilityTableCache.cs`).

**Loses credit:**

- **`SCAN MATCH` over the whole Redis keyspace on every VulnerabilityReport event**
  (`DistributedCacheVulnerabilityReportsHistoryStore.cs:285-298`). The cost grows with history size, and the
  unbounded retry can multiply it.
- **Data health decodes and hydrates every report** to read timestamps (`HomeService.cs:74-80`).
- **Full datasets go to the browser** for every table; there is no server-side paging or filtering.
- **Every restart re-lists all CRs and re-downloads every feed.** There is no warm state, and `Recreate` means
  downtime.
- **Unknown capacity.** The stated capacity is "an educated guess … 500 is a safe number" (`docs/install-doc.md:206`).
  There are no benchmarks, load tests, or memory budgets in the repo, although `CONTRIBUTING.md:47-49` asks
  contributors for benchmarks.
- **No queue-depth or pipeline-lag metric** (grep found none), so backpressure is invisible until data goes stale.

### 3.6 Maintainability and code quality: C- (5.5)

**Earns credit:**

- 0 compiler warnings, clean ESLint, strict TypeScript;
- consistent per-feature folder conventions;
- immutable domain records with value objects;
- comments that explain *why*.

**Loses credit:**

- **Oversized files:** `HomeService.cs` (1515 lines), `TrivyReportServiceRegistrationExtensions.cs` (1282),
  `HomeSearchService.cs` (885), `VulnerabilityReportsHistoryV2Migration.cs` (861), `layered-graph.component.ts` (931).
- **62 `catch (Exception)` blocks.** Many are appropriate at loop boundaries, but together with item 1 of §3.2 they
  show a habit of catch-log-continue in which failures disappear.
- **Dead or leftover code:**
  - unregistered demo alert generators with `async void`;
  - a shipped `test1` playground route (`app.routes.ts:39-43`);
  - commented-out `PerfTimers` (`VulnerabilityReportCacheEntryBuilder.cs:37-65`);
  - about 23 commented-out code lines;
  - a stale TODO (`HistoryServiceRegistrationExtensions.cs:77-82`);
  - a stale `mini-doc.md`;
  - an unused Polly package.
- **Diverging defaults.** Defaults are defined twice (options classes and `appsettings.json`) and differ in at least
  six places ([configuration.md](configuration.md) §3). Removing `appsettings.json` would silently change behaviour.
- **Prettier drift** on 212 frontend files, and 36 `any`.
- **Inconsistent cancellation:** about 94 of 120 async actions take a `CancellationToken`, and some list endpoints
  drop it.

### 3.7 Operability and observability: D+ (5.0)

**Earns credit:**

- watcher states with reasons, a Red threshold, and recreation;
- the job status registry visible in the UI;
- composition decisions logged;
- precise fail-fast startup messages;
- Prometheus and OTLP;
- the authenticated user on log lines;
- noise control for malformed objects.

Evidence: [operations.md](operations.md).

**Loses credit:**

- **Probes:** the readiness probe is a stub, and the liveness rule may flap on quiet clusters (not verified).
- **History metric:** broken for new snapshots. Its removal label is `dropped`, while the docs say "removed", and the
  documented alert uses `> 0` on a counter (`docs/tips-and-tricks.md:98-118`).
- **Job failures** are shown but never alerted; 7 `jobs.Failed` call sites go to the UI only.
- **No queue-depth metric.**
- **Log storms:** the history retry logs one error per spin.
- **Metrics port:** the Helm defaults expose no metrics port even though the app listens on one
  ([configuration.md](configuration.md) §2).

### 3.8 Deployment and delivery: F+ (3.5)

- **The chart disagrees with the code:**
  - the 2.0 key rename silently ignores every report switch (`values.yaml:12-23` vs
    `TrivyDashboardConfigurationReader.cs:67`);
  - the chart is still versioned 1.9.0 with image tag 1.9.0;
  - it has no Scan on Demand support;
  - its default storage class exists only on AKS (`values.yaml:63`);
  - the static manifest has no authentication.

  See [kubernetes.md](kubernetes.md) §10.
- **CI** is manual-only with no quality gates. Release images are built from whatever is checked out.
- **Reproducibility:** no NuGet lock file, `npm install` instead of `npm ci`, and floating base images. Two builds of
  the same commit can differ.
  - **Edit (2026-12-25):** partly resolved, the image build now uses `npm ci`, so the npm packages are the locked ones.
    There is still no NuGet lock file, and the base images still float. The grade was not revised.
- **Upgrade safety:** a one-way, destructive storage migration runs automatically on first start, with no backup step
  and no down path ([upgrading.md](upgrading.md) §3.4). With `Recreate`, an upgrade means downtime plus a restart
  storm of re-lists.
- **Credit:** multi-arch images, cosign keyless signing, a chiseled non-root image with a read-only root filesystem,
  and a hardened sidecar.

### 3.9 Data management and migrations: D (4.5)

**Earns credit:**

- the codec name is stored per entry, with an upgrade path;
- a migration history with status;
- phases designed to be crash-tolerant ("checked BEFORE doing any writes", `VulnerabilityReportsHistoryV2Migration.cs:269-271`);
- TTLs on scan data.

**Loses credit:**

- destructive with no backup;
- no lock, which assumes a single instance;
- equal-`Order` migrations run in deliberately random order (`PersistenceMigrationRunner.cs:123`): clever at
  exposing order coupling, but non-deterministic in production;
- a hand-rolled key schema with `SCAN`-based lookups instead of the `vr:digests` index that already exists;
- retention semantics that can delete live data (§3.2, item 3);
- the redesign from per-namespace to per-digest history left the user documentation behind (`docs/main-doc.md:105,142`).

### 3.10 Frontend: C+ (6.5)

**Earns credit:**

- current Angular idioms (signals, `resource`/`rxResource`, `DestroyRef`), with few manual subscriptions;
- a resilient bootstrap that retries until the backend answers, with a boot screen;
- `ResilientHubConnection` with replay-on-reconnect and a 401 stop;
- client-log storm protection;
- a generated, path-relative API client;
- a sign-in loop guard.

Evidence: [frontend.md](frontend.md).

**Loses credit:**

- no tests;
- 212 files failing the project's own Prettier check;
- full-dataset pages;
- several 600-900-line components;
- 36 `any`;
- about 60 scattered `localStorage` call sites;
- a playground in production;
- a known PrimeNG filter bug carried in the README.

### 3.11 Documentation: D+ (5.0)

**Earns credit:**

- detailed user docs (`docs/main-doc.md`, `install-doc.md`, `tips-and-tricks.md`);
- unusually good design and handover notes (`docs/work/*`, especially the multi-context and OIDC notes, which state
  limits and rejected options);
- why-comments throughout the code.

**Loses credit:**

- the README states a scope the code no longer has (`README.md:63-66`);
- the history "Business Rules Specification" no longer matches the implementation (map, risks 2-6);
- `install-doc.md` describes the 1.8 watcher model and chart version;
- `tips-and-tricks.md` still says Scan on Demand doesn't exist;
- `scan-on-demand.md` gives the wrong Redis fallback;
- no 2.0 release notes;
- no ADRs or architecture documentation existed before this folder.

### 3.12 Process and governance: F+ (3.5)

- **Branch lifetime:** `release/2.0.0` has diverged for about 5 months with 343 commits and 1755 changed files
  versus `master` (`git diff --stat master...HEAD`). Integration risk accumulates outside the main line.
- **Commit size:** whole features land as single commits of 50-60 files and 2-3k lines ("oidc authn",
  "backend - scan on demand"), and the largest commit touches 856 files. That is too large to review meaningfully.
- **Commit messages** are terse and sequential ("front - menu tweaks (3)", "sbom brushoffs"), so the history cannot
  explain itself.
- **AI-agent work without gates.** Agents contributed ("oidc fixes (batch 2) - from the 'other' agent"), but no
  test or CI gate exists to check their output, which is the scenario where gates matter most.
- **Not visible in git:** whether PR reviews happened. Please verify; this would raise the grade if they did.

---

## 4. What moves the grade most

Ranked by grade points per unit of effort. This is an assessment aid, not an authorization; each item needs its own
tier and gate under `.claude/CLAUDE.md`.

| Rank | Change | Dimensions lifted | Rough lift |
|------|--------|-------------------|------------|
| 1 | Bound the history retry (backoff, cap, honour cancellation) and add a regression test | Correctness, Reliability, Ops | +0.4 overall |
| 2 | A minimal test project for the timeline, retention, merge/CAS, and failure classification, plus a CI job running build + lint + tests on push and PR | Testing (F→D), Process, Maintainability | +0.8 overall |
| 3 | Align the chart with 2.0 (report keys, version, storage class, Scan on Demand RBAC) and add a backup step before migration | Deployment, Data | +0.4 overall |
| 4 | Fix or re-specify the history semantics (`lastSeenAt` refresh, metric publication, compound key) and update `docs/main-doc.md` | Correctness, Docs | +0.3 overall |
| 5 | Safer defaults: Scan on Demand state-changing endpoints require authentication; `AllowAnyCve=false`; a warning or refusal for anonymous plus Ingress | Security | +0.3 overall |
| 6 | A real readiness check (initial lists done) and a queue-depth metric | Ops, Reliability | +0.2 overall |
| 7 | Remove dead code (demo alerts, playground route, PerfTimers, Polly) and run Prettier once | Maintainability | +0.1 overall |

Items 1-5 together would move release readiness from **D (4.6)** to about **C to C+ (6.2-6.5)**. Getting to B needs
sustained test coverage and a resolution of the single-instance and multi-context architecture questions (map, open
questions 6, 8, and 9).
