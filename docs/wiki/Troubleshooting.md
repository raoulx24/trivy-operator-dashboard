# Troubleshooting

Start with two places in the app:

- **Watcher Status** (menu): every Kubernetes watcher with its state and, when it failed, the reason and a suggested remedy. If a watcher is in error, a notification bell appears in the top bar.
- The **Log Messages** page, and the pod log. Raise `logging.level` to `Debug` temporarily if the default is not enough.

## No data, or some reports are missing

| Symptom | Likely cause | What to do |
|---|---|---|
| Home is empty | Trivy Operator produced no reports yet, or a watcher is failing | Check `kubectl get vulnerabilityreports -A`, then **Watcher Status** |
| A watcher is red with a permission error | missing RBAC | The service account needs `get`, `watch`, `list` on `namespaces` and on `aquasecurity.github.io` (the chart's `ClusterRole`). See [Installation](Installation#kubernetes-permissions) |
| `watch` on namespaces is not allowed | restricted cluster | Set `kubernetes.namespaceList`; that disables the namespaces watcher |
| One report kind is missing | disabled in `enabledTrivyReports`, or hidden in **Settings** | Check both |
| The pod does not start with a kubeconfig | `kubeConfigFileName` is not the key in the secret | They must match exactly |
| Everything is slow | `kubernetes.useDefaultContext: false` (passthrough mode, no cache) | Use the default context if you can |
| After 2.0 upgrade, reports you turned off are back | `kubernetes.trivyUse*Report` of 1.9 are ignored by 2.0 | Move them to `enabledTrivyReports.*` |

**Out of memory.** All reports live in memory, SBOMs being the largest. Raise the memory request and limit (see [Installation](Installation#resources)), and check how many images you really scan.

## Sign-in

| Symptom | Likely cause | What to do |
|---|---|---|
| `helm install` refuses | authentication is enabled without an authority, client id and secret | Set all three (`clientSecret` or `existingSecret`) |
| The dashboard stops at startup with auth on | misconfiguration (unknown preset, bad timeouts or `publicBaseUrl`); it fails closed | Read the pod log, which names the setting |
| "Sign-in failed" page | cancelled sign-in, provider error, or an old browser tab | The reason is in the dashboard log |
| Provider says the redirect URI is not registered | the registered address differs from what the backend built | Register `<public base url>/signin-oidc` and `<public base url>/signout-callback-oidc`, and set `publicBaseUrl` |
| Redirects go outside the dashboard (missing path) | served under an ingress path the backend does not know | Set `publicBaseUrl` with the path, or send `X-Forwarded-Prefix` |
| Discovery or issuer errors | the issuer must be the public **https** address | Open `<authority>/.well-known/openid-configuration` and check that `issuer` starts with `https://`; for Keycloak behind an ingress also set its hostname and proxy-header options |
| Cookies not set | the browser reaches the ingress over HTTP | Production cookies are `Secure`; use HTTPS |
| Signed out after a deploy or restart | sessions are in memory | Expected. Users sign in again, silently if the provider session is alive |
| Every call is `401` and the page shows an error | misconfiguration; the page stops after one retry rather than looping | Check the log and the redirect URIs |
| Entra sign-in suddenly fails for everyone | the client secret expired | Create a new secret and update the Kubernetes secret |

See [Authentication OIDC](Authentication-OIDC).

## Scan on Demand

| Symptom | Likely cause | What to do |
|---|---|---|
| The menu entry is greyed out | a startup check failed, so the feature turned itself off | The reason is in the pod log and in `/api/backend-settings` as `scanOnDemandUnavailableReason` |
| Typical startup failures | the namespace does not exist, the service account or pull secret is missing, the pod template is invalid, missing RBAC, a file repository or non-default context, no Redis/Valkey | Fix and restart |
| Scan ends *Timed out* | the image does not exist, Trivy's pull was refused (a cloud registry that relies on node identity), or Trivy Operator does not watch the scan namespace | Check the image name; configure registry access for Trivy Operator or use `serviceAccountName` / `imagePullSecretName`; make sure the namespace is not excluded in Trivy Operator |
| Scan ends *Failed* | the pod was refused (quota, admission, missing service account) or the init image could not be pulled | Look at events in the scan namespace; for air-gapped clusters mirror `initContainerImage` |
| The previous result of the same image disappeared | one result is kept per digest | Export before re-scanning if you need a before and after |

See [Scan On Demand](Scan-On-Demand).

## Image Updates

| Symptom | Likely cause | What to do |
|---|---|---|
| The page is missing from the menu | feature off, file repository, or non-default context | See [Image Updates](Image-Updates#requirements) |
| *Error* with 401 or 404 | the registry needs credentials, or the repository is private or not found | Add a docker config secret (`credentialsSecretName`) |
| Errors for a private CA registry | the CA is not in the dashboard's trust store | Add it to the image or mount it |
| Docker Hub is skipped, or nodes get `toomanyrequests` | the anonymous 100-pulls-per-hour limit is per IP and shared | Add a `docker.io` credential entry |
| *Rebuilt upstream* for every tag of a mirror | the mirror re-pushed the images, so the digests differ | Do not map such a repository |
| Newer tags *Incomplete* | the tag list was cut at `maxTagsPerRepository` | Raise it, or map the repository to a faster upstream |
| Registry not reachable from the cluster | you pull through a mirror | Add a registry mapping |

## History

| Symptom | Likely cause | What to do |
|---|---|---|
| History is empty or disabled | `history.enabled: false`, or Redis/Valkey is not reachable | Check the connection string and the sidecar |
| History disappears after a restart | the Valkey sidecar has no persistent volume | Give the sidecar a PVC |
| An image's history vanished | it was *stale* (no report) for longer than `deleteStaleImagesAfterDays` | Raise it; `0` also risks deleting an active image during a rescan |
| Delta counts differ slightly from the raw scan | duplicate findings are collapsed before comparing | Expected; the raw Trivy report is the source of truth |

## Other

- **Air-gapped cluster, many failing outbound calls.** Switch off the features that call the internet (see [Configuration](Configuration#outbound-calls)).
- **Path under an ingress does not load.** The ingress must strip the path; the NGINX example is in [Installation](Installation#serving-the-dashboard-under-an-ingress-path), and the trailing `/` of the address matters.
- **The notification bell is lit.** Open it to see the alerts; a watcher in error raises one, and **Watcher Status** has the details.
- **Known bug (PrimeNG).** When a dropdown filter (for example namespaces or severities) is cleared with its own *Clear* button or with the table's *Clear sort/filters*, the table shows unfiltered data but the filter still behaves as if it is filtering.

If none of this helps, open an [issue](https://github.com/raoulx24/trivy-operator-dashboard/issues) with the dashboard version, the relevant pod log lines, and the Watcher Status screen.
