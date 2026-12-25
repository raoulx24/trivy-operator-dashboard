# Initial product specifications: trivy-operator-dashboard

What the system is at commit `120d563c4a665082326e8d7bb5859dc301213b77` (`release/2.0.0`, 2026-12-25), read from the
code. These files describe; they authorize no work.

This version replaces the one of 2026-11-29 (commit `d69abcc0`). It was written as an independent review: every claim
of the old text was checked against the code again, and corrected where it failed. What changed since then is listed in
[existing-system-map.md](existing-system-map.md), under "Status of the previous map's risks".

| Document | Content |
|----------|---------|
| [existing-system-map.md](existing-system-map.md) | The evidence-based map: components, interfaces, data stores, dependencies, build and deploy, security, **risks and debt**, **embedded decisions**, **open questions** |
| [architecture.md](architecture.md) | Mermaid diagrams: context, building blocks, operating modes, startup, event pipeline, memory model, request path, real-time, history, Scan on Demand, image updates, authentication, deployment |
| [backend.md](backend.md) | ASP.NET Core backend: stack, projects, composition root and modes, domain model, Kubernetes integration, data path from CR to DTO, API conventions, event pipelines, background services, Redis layer, outbound clients, security components, extension touchpoints |
| [frontend.md](frontend.md) | Angular SPA: stack, layout, bootstrap, routing, API client and interceptors, tables, home, SignalR, logging, browser storage, build |
| [configuration.md](configuration.md) | Every configuration key: sources and precedence, environment effects, `appsettings.json` against the Helm defaults, known inconsistencies |
| [development.md](development.md) | Repository layout, prerequisites, running locally, the API contract workflow, conventions, quality gates, CI and release |
| [kubernetes.md](kubernetes.md) | Helm chart and static manifest: objects, security context, RBAC, probes, Valkey, ingress and paths, optional modes, defects, egress |
| [operations.md](operations.md) | Health, watcher states, metrics, logs, fail-fast startup conditions, troubleshooting |
| [grading.md](grading.md) | Critical grading of the implementation: method and measurements, 12 dimensions with weights, evidence per grade, what moves the grade most |
| [upgrading.md](upgrading.md) | Versioning, automatic upgrade steps, 1.9 → 2.0 changes (checked against tag `v1.9.0`), rollback gaps, release history |

## Conventions

- A citation is `path:line` at the commit above. Paths are shortened:

  | In the text | In the repository |
  |-------------|-------------------|
  | `Domain/…`, `Application/…`, `Infrastructure/…`, `Api/…`, `Composition/…` | `src/backend/TrivyOperator.Dashboard.<Project>/…` |
  | `core/…`, `features/…`, `shared/…` | `src/frontend/src/app/…` |
  | `templates/…`, `values.yaml`, `Chart.yaml` | `deploy/helm/trivy-operator-dashboard/…` |
  | `docker-publish.yml`, `helm-publish.yml` | `.github/workflows/…` |
  | a file name alone, or "lines 10-20" | the file last named in full, or the only file of that name |
- "Inferred" marks reasoning from code that was not run. "Rendered" marks what was checked with `helm template`, and
  "Reproduced" what was seen in a small test program outside the repository. "Not certain, please verify" marks what
  needs a human or a real cluster.
- Nothing of the product was built or started for this review: not the backend, the app, a cluster, Redis, or an
  identity provider.
