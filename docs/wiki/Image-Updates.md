# Image Updates

> **TL;DR** The dashboard asks the image registries two questions about every running image: *does my tag still point to the image that runs?* and *is there a newer tag of the same kind?* The answers are on **Tools → Image Updates** and in the *Image updates* widget on Home. It needs nothing in your cluster, only outbound HTTPS to the registries. Tags like `latest` are checked in a lighter way, because they are expected to move. How the checks work inside is in [Image Updates Internals](Image-Updates-Internals).

![The Image Updates page](images/image-updates-page.png)

## What it tells you

| Question | Where the answer is |
|---|---|
| Was the tag I run rebuilt upstream? | **Tag digest**: *Rebuilt upstream* |
| Is there a newer patch, minor or major tag? | **Newer tags** |
| Does the newer tag fix anything? | The **Scan newer** button (scan on demand) |
| How often does this tag get rebuilt? | **Rebuilds**, **Last rebuild**, and the history under the table |
| Which running images should I look at first? | The [Image updates widget](Home-Page-Widgets#11-image-updates) on Home |

The images are the **active images**: one entry per tag of a digest that has a namespaced vulnerability report. Cluster vulnerability reports have no digest and are ignored. Old ReplicaSet revisions are not active, because their reports are gone.

Nothing is stored: the results live in memory, so after a restart the registries are asked again, spread over a few minutes. The page therefore shows *Checked* (when), never "outdated since".

## The two checks

**Check A, the tag.** The dashboard asks the registry which digest the tag points to **now** and compares it with the digest Trivy scanned.

**Check B, newer tags.** It reads the repository's tag list and looks for a **newer tag of the same shape**. A tag is a *version* when it starts with an optional `v` and numbers (`1.29`, `v2.0.1`, `8.3.3-noble`); the rest is a suffix that has to match. So `1.29-alpine3.22-perl` is compared only with `x.y-alpine3.22-perl`. The newest tag is kept per level:

- **patch**: same major and minor, a greater third number (only for tags with three or more numbers);
- **minor**: same major, greater minor;
- **major**: greater major.

Tags that are not versions (**floating tags**: `latest`, `main`) get check A only, on a shorter schedule (every 60 minutes by default), and carry a **Floating** pill.

## Reading the page

### The toolbar

The page toolbar (in the nav bar) has:

- **Hide skipped** (on by default): hides images that are skipped by design (see below).
- **Updates only** (on by default): shows only images with a newer patch, minor or major tag, or whose tag was rebuilt upstream.
- **Check all again**: asks every image to be checked again, after a confirmation. The registry calls are spread over the next runs, so results come in over a few minutes.
- The chevron opens the counts: images, checked, skipped, failed, pending. They count **every** image, whatever the toggles show.

The toggles are remembered in your browser. Opened for **one image** (from a widget or the [Image overview](Image-Overview)), the page shows that digest with both toggles off and a chip with its short digest; **Show all** removes the filter.

> **A trap with the defaults.** With **Updates only** on, an image whose check **failed** or is still **pending** is hidden too, because it has nothing to update (yet). If you suspect a registry problem, look at the *failed* count in the chevron, or turn **Updates only** off.

![The toolbar with the counts open](images/image-updates-toolbar.png)

### The table

| Column | Meaning |
|---|---|
| Image | Registry, repository, tag and the scanned digest |
| Namespaces, Workloads | Where it runs and how many workloads use it |
| **Tag digest** | The result of check A (table below) |
| Rebuilds, Last rebuild | How many times the tag pointed to a new build in the retained range, and the last one (from the [digest lifetimes](History-Internals#related-timelines); empty without them) |
| Current tag, **Newer tags** | The tag that runs; the newest patch (highlighted), minor and major |
| Checked, Message | When it was checked; the error or the reason it was skipped |
| **Scan newer** | Scans the newest newer tag (patch, else minor, else major) on demand, vulnerabilities only, and opens [Scan on Demand](Scan-On-Demand) in a new tab. Disabled without scan on demand or without a newer tag |

The search box looks in the image, the registry, the digest and the namespaces.

| Tag digest | Meaning |
|---|---|
| Unchanged | The tag still points to the scanned digest (or to one of the platform manifests of that image) |
| Rebuilt upstream | The tag points to another image now. A redeploy picks it up |
| Rescan pending | The tag moved, but a workload's last report predates the rebuild, so it is not known yet which build runs. The next scan tells |
| Pending | Not checked yet (request budget, or first run) |
| Error | The registry refused or failed (401, 404, timeout...); the message says which |
| Floating (pill) | A tag that is not a version. Read it together with its rebuilds |
| Skipped | Not checked by design (below) |

| Newer tags | Meaning |
|---|---|
| Tags shown | A newer patch, minor and/or major exists |
| *incomplete* | The tag list was cut at the safety limit (10000 tags) and nothing newer was found in the part read. Registries list tags in lexical order, so newer ones may be past the cut. **It is not "none"** |
| *pending*, *error* | As above |

An empty cell means **no newer tag of the same shape**.

### Why an image is skipped

| Reason | Meaning |
|---|---|
| Pre-release | The suffix has a pre-release word: `alpha`, `beta`, `rc`, `preview`, `pre`, `dev`, `snapshot`, `nightly`, `canary` (optionally followed by digits, as in `2.0.0-rc1`). A newer tag never shares that suffix, so a check would always say "none newer" |
| Digest only | Referenced by digest only: there is no tag to compare |
| Registry denied / not allowed | Excluded by the registry lists in the settings |

A distro or variant suffix is **not** a pre-release (`8.3.17-noble`, `v7.15.6-alpine`). A bare number suffix (`0.2.1-10`) is a build revision: it is checked, but only against tags with the same revision, so it mostly shows nothing newer.

### The history of a tag

Selecting a row opens the **history of its tag** under the table: what the tag pointed to over the retained range, drawn as a runway (the same drawing as the Rebuilds widget on Home), and a table of the builds, with the selected image's build marked.

![The tag history under the table](images/image-updates-tag-history.png)

This is how you judge a floating tag: one that is *Unchanged* today may have been rebuilt many times this month. Pills at the top say more:

| Pill | Meaning |
|---|---|
| Floating | Not a version: expected to move |
| Ahead | The registry points the tag to a build that does not run here |
| Mixed | Two builds of the tag run now (a report made after the rebuild still shows the older one) |
| Rescan pending | A workload's last report is from before the rebuild |

Images referenced by digest only have no tag, so no history. Without the digest lifetimes (they need the distributed cache) the history says so.

## The "latest" problem

If an image is **not pinned by digest** (`nginx:latest`, not `nginx:latest@sha256:...`), Trivy pulls the **tag** when it scans. If the tag moved since the pod started, the report describes the registry's newest image, not the one the workload runs, so the report's digest and findings drift away from what is running.

For a floating tag, check A therefore compares the registry with **the report**, not necessarily with the pod. The dashboard cannot tell whether an image was pinned (Trivy fills the tag and digest the same way in both cases) and it never reads pod specs. That is why floating tags get no newer-tag comparison and carry the **Floating** pill.

> **Version tags can move too.** An image rebuilt for its base OS often keeps its version tag. **Unchanged** means "the tag still points to the digest Trivy scanned", not "this is the newest version". Check B is not affected.

## Requirements

- Vulnerability reports enabled and watched, with the **default context and no file repository**. Otherwise the page says *Image updates are not available*, and `isImageUpdatesEnabled` is false in `/api/backend-settings`.
- **Outbound HTTPS** from the dashboard to the registries and their token services (for example `auth.docker.io`). Plain-HTTP registries are not supported.
- The registries' CAs in the dashboard's trust store: an internal registry with a private CA needs its CA in the image or mounted into it.
- Nothing in the cluster: no RBAC and no secret read. The dashboard never reads workloads' `imagePullSecrets`.

## Settings

Helm values under `imageUpdates`. The ones you will actually touch:

| Value | Default | Description |
|---|---|---|
| `enabled` | `true` | Turns the feature on |
| `tagDigestTtlInMinutes` | `360` | How long a tag check (A) is kept before it is repeated |
| `floatingTagDigestTtlInMinutes` | `60` | The same for floating tags; shorter, because they move |
| `tagListTtlInMinutes` | `1440` | How long a tag list (B) is kept |
| `registryAllowList` | empty | Registries that are checked, comma delimited: exact (`myregistry.io`) or with a leading wildcard (`*.azurecr.io`). Empty: all |
| `registryDenyList` | empty | Not checked; wins over the allow list |
| `credentialsSecretName` | `regcred` | A docker config secret for private registries (below) |
| `registryMappings`, `repositoryMappings` | `{}` | For mirrors and proxy caches (below) |

The lists are **separate** from the scan-on-demand ones: scan on demand says what may be *pulled*; these say what the dashboard may *call*. The pacing values (interval, request budget, concurrency, timeouts, grace) are explained in [Image Updates Internals](Image-Updates-Internals#pacing) and listed in the [Configuration Reference](Configuration-Reference).

## Private registries: credentials

Anonymous by default. For private registries, create a docker config secret and name it in `credentialsSecretName`:

```sh
kubectl -n trivy-operator-dashboard create secret docker-registry regcred \
  --docker-server=myregistry.azurecr.io --docker-username=<user> --docker-password=<password>
```

- Every file in the mounted folder is read as a docker config (`{"auths": {...}}`).
- The folder is re-read every 60 seconds, so a rotated secret is picked up. A file that cannot be parsed keeps its previous entries (a warning is logged once).
- Matching follows the kubelet's rules: the most specific key wins; `index.docker.io` and `registry-1.docker.io` mean `docker.io`; `*` per label is allowed (`*.azurecr.io`).
- Credentials are never logged (the logs show `file:key` only).
- **Several secrets:** Kubernetes cannot mount two secrets in one folder. Use a projected volume with distinct file paths, and **do not use `subPath`**, because Kubernetes never updates a `subPath` mount.
- **AWS ECR** tokens expire after 12 hours: keep the secret fresh with something outside the dashboard (for example a CronJob running `aws ecr get-login-password`).

## Mirrors and proxy caches

If your nodes pull through a mirror or proxy (containerd mirrors, a Harbor proxy cache), pods say `docker.io` but the dashboard may not be able to reach Docker Hub. Two kinds of mapping redirect its calls.

**Registry mapping:** every call to a registry goes elsewhere.

```yaml
imageUpdates:
  registryMappings:
    docker.io: harbor.local/v2/dockerhub-proxy
    ghcr.io: mirror.local
```

The target is `host[/path prefix]`; an empty target disables a mapping. The chart renders the mappings into a ConfigMap that is reloaded on change.

**Repository mapping:** only *some repositories* go to another registry and repository. For pull-through caches (ACR artifact cache, Harbor proxy cache) and for vendors that publish the same images elsewhere.

```yaml
imageUpdates:
  repositoryMappings:
    rabbitmq-cache:
      Source: "myregistry.azurecr.io/rabbitmq"
      Target: "docker.io/library/rabbitmq"
    acr-mirror:
      Source: "myregistry.azurecr.io/mirror/**"
      Target: "docker.io/{1}"
```

- **Source** is `registry/path`; each segment is literal or `*` (exactly one segment); a last `**` matches the rest. The registry is literal.
- **Target** is `registry/path`; `{1}`, `{2}`... are the source's wildcards in order.
- If several entries match, the one with the most literal segments wins.
- Entries are **named**, so a values file can override or add one. An entry with empty `Source` and `Target` turns it off.
- The registry lists and the credentials apply to the **target** registry.
- A built-in entry, `elastic`, maps `docker.elastic.co/*/*` to `docker.io/elastic/{2}` (the Elastic registry is slow and huge, see [Internals](Image-Updates-Internals#slow-and-big-registries)). A repository Elastic does not publish on Docker Hub ends in a "not found" error: turn the entry off or override it for that one.

> **The digests must be the same.** Check A compares the running digest with the target's. A mirror that copies manifests as they are works. A mirror that re-pushes images (`docker pull` + `docker push`, often one platform) has other digests, and every tag shows **Rebuilt upstream**: do not map such a repository.

> **Proxy caches** may list only the tags they have cached: check A works but check B misses newer tags. Use a repository mapping to the upstream.

## Docker Hub limits

- **Pulls:** anonymous, 100 per hour **per source IP** (per account with credentials). A pull is a `GET` of a manifest; a `HEAD` does not count.
- **API calls** (tag lists): 1500 per minute, separately.

Check A is a `HEAD` (free). A manifest is fetched (one pull) only when the digests differ, and it is cached, so in steady state the dashboard uses almost no pulls. It still matters because the limit is per IP: in a cluster the dashboard usually goes out through the same NAT as the nodes, so it shares the 100 pulls per hour with the kubelets. Putting a `docker.io` entry in the credentials moves it to an account's limit.

## The Home widget

**Image updates** lists the running images with a newer patch or minor tag, ranked by the number of **published fixes** first. A *published fix* means a fixed version is listed for the vulnerability; it does not prove the newer tag carries it. Scan the newer tag from the page to know.

It shows counts (newer patch, of them with a published fix, newer minor, rebuilt upstream) and a **coverage line** (checked X of Y, skipped, failed, pending), so a zero cannot be mistaken for "not checked". Layout and filters: [Home Page Widgets](Home-Page-Widgets#11-image-updates).

## When something is off

| Symptom | Likely cause |
|---|---|
| The menu entry is missing or the page says it is not available | `imageUpdates.enabled`, or no default context / file repository (see Requirements) |
| Many *Error* rows with 401 | A private registry without credentials, or a secret that does not match the registry host |
| Many *Error* rows, timeouts | No route to the registry (egress, proxy), or a private CA missing from the trust store |
| Everything says *Rebuilt upstream* | A mirror that re-pushes images, so digests differ (see the caution above) |
| *Incomplete* for a big registry | The tag list was cut; use a repository mapping to a smaller upstream listing |
| The table is empty but the counts show images | **Hide skipped** and **Updates only** are on; turn them off |
| 429 in the messages | The registry rate-limits you; it is skipped until its `Retry-After`. See Docker Hub limits |

## See also

- [Image Updates Internals](Image-Updates-Internals): scheduling, the digest comparison, the tag parser, the API.
- [Scan on Demand](Scan-On-Demand): what *Scan newer* uses.
- [Home Page Widgets](Home-Page-Widgets#11-image-updates): the widget and the Rebuilds widget.
- [Image Overview](Image-Overview): where an image's updates are summarised.

*Read in the 2.0 code and seen on the demo: the toolbar and its defaults (both toggles on), the table columns, the Tag digest and Newer tags states, the pills, the Scan newer rule, the options and their defaults, the credentials and mapping rules in the chart values. Taken over from the earlier page and not re-checked here: the list of tested registries (moved to Internals), the Docker Hub limits, the ECR and `subPath` remarks, and the mirror caveats. Not run: a check against a real registry from this session.*
