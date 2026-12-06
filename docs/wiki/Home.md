# Trivy Operator Dashboard

Trivy Operator Dashboard is a web dashboard for the security findings that [Trivy Operator](https://github.com/aquasecurity/trivy-operator) produces in a Kubernetes cluster. It reads the Trivy reports, keeps them in memory for fast browsing, and adds what the raw reports lack: an at-a-glance Home page, history of vulnerability changes, comparison, SBOM graph, image update checks and on-demand image scans.

![Overview](https://raw.githubusercontent.com/raoulx24/trivy-operator-dashboard/master/docs/imgs/combo.png)

## What it does

- **All Trivy reports**: vulnerabilities, exposed secrets, config audit, RBAC assessment, infra assessment, compliance and SBOM, namespaced and cluster-wide.
- **Three ways to look at them**: the Home overview, Browse (master-detail) and Detailed (one big table with CSV export).
- **History** of vulnerability reports: how CVEs appear, disappear and change severity over time.
- **Compare** two reports side by side.
- **Image overview**: everything the dashboard knows about one image in one place.
- **Image updates**: is the tag you run still the image you scanned, and are there newer tags?
- **Scan on demand**: scan an image that is not running in the cluster.
- **Sign-in** with an OpenID Connect provider (Entra ID, ADFS, Keycloak, others).
- **Exports**: CSV, and SBOM as CycloneDX (JSON, XML) or SPDX (JSON).

## Where to go

| I want to... | Read |
|---|---|
| Install it | [Installation](Installation) |
| Tune a setting | [Configuration](Configuration) |
| Put a login in front of it | [Authentication OIDC](Authentication-OIDC) |
| Scan an image that is not running | [Scan On Demand](Scan-On-Demand) |
| Know if my images are outdated | [Image Updates](Image-Updates) |
| See everything about one image | [Image Overview](Image-Overview) |
| Understand the Home page | [Home Page Widgets](Home-Page-Widgets) |
| Fix something that does not work | [Troubleshooting](Troubleshooting) |

## How it works, in short

The dashboard runs as one pod in the cluster. It watches the Trivy Operator custom resources (`aquasecurity.github.io`) through the Kubernetes API, keeps them in an in-memory cache and serves them to the browser. Optional features add more:

- **History, scan on demand** need Redis or Valkey (the chart can deploy a Valkey sidecar).
- **CVE enrichment, CVE details, end-of-life, update checks and the version check** call public internet services, and can be switched off for air-gapped clusters (see [Configuration](Configuration#outbound-calls)).

It is a **single-instance** application: keep `replicaCount: 1`.

## Compatibility

As stated in the project README (these are the versions it was tested with):

| App | Version(s) |
|---|---|
| Kubernetes | 1.30 - 1.32; Linux; x64 |
| Trivy Operator | 0.23 - 0.27 |

Browsers: mainly tested with Edge; also Chrome, Firefox and Opera. The dashboard is a desktop business application: use a laptop or desktop screen (1920x1080 recommended). On a phone it is usable, but not optimised.

## Project links

- [Source code and issues](https://github.com/raoulx24/trivy-operator-dashboard)
- [Release notes](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/RELEASE_NOTES.md)
- [Contributing](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/CONTRIBUTING.md)
- [Security policy](https://github.com/raoulx24/trivy-operator-dashboard/blob/master/SECURITY.md)
- Helm chart: `oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard`
