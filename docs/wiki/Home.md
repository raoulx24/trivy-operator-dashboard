# Trivy Operator Dashboard

**TL;DR** Trivy Operator scans your cluster and writes its findings as Kubernetes resources. They are accurate, and almost impossible to read at scale. This dashboard reads them, keeps them in memory, and answers the questions you actually have: *what is new, what is exploitable, what can I fix today, and where is it running?*

> **Screenshot placeholder:** The Home page on the demo data. (1920×1080, taken at the end.)

## Try it first

- **Just look around:** the [live demo](https://raoulx24.github.io/trivy-operator-dashboard-demo/#/) is a fully working copy of the dashboard running on made-up data. Nothing to install.
- **See it on your own data:** the [Quick Start](Quick-Start) puts the real thing on your cluster in a few minutes.

## What you get

- **An at-a-glance Home page.** About twenty small widgets, each built to answer one question ("Which running images have a newer patch?", "Which vulnerabilities are exploited in the wild?"). See [Home Page Widgets](Home-Page-Widgets).
- **Every Trivy report, browsable.** Vulnerabilities, exposed secrets, config audit, RBAC, infra assessment, compliance and SBOM, with filters, sorting, CSV export and side-by-side [comparison](Comparing-Reports).
- **Memory of the past.** [History](History) keeps snapshots of each image's vulnerabilities, so you can see what appeared, what disappeared, and when.
- **One page per image.** The [Image overview](Image-Overview) gathers everything known about a single image in one place.
- **One page per vulnerability.** The [Vulnerability overview](Vulnerability-Overview) does the same for a CVE: its packages, images and workloads, whether it is exploited, and its public record.
- **A look at the registry.** [Image Updates](Image-Updates) tells you whether the tag you run was rebuilt, and whether newer tags exist.
- **Scans on request.** [Scan On Demand](Scan-On-Demand) scans an image that is not running in the cluster, without ever running it.
- **A sign-in, if you want one.** [Authentication](Authentication) uses any OpenID Connect provider.

## How the pieces fit

```mermaid
flowchart LR
  TO["Trivy Operator<br/>scans your workloads"] -->|writes reports| K8s[("Kubernetes API")]
  K8s -->|watch| D["Dashboard<br/>(one pod, in-memory cache)"]
  D --> B["Your browser"]
  D -.->|optional| V[("Valkey / Redis<br/>history, scan results")]
  D -.->|optional| N["Registries, CVE and<br/>end-of-life sources"]
```

The dashboard never scans anything itself. Trivy Operator produces the reports; the dashboard watches them and serves them fast. The dotted parts are optional: history and scan results need Valkey or Redis, and the registry and CVE lookups need internet access (they can be switched off, see [Air-Gapped Clusters](Air-Gapped-Clusters)).

## Good to know

- **It needs Trivy Operator.** The dashboard is useless without it, and it reads what the operator already produces.
- **Read-only on your cluster.** It needs `get`, `watch` and `list` on namespaces and on the Trivy report resources, and nothing else. The one exception is Scan On Demand, which can create pods in one reserved namespace.
- **One pod.** It is designed as a single instance: cache, sessions and scan processing live in that pod. Do not scale it to two.
- **Sign-in is authentication only.** Once signed in, everybody sees everything. There are no roles yet.

## Where to go

| I want to... | Read |
|---|---|
| Try it in five minutes | [Quick Start](Quick-Start) |
| Install it properly | [Installation](Installation) |
| Understand the Home page | [Home Page Widgets](Home-Page-Widgets) |
| See what changed in my images over time | [History](History) |
| Know if my images are outdated | [Image Updates](Image-Updates) |
| Put a login in front of it | [Authentication](Authentication) |
| Know how it works inside | [Architecture](Architecture) |
| Tune a setting | [Configuration Reference](Configuration-Reference) |
| Fix something that does not work | [Troubleshooting](Troubleshooting) |

## Tested with

| | Version(s) |
|---|---|
| Kubernetes | 1.30 - 1.36 (Linux, x64) |
| Trivy Operator | 0.23 - 0.36 |

Browsers: mainly Edge; also Chrome, Firefox and Opera. It is a desktop business application: a laptop or desktop screen is the intended place (1920×1080 recommended). On a phone it works, but it was not designed for it.

## Status of this wiki

The pages describe 2.0 as built. What was **not** tested is said on the page where it matters; in short:

- **Should work, not thoroughly tested:** an install with egress denied, a mirror for an external source, an outbound proxy ([Air-Gapped Clusters](Air-Gapped-Clusters)).
- **Not tested:** ADFS, and the bash version of the Entra scripts ([Recipes](Recipes)); a restricted Valkey ACL ([Configuration Reference](Configuration-Reference)); the Serilog file sink ([Observability](Observability)); a failing watcher and the Alerts page with data were tried only at different points in time ([Watchers, Alerts and Settings](Watchers-Alerts-and-Settings)).
- **Open:** whether the History CVE-changes counter counts newly appended snapshots ([History Internals](History-Internals)).
- **Partially tested:** the Scan On Demand pod templates ([Recipes](Recipes)).
- **Screenshots:** placeholders for now; they are taken at the end.

## The project

[Source and issues](https://github.com/raoulx24/trivy-operator-dashboard) · [Release notes](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/RELEASE_NOTES.md) · [Contributing](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/CONTRIBUTING.md) · [Security policy](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/SECURITY.md) · Helm chart: `oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard`
