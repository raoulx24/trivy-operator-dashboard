# Backend

## Windows with Visual Studio

- Install [Visual Studio 2026 version 18.5.2 or newer](https://visualstudio.microsoft.com/vs/):
    - Select the following workloads:
        - `ASP.NET and web development` workload.

## Prerequisites

- A valid kube config file should be available for Kubernetes cluster access.
- If needed, the [k8s.create.kubeconfig.for.sa.ps1](tools/k8s.create.kubeconfig.for.sa.ps1) script can be used for the
  creation of custom kube config file(s).

## Running the tests

Run from `src/backend`:

```powershell
dotnet test
```

One project, or one class:

```powershell
dotnet test --project TrivyOperator.Dashboard.Domain.Tests
```

```powershell
dotnet test --project TrivyOperator.Dashboard.Domain.Tests --filter-class "*DigestTests"
```

The tests of the Redis stores and migrations need a real Redis or Valkey, given in `TOD_TESTS_REDIS`; without it they
are skipped. **They delete everything in its database**, so never give them the development one (they refuse a database
with data they did not write). A throwaway one, for example in WSL:

```bash
valkey-server --bind 127.0.0.1 --port 6390 --save "" --appendonly no
```

```powershell
$env:TOD_TESTS_REDIS = "127.0.0.1:6390"
```

On Windows arm64, keep the platform on `Any CPU`: the `x64` output does not load in the arm64 runtime.

In CI, the `Tests` workflow runs them, started by hand. The `Docker` workflow (the image build) does not run them.

## Code cleanup (JetBrains cleanupcode)

The tool is pinned in [dotnet-tools.json](src/backend/dotnet-tools.json); rules come from
[.editorconfig](src/backend/.editorconfig).

```powershell
dotnet tool restore
```

Run from `src/backend` (personal/global Rider settings are disabled so the result is reproducible):

```powershell
dotnet jb cleanupcode TrivyOperator.Dashboard.sln --include="**/*.cs" --disable-settings-layers="GlobalAll;GlobalPerProduct;SolutionPersonal;ProjectPersonal" --no-updates
```

To redo a run after changing a rule (discards uncommitted changes under `src/backend`):

```powershell
git restore -- src/backend
```

Commit the cleanup as its own commit, containing nothing else, then add its hash to
[.git-blame-ignore-revs](.git-blame-ignore-revs) so `git blame` skips it:

```powershell
dotnet build src/backend/TrivyOperator.Dashboard.sln
```

```powershell
git add -u src/backend
```

```powershell
git commit -m "style: apply jb cleanupcode to backend"
```

```powershell
Add-Content -Encoding ascii .git-blame-ignore-revs "$(git rev-parse HEAD)"
```

```powershell
git add .git-blame-ignore-revs
```

```powershell
git commit -m "chore: add .git-blame-ignore-revs"
```

Once per clone, enable it locally (GitHub reads the file automatically):

```powershell
git config blame.ignoreRevsFile .git-blame-ignore-revs
```

Notes: do not rebase/amend the cleanup commit afterwards (its hash would change), and do not squash-merge it
(the hash would disappear); use a merge or rebase merge.

# Frontend

## Windows with nvm

- Install [nvm version 1.1.12](https://github.com/coreybutler/nvm-windows/releases/tag/1.1.12):
    - Install Node.js LTS:
        - `nvm install 26.15.0`.
    - Use Node.js LTS:
        - `nvm use 26.15.0`.

## Development server

Run `npm start` or directly `ng serve` for a dev server. Navigate to `http://localhost:4200/`. The app will
automatically reload if you change any of the source files.

## Code scaffolding

### New components

Run `ng generate component component-name` to generate a new component. You can also use
`ng generate directive|pipe|service|class|guard|interface|enum|module`.

```sh
ng g component fetch-data --skip-tests --style=scss
```

### Update OpenAPI specification for new endpoints

```sh
npm run update-endpoints:local
# and, maybe, create also api files
npm run prebuild
```

### Update Angular

```sh
ng update @angular/cli @angular/core
```

### Update npm packages

```sh
npm install -g npm-check-updates
ncu
ncu -u
npm install
```

### Linter

```sh
npm run lint
npm run lint:fix
```

`lint:fix` runs ESLint (`--fix`) and then Prettier (`--write`). ESLint errors stop it before Prettier runs; use
`npm run prettier:fix` to run Prettier alone.

A mass reformat must be its own commit, containing nothing else. After building (`npm run build`), commit it and add its
hash to [.git-blame-ignore-revs](.git-blame-ignore-revs) so `git blame` skips it (see "Code cleanup" in the Backend
section for the setup):

```powershell
git add -u src/frontend
```

```powershell
git commit -m "style: apply prettier to frontend"
```

```powershell
Add-Content -Encoding ascii .git-blame-ignore-revs "$(git rev-parse HEAD)"
```

To redo a run after changing a rule (discards uncommitted changes under `src/frontend`):

```powershell
git restore -- src/frontend
```

## Build

Run `npm run build` or directly `ng build` to build the project. The build artifacts will be stored in the `dist/`
directory.

## Demo build (static, no backend)

A build of the frontend that needs no backend: it answers the API from recorded, anonymized data
(`src/frontend/src/demo`) and goes on any static host (a CDN, a bucket). Nothing of it is in the normal build. Hash
routing and `<base href="./">` let it run from a subfolder.

All commands run from `src/frontend`.

### Rebuild (code changed, same data)

```powershell
npm run build:demo
```

The output is in `dist-demo/browser`.

### Try it locally

It has to be served over HTTP. Opened from disk (`file://`), the browser blocks the scripts (ES modules) and the data
files.

```powershell
npx serve dist-demo/browser
```

### Refresh the data

Needs the backend running (`http://localhost:5032/`, or set `DEMO_BACKEND_URL`) and the private config (below).

```powershell
npm run demo:record
```

```powershell
npm run demo:sanitize
```

```powershell
npm run build:demo
```

- `demo:record` saves the backend's answers, as they are, to `tmp/demo/raw` (git-ignored: it holds the cluster's real
  names). It takes about 5 minutes, plus the public records: the home page searches and details are recorded whole,
  and every vulnerability id the demo shows gets its overview and its public record (CVE details or advisory details).
  The backend asks CVE.org / NVD and OSV.dev for those, so they must be on and reachable; the NVD provider without a
  key is slow (its rate limit), CVE.org is the one to record with. An id the backend fails on is left out (listed).
- `demo:sanitize` turns them into `src/demo/fixtures` (git-ignored, about 25 MB):
    - it drops the left-out namespaces and apps and trims the old reports;
    - it renames, maps the private registry to the public ones and redacts the secrets (not in the public records:
      they are public text, kept as recorded; one that matches a leak pattern is left out and listed);
    - last, it checks for leftovers. If any leak pattern still matches, it deletes the fixtures and fails, printing the
      matches.
- Dates are moved in the browser, at load time, as if the recording had just ended: date-times by the exact time since
  then, dates (the daily charts) by the days. So the data stays current without a new recording. Public facts keep their
  dates: CVE publish dates, OS end of life, GitHub releases, the public records (CVE details, advisory details).

### The private config

The names that identify the recorded cluster are not in the repository. They are in `tmp/demo/private-config.json`
(git-ignored; `DEMO_PRIVATE_CONFIG` sets another path). The fields are described in
[demo-config.mjs](src/frontend/build/demo/demo-config.mjs) (`loadPrivateConfig`):

- `registryMappingsFile`, `privateRegistry`, `extraRegistryHosts`: from the private registry to the public ones
- `droppedNamespaces`, `droppedNameParts`: what is left out by its name
- `renames`: what is renamed
- `leakPatterns`: what must not be left

Keep a copy somewhere safe: `tmp` is easy to clean. The rules that do not identify anything are in `demo-config.mjs`
itself:

- the namespaces the demo keeps (every other one is left out), and the apps left out by name
- the namespaces that keep only some of their apps (none at the moment)
- the limits: old reports per workload, SBOM digests per repository, history snapshots per image

## Running unit tests

Run `npm test` to execute the unit tests with [Vitest](https://vitest.dev) (it generates the API client first). In a terminal it
stays on and runs the tests again on each change; for a single run:

```sh
npm test -- --no-watch
```

- a spec sits next to its file (`x.ts`, `x.spec.ts`) and imports `describe`, `it`, `expect` and `vi` from `vitest`
- no browser is used: the DOM is simulated by jsdom, which has no layout. What it lacks is stubbed in `src/testing/setup.ts`
- `src/testing` also has what the specs share: `InMemoryPersistenceService`, `RecordingLogSink` and
  `FakeHubConnectionFactory`
- `it.fails` marks a known bug (section 8 of `docs/work/frontend-tests-plan.md`); once it is fixed, remove `.fails`
- in CI, the `Tests` workflow runs them, started by hand; the `Docker` workflow (the image build) does not

## Running end-to-end tests

Run `ng e2e` to execute the end-to-end tests via a platform of your choice. To use this command, you need to first add a
package that implements end-to-end testing capabilities.

## Further help

To get more help on the Angular CLI use `ng help` or go check out
the [Angular CLI README](https://github.com/angular/angular-cli/blob/master/README.md).
