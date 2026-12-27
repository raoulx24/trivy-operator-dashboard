# Development

- **Commit:** 120d563c4a665082326e8d7bb5859dc301213b77 (branch `release/2.0.0`)
- **Date:** 2026-12-25
- **Status:** describes what exists; it authorizes no work. Evidence, risks, and open questions are in
  [existing-system-map.md](existing-system-map.md). The short paths are explained in [README.md](README.md). The
  owner's own notes, `DEV_NOTES.md`, stay the reference for the exact commands.

---

## 1. Repository layout

```text
.github/            issue and PR templates; workflows docker-publish.yml and helm-publish.yml (both started by hand)
build/              dockerfile (three stages); dockerfile.tranzit.node-build (used only by commented-out jobs)
deploy/
  helm/trivy-operator-dashboard/         chart: 2.0 templates, still versioned 1.9.0
  static/trivy-operator-dashboard.yaml   plain manifest, still the one of 1.9
docs/
  install-doc.md, main-doc.md, tips-and-tricks.md   user documentation
  wiki/                                  31 pages and a sidebar
  work/                                  design notes, open tests (to-be-tested.md, wiki-review.md)
  initial-product-specs/                 this folder
media/              video project file
src/
  backend/
    TrivyOperator.Dashboard.sln          five projects: Domain, Application, Infrastructure, Api, Composition
    Directory.Build.props                net10.0, nullable, implicit usings, version properties
    global.json                          SDK 10.0.100, rollForward latestMinor
    dotnet-tools.json                    jb cleanupcode, pinned
  frontend/                              Angular app (see frontend.md); build/ holds the API generator and demo scripts
tools/
  k8s.create.kubeconfig.for.sa.ps1       builds a kubeconfig for a service account
  wiki-screenshots/                      Playwright scripts that photograph the public demo for the wiki
```

The project split and the direction of the references are in [backend.md](backend.md) §2.

## 2. Prerequisites

| Tool | Version | Evidence |
|------|---------|----------|
| .NET SDK | 10.0.100 or any newer 10.x | `src/backend/global.json:1-7` |
| IDE (owner's setup) | Visual Studio 2026 18.5.2 or newer, with "ASP.NET and web development" | `DEV_NOTES.md:5-7` |
| Node.js | 26.15.0, through nvm on Windows; the image build uses `node:26` | `DEV_NOTES.md:76-80`; `build/dockerfile:2` |
| Kubernetes access | A kubeconfig that may list and watch `aquasecurity.github.io`; also list namespaces in multi-context mode | `DEV_NOTES.md:11-13`; `docs/install-doc.md:5-15` |
| Redis or Valkey | Needed while History (on by default) or Scan on Demand is on | `Composition/DistributedCache/DistributedCacheCompositionResolver.cs:8-11` |
| Chrome | For `npm test` only | `src/frontend/karma.conf.js:40` |
| PowerShell (optional) | For `tools/k8s.create.kubeconfig.for.sa.ps1` | the script |

The kubeconfig script reads the token secret of a service account from the current context. Its own comments say it is
for testing only, and that since Kubernetes 1.24 the secret must be created by hand
(`tools/k8s.create.kubeconfig.for.sa.ps1:4-8`).

## 3. Running locally

### Backend

```sh
cd src/backend/TrivyOperator.Dashboard.Composition
dotnet run            # http://localhost:5032, ASPNETCORE_ENVIRONMENT=Development
```

- **Launch profile:** `Composition/Properties/launchSettings.json:3-11` also sets `DOTNET_GCHeapHardLimit=0x18000000`
  (384 MB), in line with the owner's memory target (`docs/work/feature-multi-context-notes.md:61`).
- **Settings are read from the build output.** The app changes its working directory to its own folder
  (`Composition/Program.cs:15`), so an edit of `appsettings.json` takes effect after the next build.
- **Local overrides** go in `appsettings.Development.json` next to `appsettings.json`. It is ignored by git
  (`.gitignore:8`), copied to the build output, and never published
  (`Composition/TrivyOperator.Dashboard.Composition.csproj:40-44`; `TrivyDashboardConfigurationReader.cs:14-20`).
- **Redis or Valkey first.** The shipped settings turn History on and expect Redis at `localhost:6379`
  (`Composition/appsettings.json:100,108`). Without it, startup waits up to 60 seconds and stops
  (`Composition/DistributedCache/DistributedCacheStartupChecks.cs:8-97`). Start one, or set `History:Enabled=false`.
- **Development mode** adds Swagger at `/swagger`, serves the metrics on the main port, and does not bind the
  production ports ([configuration.md](configuration.md) §1).
- **Cluster:** without `Kubernetes:KubeConfigFileName`, outside a cluster, the client uses `~/.kube/config`
  (`Infrastructure/Kubernetes/ClientFactory/KubernetesClientFactory.cs:118-127`).

### Frontend

```sh
cd src/frontend
npm ci
npm start             # npm run prebuild && ng serve -> http://localhost:4200
```

The dev server forwards `/api`, `/auth`, the OIDC callbacks, `/swagger`, and both hubs to the backend
(`src/frontend/proxy.conf.js:12-26`). The browser stays on one origin, so CORS needs no configuration.

`src/frontend/.npmrc` saves exact versions and refuses packages published less than 3 days ago, a guard against freshly
compromised releases.

### Sign-in

`docs/work/oidc-authentication.md:114-174,441-447` walks through a local Keycloak. Outside Production the cookies work
over plain HTTP and OIDC answers with `response_mode=query`
(`Composition/Authentication/AuthenticationServiceRegistrationExtensions.cs:151-156,208-225`), so a sign-in that works
locally does not prove the production path (`form_post`, `__Host-` and `Secure` cookies).

### Demo build (no backend)

`npm run build:demo` writes a static site to `dist-demo/browser` that answers the API from recorded, anonymized data
(`DEV_NOTES.md:158-230`; `src/frontend/package.json:8-10`).

- **Refreshing the data** needs a running backend and a private configuration: `demo:record`, then `demo:sanitize`.
- **The raw recording** (`tmp/demo/raw`) holds the cluster's real names, and the private configuration lists them. Both
  are ignored by git and must stay out of commits. The sanitizer deletes its output if a leak pattern still matches
  (`DEV_NOTES.md:204-209`).
- **The fixtures are not in git** (`src/demo/fixtures`), so a fresh clone cannot build a working demo. The public one is
  at `https://raoulx24.github.io/trivy-operator-dashboard-demo/` (`docs/wiki/Home.md:9`).

## 4. API contract workflow

```mermaid
flowchart LR
    A["change a controller or DTO<br/>(backend)"] --> B["run the backend (Development)<br/>Swagger at :5032/swagger"]
    B --> C["npm run update-endpoints:local<br/>curl swagger.yaml -> backend-api.yaml"]
    C --> D["npm run prebuild<br/>ng-openapi-gen -> src/api (ignored by git)"]
    D --> E["use @api/services/* in the SPA"]
    C --> F["commit backend-api.yaml"]
```

Evidence: `src/frontend/package.json:14-15`; `src/frontend/build/preBuild.js:6-26`; `DEV_NOTES.md:98-104`.

- **The contract is refreshed by hand.** `backend-api.yaml` is the committed contract, and nothing checks that it
  matches the backend. At this commit it does: 132 operations on both sides, compared by script.
- **What the generator changes.** `preBuild.js` marks every property that is not nullable as required (lines 28-46) and
  makes the paths relative (lines 48-62), so the client works under an ingress path.
- **An undeclared dependency.** `preBuild.js:1` imports `@apidevtools/json-schema-ref-parser`, which `package.json` does
  not list; it is there only because `ng-openapi-gen` uses it (`src/frontend/package-lock.json:14755`). *Failure
  (inferred):* a new version of the generator can break every build.
- **Enums are numbers** in the contract. Adding a value in the middle of a C# enum changes the meaning of the values
  after it for the frontend, with no compiler error on either side.
- **JSON contexts.** By convention a new DTO is listed in the `JsonSerializerContext` of its area, and a new context is
  registered in `ConfigureJson` (`Composition/Api/ApiServiceRegistrationExtensions.cs:168-204`). Nothing fails when it
  is forgotten, because these contexts are never used ([backend.md](backend.md) §7; map, risk 18). The previous version
  of this document said the opposite.

## 5. Backend conventions (observed)

- **Composition per feature.** `Composition/<Feature>/<Feature>ServiceRegistrationExtensions.cs` holds one entry point,
  usually `Add<Feature>RelatedServices`, and a `<Feature>CompositionResolver` when the feature has modes. A disabled
  mode registers `*NullService` or `*NullStore` implementations rather than nothing (for example
  `Composition/History/HistoryServiceRegistrationExtensions.cs:43-69`).
- **The same feature folder in each project:** `Domain/History`, `Application/History`, `Infrastructure/History`, and
  `Api/History`, with `Abstractions/` for interfaces. The compiler enforces the direction between the projects, not the
  borders between features.
- **Domain style.** Immutable records and value objects (`Digest`, `Uid`, `ContextName`, `NamespaceName`, `Timestamp`,
  `CveId`), with `With*` and `MergeFrom` methods (`Domain/Trivy/Entities/VulnerabilityReport.cs:9-51`).
- **Options.** One class per section under `Application/<Feature>/Options`, with the defaults in the class. The shipped
  `appsettings.json` repeats or overrides them; [configuration.md](configuration.md) §3 lists where they differ.
- **Background work.** Hosted services register a `JobDefinition` with `IJobStatusRegistry` and report how each run
  ended (`Application/Shared/Jobs/`).
- **Comments** are lower case and explain why: about 3,100 comment lines, and only 4 XML `<summary>` blocks.
- **Formatting.** Backend: `jb cleanupcode`, pinned in `src/backend/dotnet-tools.json`, with the rules of
  `src/backend/.editorconfig` (120 columns, file-scoped namespaces, explicit types for built-in types). Frontend:
  Prettier (`.prettierrc.js`) and ESLint (`eslint.config.js`). A mass reformat is its own commit, and its hash goes into
  `.git-blame-ignore-revs` (`DEV_NOTES.md:36-70`).

Frontend conventions are in [frontend.md](frontend.md).

## 6. Quality gates (current state)

| Gate | Command | State |
|------|---------|-------|
| Backend build | `dotnet build src/backend/TrivyOperator.Dashboard.sln` | By hand; in CI only as part of the image build |
| Backend tests | — | There is no test project |
| Backend format | `dotnet jb cleanupcode …` (`DEV_NOTES.md:27`) | By hand; it rewrites files, it does not only check |
| Frontend lint | `npm run lint` (ESLint, then a Prettier check) | By hand. For this review, with the older packages installed here: ESLint clean, Prettier flagged 7 files; indicative only |
| Frontend tests | `npm test` (Karma) | The setup exists, but no spec file does. It watches files and needs Chrome (`src/frontend/karma.conf.js:39-41`), so it would not suit CI as it is |
| Frontend build | `npm run build` (runs `prebuild` first) | In CI only as part of the image build |
| Image build | `docker build -f build/dockerfile .` | CI, started by hand |
| Chart | `helm lint`, `helm template` | By hand (`docs/work/wiki-review.md:29`) |

So a pull request can be merged without anything having compiled it. The maintainer keeps a list of what was never
tested, including an installation of the 2.0 chart on a cluster (`docs/work/to-be-tested.md:5-21`).

## 7. Build and release

```mermaid
flowchart LR
    dev["git (branch)"] -->|"started by hand"| pre["pre-build<br/>GitVersion 6 -> semver, x.y, x.y.z"]
    pre --> b1["build linux/amd64<br/>(ubuntu-latest)"]
    pre --> b2["build linux/arm64<br/>(ubuntu-24.04-arm)"]
    b1 & b2 -->|"push by digest"| ghcr[("ghcr.io/raoulx24/<br/>trivy-operator-dashboard")]
    b1 & b2 --> merge["merge the manifests<br/>tags: semver; on master also latest, x.y, x.y.z"]
    merge --> sign["cosign sign (keyless, per tag)"]
    helm["helm-publish.yml (by hand)"] --> oci[("oci://ghcr.io/raoulx24/charts")]
```

Evidence: `docker-publish.yml:3-7,38-53,95-103,176-192,240-251,291-298`; `helm-publish.yml:3-30`.

- **Image.** `build/dockerfile:1-39`: `npm ci` and the Angular build, an SBOM of the shipped npm packages
  (lines 8-13), gzip and brotli copies (lines 15-21), `dotnet publish` (lines 24-30), and a chiseled runtime image. The
  SBOM (`frontend.cdx.json`) lies next to the app and is not served; it is there so that Trivy sees the npm packages
  inside the bundles. The NuGet packages are in `TrivyOperator.Dashboard.deps.json`.
- **Version.** GitVersion computes it from the git history; there is no configuration file for it. The build arguments
  become `FileVersion` and `InformationalVersion` (`build/dockerfile:26-30`;
  `src/backend/Directory.Build.props:9-10`). The SPA compares the file version with the last one it saw, to run its
  browser storage migrations (`core/services/main-app-init.service.ts:168-176`). A build without the arguments has
  version 1.0.0.0, so it runs none of them.
- **What is not pinned.** The base images float (`node:26`, `sdk:10.0`), there are no NuGet lock files
  (`src/backend/.gitignore` ends with `**/packages.lock.json`), and some actions are pinned by tag instead of commit
  (`docker-publish.yml:39,45,292`; `helm-publish.yml:12,15`).
- **The chart is a separate, manual release.** It is packaged with the version written in `Chart.yaml`, today 1.9.0.
  Running `helm-publish.yml` from this branch would push the 2.0 templates as chart 1.9.0 (map, risk 5).
- **Release notes** are written by hand in `RELEASE_NOTES.md`; there is no entry for 2.0 yet.
- **Local image build:** `docker build -f build/dockerfile --build-arg FILEVERSION=2.0.0
  --build-arg SEMVERFILEVERSION=2.0.0 .` There is no `.dockerignore`, so `node_modules`, `bin`, `obj`,
  `appsettings.Development.json`, and any demo recording in `src/frontend/tmp` are copied into the build stages. The
  final image does not contain them.

## 8. Contribution rules in force

- `CONTRIBUTING.md:27-49` asks for best practices, a small and realistic set of libraries, a reason for large
  architectural changes, and benchmarks for performance changes.
- `.github/PULL_REQUEST_TEMPLATE.md` has a review checklist (style, design, size, readability, tests).
