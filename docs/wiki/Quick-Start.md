# Quick Start

**TL;DR** Three commands: check that Trivy Operator is producing reports, install the chart with a short values file, open the dashboard through a port-forward. No ingress, no TLS, no login. Good for trying it out, not for leaving it running like that: when you are happy, continue with [Installation](Installation).

> **Only want to look around?** You do not need a cluster for that. The [live demo](https://raoulx24.github.io/trivy-operator-dashboard-demo/#/) is the same application running on made-up data, fully clickable. This Quick Start is for the other case: a taste of the app on **your own** reports.

## Before you start

You need:

- a Kubernetes cluster, and `kubectl` and `helm` (3.8 or later) pointed at it;
- [Trivy Operator](https://github.com/aquasecurity/trivy-operator) already installed, and **already having scanned something**. The dashboard shows what the operator produced; with no reports there is nothing to show.

Check the second one:

```sh
kubectl get vulnerabilityreports -A
```

If that lists reports, you are good. If it says there are none, give the operator a few minutes (or deploy a workload) before going on.

## 1. Write a small values file

Save this as `quick-values.yaml`:

```yaml
ingress:
  enabled: false          # the default expects an ingress controller and a host name

history:
  distributedCache:
    sidecar:
      pvc:
        storageClassName: <a storage class of your cluster>
```

The second block needs a word of explanation. History (and Scan On Demand) keep their data in a small Valkey sidecar, which the chart deploys by default on a 10 Gi volume. The chart's default storage class is `managed-csi-premium`, which exists on Azure AKS and almost nowhere else. On any other cluster the volume would stay `Pending` and the pod would never start. List your classes with `kubectl get storageclass` and put one in.

> **Want it even quicker?** Replace the `history:` block with `history: { enabled: false }`. No volume, no Valkey, nothing to wait for. You lose History, Scan On Demand and every Home widget that depends on them, but the report pages, comparison and SBOM all work.

## 2. Install

```sh
helm install trivy-operator-dashboard \
  oci://ghcr.io/raoulx24/charts/trivy-operator-dashboard \
  --version <chart-version> \
  -n trivy-operator-dashboard --create-namespace \
  -f quick-values.yaml
```

The chart versions are listed on the [GitHub Container Registry page](https://github.com/raoulx24/trivy-operator-dashboard/pkgs/container/charts%2Ftrivy-operator-dashboard). Wait for the pod:

```sh
kubectl -n trivy-operator-dashboard get pods -w
```

## 3. Open it

```sh
kubectl -n trivy-operator-dashboard port-forward svc/trivy-operator-dashboard 8900:8900
```

Then browse to <http://localhost:8900>.

> **Screenshot placeholder:** The Home page right after the first start (demo data shown). (1920×1080, taken at the end.)

## What you should see

- **Reports appear within moments.** The dashboard reads the existing reports as soon as it starts. Big SBOMs take a little longer than the rest.
- **History widgets start empty, on purpose.** History is recorded from the moment the dashboard starts. Widgets such as *New active vulnerabilities*, *History drift* or *Fixes now available* fill in as days go by. A fresh install cannot know what happened last week. [History](History) explains why.
- **Check the plumbing once.** Open **Watcher Status** from the menu. Every watcher should be green. A red one shows the reason and what to do about it.

> **Screenshot placeholder:** Watcher Status, every watcher green. (1920×1080, taken at the end.)

What the colours mean: [Watchers, Alerts and Settings](Watchers-Alerts-and-Settings#watcher-status).

## If it does not start

| What you see | Most likely |
|---|---|
| Pod stuck in `Pending` | the volume cannot bind: wrong or missing `storageClassName` (see step 1) |
| Home is empty | Trivy Operator has not produced reports yet, or a watcher is failing: check **Watcher Status** |
| A red watcher mentioning permissions | the chart's `ClusterRole` was not created, or you disabled it (`clusterRbac.create`) |

More in [Troubleshooting](Troubleshooting).

## Clean up

```sh
helm uninstall trivy-operator-dashboard -n trivy-operator-dashboard
```

This removes what the chart created, except the volume with the history. To delete that too, **with all the history**:

```sh
kubectl delete pvc trivy-operator-dashboard-dc-data -n trivy-operator-dashboard
```

## What next

- Put it behind your ingress with TLS: [Installation](Installation).
- Add a sign-in: [Authentication](Authentication).
- Learn to read the Home page: [Home Page Widgets](Home-Page-Widgets).
