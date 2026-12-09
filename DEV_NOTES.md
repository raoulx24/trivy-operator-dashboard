# Backend

## Windows with Visual Studio

- Install [Visual Studio 2026 version 18.5.2 or newer](https://visualstudio.microsoft.com/vs/):
    - Select the following workloads:
        - `ASP.NET and web development` workload.

## Prerequisites

- A valid kube config file should be available for Kubernetes cluster access.
- If needed, the [k8s.create.kubeconfig.for.sa.ps1](tools/k8s.create.kubeconfig.for.sa.ps1) script can be used for the
  creation of custom kube config file(s).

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

## Running unit tests

Run `npm test` or directly `ng test` to execute the unit tests via [Karma](https://karma-runner.github.io).

## Running end-to-end tests

Run `ng e2e` to execute the end-to-end tests via a platform of your choice. To use this command, you need to first add a
package that implements end-to-end testing capabilities.

## Further help

To get more help on the Angular CLI use `ng help` or go check out
the [Angular CLI README](https://github.com/angular/angular-cli/blob/master/README.md).
