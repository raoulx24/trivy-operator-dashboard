# Scan On Demand Internals

> **Applies to 2.0.** The feature is new in 2.0; this page follows the code of that release.

> **TL;DR** A submit only **records** a scan as *Pending*. A single background loop in the dashboard does the rest: it creates a bare pod, watches that pod and Trivy's reports, saves the result and deletes the pod. The **store (Valkey/Redis) is the source of truth**, so a restart continues where it stopped. Concurrency, the queue, the timeout and the grace period are plain settings. The dashboard reads pods in **one** place only: the scan namespace. The user side is in [Scan On Demand](Scan-On-Demand).

## The life of a scan

```mermaid
stateDiagram-v2
    [*] --> Pending: submit
    Pending --> Running: pod created
    Pending --> Failed: pod refused, or not created in time
    Pending --> Cancelled: cancel
    Running --> Completed: reports in
    Running --> Failed: pod failed or gone
    Running --> TimedOut: no report in time
    Running --> Cancelled: cancel
```

### Submit

The API call validates the request and returns at once:

1. **Validation.** The image reference is parsed and normalised; the registry must pass the allow and deny lists (the deny list wins); at least one report type must be selected, and all of them must be in `allowedReportTypes`.
2. **Same request, same scan.** If a *pending or running* scan has the same image **and** the same set of types, its id is returned and nothing new is created. (The check is not atomic: two simultaneous submits may both pass.)
3. **The queue is bounded.** At `maxQueuedScans` pending plus running scans, the submit is refused.
4. The scan is saved as *Pending*, the runner is woken up, and the page is notified.

A **cancel** is a request kept in memory; the runner handles it first at its next step. A **delete** of a scan that is not final is refused.

### The runner loop

One loop, every `pollIntervalSeconds` (5), or at once when a submit or a cancel wakes it. It does not start when the startup checks failed.

Each step, in this order:

1. **Clean-up**, at startup and then every 10 minutes (below).
2. **Cancels.** A scan with a cancel request becomes *Cancelled*, its pod is deleted, whatever it had collected is dropped, nothing is stored. If saving fails, the request is kept for the next step.
3. **Running scans**, oldest first:
   - the pod is gone: *Failed* ("The scan pod no longer exists");
   - the pod is **failed**: *Failed*, with the reason (see below);
   - read the report types **not collected yet**; the first report starts the **grace period**;
   - all requested types are in, or the grace period is over: **complete** it;
   - nothing yet, and more than `scanTimeoutSeconds` since the pod **started**: *Timed out*, the pod is deleted.
4. **Pending scans**, oldest first, while fewer than `maxConcurrentScans` are running: create the pod and mark the scan *Running*. A pod **refused** by the cluster (admission, quota, missing service account) is *Failed* at once with the message. Any other error is retried at the next step, until the scan is older than the timeout, and then it is *Failed*.

A step that fails with an error leaves the scan as it was and is tried again at the next step. A failure in one scan does not stop the others.

### What counts as a failed pod

- the pod phase is `Failed`, or it is being deleted;
- the init container is **waiting** with `ErrImagePull`, `ImagePullBackOff`, `InvalidImageName`, `CreateContainerConfigError` or `CreateContainerError` (the **blocking** image could not be pulled or started; not the scanned one);
- the init container has **terminated** (it is not supposed to: a terminated init container would let the scanned image start).

A pod that is merely not scheduled yet is reported but not failed: the timeout decides.

### Completing a scan

1. The collected reports are saved as the **result of the digest** (TTL: `resultTtlHours` from now), **replacing** a previous result of the same digest.
2. The other *Completed* scans of that digest are **deleted**, because they would open the new result's reports. Failed, timed out and cancelled scans have no digest and stay.
3. The scan is saved as *Completed*, the page is notified, and the pod is deleted (which deletes Trivy's reports, as their owner is the pod). If the pod cannot be deleted now, the clean-up does it later.

The scan is always saved **before** the pod is deleted.

### Restarts

The scans live in the store, so a restart continues them: *Running* scans are looked at again, *Pending* ones are started. What is **not** kept is the list of reports collected so far (it is in memory): after a restart the reports are read again from the pod, and the grace period starts again from the first report read. The timeout is not reset, because the pod's start time is stored.

### The clean-up

Every 10 minutes (and at startup) the dashboard lists the pods in the scan namespace and deletes every pod named `sod-...` that does not belong to a *Running* scan: leftovers of a crash, a failed delete, a scan removed meanwhile. Its last result shows as the **Scan on demand cleanup** job in Data health on Home.

## The scan pod

Names and labels: the pod is named `sod-<scan id>`, with the labels `app.kubernetes.io/managed-by=trivy-operator-dashboard` and `trivy-operator-dashboard/scan-id=<id>`. It has two containers: the init container `wait-forever` (from the settings) and the container `target`, which is the image to scan.

### What the built-in pod looks like

- `restartPolicy: Never`, `automountServiceAccountToken: false`, `enableServiceLinks: false`, `terminationGracePeriodSeconds: 0`;
- `activeDeadlineSeconds` = timeout + grace period + 300 seconds, a safety net so the cluster itself ends the pod if the dashboard is gone;
- pod security context `runAsNonRoot: true` and `seccompProfile: RuntimeDefault`; **no** `runAsUser`, `runAsGroup` or `fsGroup`, because platforms like OpenShift assign their own and reject a fixed one;
- both containers: no privilege escalation, read-only root filesystem, all capabilities dropped, requests 1m CPU and 8Mi memory, limits 10m and 16Mi;
- the service account and the pull secret from the settings, when set.

### What a template changes

A template replaces the built-in base. It is read **once at startup** and checked: it must be kind `Pod`, with **at most one container and one init container** (a second container would be scanned too; a second init container would run). Invalid: the feature is turned off, with the reason. Each pod then starts from a fresh copy.

| Field | Source |
|---|---|
| Name, namespace, the two labels, restart policy, deadline, `automountServiceAccountToken` | Always the dashboard's |
| Init container **name, image, command** | Always the settings (never the template: an init container that ends lets the scanned image run) |
| Service account, pull secret | The settings **when set**; otherwise the template's |
| Containers: `securityContext`, `resources` | The template's, **as written**. A missing one stays missing: the platform or a LimitRange fills it. The built-in defaults apply only without a template |
| Scanned container: `env` | The template's |
| Everything else in `spec`, labels, annotations | The template's, kept as written (`nodeSelector`, `tolerations`, `affinity`, `priorityClassName`...) |

The server-set fields of the template (uid, resource version, owner references, status) are cleared.

## How the reports are read

- The reports are read from the scan namespace by the **pod**: the report's owner is the pod, and the one of the `target` container is taken (the init container's reports have the same owner and are ignored).
- One per type is expected. If there are several, the **newest** is used, with a warning.
- The reports are mapped with the **same mappers** as the main pipeline, so the result looks exactly like a regular report.
- All collected reports must point to the **same digest**; otherwise the read fails and is retried. A report of another digest than the ones already collected is ignored with an error in the log.
- Each type is read once it is missing; the runner does not watch: it **polls** the API every step.

The scan namespace is **reserved** at startup, which removes it from the main pipeline: its pods, reports and SBOMs never reach the caches, History or the Home widgets. If the namespace cannot be reserved, the feature is off.

## Storage

Everything is in Valkey/Redis, under the prefix `sod`:

| Key | Type | What |
|---|---|---|
| `sod:scan:<id>` | string | The scan record (JSON) |
| `sod:scans` | set | The ids of the scans. Members whose record expired are removed when read |
| `sod:result:{<digest>}` | hash | The result of a digest: the expiry, the codec and the compressed bodies of the reports |
| `sod:result:{<digest>}:scans` | set | The scans that point to the digest, for the delete |

- **TTL.** A scan record expires `resultTtlHours` after its creation (never less than 5 minutes ahead). Saving a result moves the expiry of its scan record to the result's, so a result never points to an expired scan.
- **A result is replaced as a whole:** one transaction deletes the old hash, writes the new one and sets the expiry.
- **Deleting a scan** deletes its record and the result it produced. The result is deleted only if it is still the one of that scan, so removing the older scans of a digest (see the completion steps) never touches the new result.
- **Deleting a result** deletes the result, the scans pointing to it and their records.
- Like the History keys, the digest in braces is a hash tag (the `:` of the digest becomes `_`).
- The reports are stored in the same compressed format as History. The size of a result is that of its reports (an SBOM is the big one; for scale: the stored SBOM of an Elasticsearch image, with 721 packages, is about 28 KB (compressed), and a vulnerability body 5 to 9 KB; nothing larger was measured): the result TTL and the number of distinct digests scanned are what keep this store small. See [Sizing](Sizing).

## Security notes

- The dashboard needs, in the scan namespace only: pods `create`, `get`, `list`, `delete`. The startup checks ask the cluster whether it has them, together with `list` on the report kinds there.
- **This is the only place where the dashboard reads pods**, and only in that namespace. The rest of the app never reads or watches pods.
- The scan pod gets **no service account token** and a locked-down security context; the scanned image never runs, because the init container never ends.
- The image **is pulled by Trivy**, not by the kubelet, with the credentials of the scan pod. What Trivy can reach, a user of the page can make it scan; the registry lists are the way to narrow that.
- The "requested by" field exists in the record and is never filled in: see [Authentication](Authentication).

## What it does not do

- No history of scans of one digest: one result per digest, replaced by the next scan.
- No per-user scans or quotas, no scan schedule.
- No reading of Trivy Operator's configuration: if it does not watch the namespace or does not produce a report type, the scan times out or the type is missing.
- No multiple replicas: two dashboards would process the same scans.

## See also

- [Scan On Demand](Scan-On-Demand): the page and the settings.
- [Security Model](Security-Model).
- [History Internals](History-Internals#storage): the same store.
- [Troubleshooting](Troubleshooting).

