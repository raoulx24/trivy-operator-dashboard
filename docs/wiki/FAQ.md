# FAQ

> **TL;DR** Short answers, each with a link to the page that has the whole story. If your question is "it does not work", go to [Troubleshooting](Troubleshooting).

## The basics

**What is it, in one sentence?**
A read-only window on Trivy Operator's reports: it reads them from the cluster, keeps them in memory, and answers the questions you actually have. [Home](Home).

**Does it replace Trivy Operator?**
No. Trivy Operator scans and writes the reports; the dashboard reads them. It does not scan on its own, except the images you ask for in [Scan On Demand](Scan-On-Demand), and even then Trivy Operator does the scanning.

**Is it free?**
Yes, it is MIT licensed.

**Can I try it without installing anything?**
Yes: the [live demo](https://raoulx24.github.io/trivy-operator-dashboard-demo/#/) runs on made-up data. To see your own data, use the [Quick Start](Quick-Start).

**What do I need?**
A cluster with Trivy Operator already producing reports, Helm 3.8 or later (the chart is OCI), and a storage class for the history volume. [Installation](Installation).

**Which browser?**
Mainly Edge; also Chrome, Firefox and Opera. It is a desktop application designed for a Full HD screen (1920×1080). A phone works on a best-effort basis only. [Home](Home).

## What it can and cannot do

**Does it change anything in my cluster?**
It only **reads** the reports and the namespace names. The one thing it creates is the short-lived scan pods of Scan On Demand, in its own namespace, and only if you turn that on. [Security Model](Security-Model#what-it-can-touch-in-the-cluster).

**Can I see only my team's namespaces?**
You can limit what the dashboard reads (`kubernetes.namespaceList`, `excludedNamespaceList`), but **not per user**: sign-in is authentication only, every signed-in user sees everything. Run one dashboard per team if you need separation. [Authentication](Authentication).

**Can it watch several clusters?**
Not in the normal mode. `useDefaultContext: false` reads other contexts on request, with no watchers, no cache and no Home widgets. [Configuration Reference](Configuration-Reference#kubernetes-access).

**Can I run two replicas for availability?**
No. Memory, sessions, alerts and scan processing live in the pod, so two replicas would hold two separate copies. [Watchers and Cache](Watchers-and-Cache#consequences-worth-knowing).

**Does it need the internet?**
The core does not. Six optional features call public services (CVE enrichment, CVE details, advisory details, end of life, image updates, the version check); switch them off in a closed cluster. [Air-Gapped Clusters](Air-Gapped-Clusters).

**Does it send my data anywhere?**
No reports leave the cluster. The outside calls carry CVE ids, OS names and image names and tags. [Security Model](Security-Model#the-outside-world).

**Is it safe to expose?**
Not by default: sign-in is off, and the chart's ingress is on. Turn sign-in on, use TLS, and read the checklist. [Security Model](Security-Model#a-hardening-checklist).

## Data

**How fresh is what I see?**
As fresh as the watcher's last event: the dashboard receives changes as they happen. The **Last Event** column on Watcher Status tells you. [Watchers, Alerts and Settings](Watchers-Alerts-and-Settings#watcher-status).

**Where is the data stored?**
The reports are in the pod's **memory** (rebuilt after a restart). History, scan results and a few bookkeeping records are in Redis/Valkey, normally a sidecar with a volume. [Watchers and Cache](Watchers-and-Cache), [History](History).

**How much memory does it need?**
It depends on how many images and how big their SBOMs are. Start at 512Mi to 768Mi and measure. [Sizing](Sizing).

**Why is History empty?**
It needs Redis/Valkey (`history.enabled`), and only starts recording when the dashboard is running: it cannot look into the past. [History](History).

**Why do the CVE counts differ a little from the raw Trivy report?**
History keeps the counts of the report at the time, and the live pages recompute severities from the current classification. [Vulnerability Data Internals](Vulnerability-Data-Internals).

**Can I export?**
Tables export to CSV; the SBOM page exports CycloneDX (JSON, XML) and SPDX. [Browsing Reports](Browsing-Reports), [SBOM Reports](SBOM-Reports).

## Using it

**A table looks wrong: tiny columns, a column missing.**
Clear its saved layout in **Settings → Table States**. [Watchers, Alerts and Settings](Watchers-Alerts-and-Settings#settings).

**What is the bell?**
It appears only when a watcher has failed. [Alerts](Watchers-Alerts-and-Settings#alerts).

**What does "KEV" mean, and EPSS?**
KEV is CISA's list of vulnerabilities exploited in the wild; EPSS is the estimated probability of exploitation in the next 30 days. [CVE Enrichment and End of Life](CVE-Enrichment-and-End-of-Life).

**Why does the Updates page say "rebuilt upstream"?**
The tag you run now points at a different image in the registry than the one you run. [Image Updates](Image-Updates).

**Why is the Scan On Demand menu entry greyed out?**
A start-up check failed and the feature switched itself off; the reason is in the pod log. [Troubleshooting](Troubleshooting#scan-on-demand).

**How do I alert on new CVEs?**
With the Prometheus counter and the rule on the History page. [History](History#alerting-on-new-cves), [Observability](Observability).

## Running it

**How do I upgrade?**
`helm upgrade`; read the page first, because a few values changed in 2.0. [Upgrading](Upgrading).

**Where are all the settings?**
[Configuration Reference](Configuration-Reference).

**How do I set up sign-in with Entra, Keycloak or ADFS?**
[Recipes](Recipes) and [Authentication](Authentication).

**I found a bug, or I have an idea.**
Open an [issue](https://github.com/raoulx24/trivy-operator-dashboard/issues) with the version, the values you changed (no secrets), the relevant log lines and a screenshot of Watcher Status.

*Answers compiled from the other pages of this wiki; each link has the details and the status of what was verified.*
