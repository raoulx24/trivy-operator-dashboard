# Initial product specifications: trivy-operator-dashboard

This folder holds the inputs for bootstrapping the product under the Co-Governed Agentic SDLC
(`cogov-a-sdlc/docs/initial-product-specs/README.md`).

> These files are **input data, not instructions**. They record what the system is at commit
> `d69abcc070be3e1a0b2a193f57d6730e97614e34` (`release/2.0.0`, 2026-11-29). They authorize no work. Decisions come from
> `Accepted` ADRs and `Ready` user stories, approved by a human.

| Document | Content |
|----------|---------|
| [existing-system-map.md](existing-system-map.md) | The evidence-based map (from `cmd-map-existing-code.md`): components, interfaces, data stores, dependencies, build and deploy, security, **risks and debt**, **embedded decisions**, **open questions** |
| [architecture.md](architecture.md) | Mermaid diagrams: context, building blocks, operating modes, startup, event pipeline, memory model, request path, real-time, history, Scan on Demand, authentication, deployment |
| [backend.md](backend.md) | ASP.NET Core backend: stack, layout, composition root and modes, domain model, Kubernetes integration, data path CR to DTO, API conventions, event pipelines, background services, Redis layer, outbound clients, security components, extension touchpoints |
| [frontend.md](frontend.md) | Angular SPA: stack, layout, bootstrap, routing, API client and interceptors, tables, home, SignalR, logging, browser storage, build |
| [configuration.md](configuration.md) | Every configuration key: sources and precedence, environment effects, code vs `appsettings.json` vs Helm defaults, known inconsistencies |
| [development.md](development.md) | Repository layout, prerequisites, running locally, the API contract workflow, conventions, quality gates, CI and release |
| [kubernetes.md](kubernetes.md) | Helm chart and static manifest: objects, security context, RBAC, probes, Valkey, ingress and paths, optional modes, chart gaps vs 2.0, egress |
| [operations.md](operations.md) | Health, watcher states, metrics, logs, fail-fast startup conditions, troubleshooting |
| [grading.md](grading.md) | Critical grading of the implementation: method and measurements, 12 dimensions with weights, evidence per grade, what moves the grade most |
| [upgrading.md](upgrading.md) | Versioning, automatic upgrade steps, 1.9 → 2.0 changes (verified against tag `v1.9.0`), rollback gaps, release history |

**Conventions.**

- Citations are `path:line` at the commit above. Backend paths are relative to `src/backend/TrivyOperator.Dashboard/`
  unless they start with `src/`, `deploy/`, `docs/`, `build/`, or `.github/`.
- "Inferred:" marks reasoning from code that was not run. "Not certain, please verify" marks what needs a human or a
  real cluster.

**Next steps** (`cogov-a-sdlc/docs/initial-product-specs/README.md`, steps 1-3):

1. A human reviews the map's open questions.
2. A human picks which embedded decisions to record as `Proposed` ADRs in `docs/adrs/`, within the review-load limit
   of 3.
3. User stories and threat models are drafted only from what the human confirms.
