# Image Updates

Compare the images running in your cluster with their registries: is the tag still on the image that runs, and are there newer tags of the same kind? The dashboard asks the registries itself (OCI distribution API) in the background, and shows the result on the **Image Updates** page (menu **Tools**) and in the **Image updates** widget on the Home page.

## How it works

The images come from the **namespaced vulnerability reports** ("active images"): one entry per tag of a running digest. Cluster vulnerability reports are ignored (they carry no digest), and old ReplicaSet revisions are not active images because their vulnerability reports are gone.

Two checks are made for each image.

**Check A: the tag.** A `HEAD` request for the tag's manifest returns the digest the tag points to now.

- Same as the running digest (or one of the platform manifests of that index, for multi-arch images): **Unchanged**.
- Different: **Rebuilt upstream**. The tag points to another image now; a redeploy picks it up.

Tags that are not versions (**floating tags** such as `latest` or `main`) get check A only, on their own, shorter schedule (`floatingTagDigestTtlInMinutes`, 60 minutes by default). They are marked **Floating** in the page, because they are expected to move.

**Check B: newer tags.** The repository's tag list is read and parsed. A tag is a *version* when it starts with an optional `v` followed by numbers (`1.29`, `v2.0.1`, `8.3.3-noble`); the rest is a literal suffix. Only tags of the **same shape** are compared: same prefix, same number of numeric parts, and same suffix (`1.29-alpine3.22-perl` is compared only with `x.y-alpine3.22-perl`). The newest is kept per level:

- **patch**: same first two parts (only for tags with three or more parts);
- **minor**: same first part, greater second;
- **major**: greater first part.

Everything is **in memory**: after a restart the registries are asked again, spread over time by the request budget. Nothing is stored, so the page shows "checked at" rather than "outdated since".

## Reading the results

| Tag digest (check A) | Meaning |
|---|---|
| Unchanged | the tag still points to the scanned digest (see "The latest problem" below) |
| Rebuilt upstream | the tag points to another digest now |
| Rescan pending | the tag moved upstream, but the newer build already runs here and the image's report predates it; the next scan tells (shown in place of "Rebuilt upstream") |
| Pending | not checked yet (request budget, or first run) |
| Error | the registry refused or failed (401, 404, timeout...); the message says which |
| Skipped | not checked by design (reasons below) |

| Newer tags (check B) | Meaning |
|---|---|
| Available | a newer patch, minor and/or major tag exists |
| None | no newer tag of the same shape |
| Incomplete | the tag list was cut at `maxTagsPerRepository` and nothing newer was found in the part read. Registries list tags in lexical order, so newer ones may be past the cut |
| Pending / Error | as above |

**Why an image is skipped:**

| Reason | Meaning |
|---|---|
| Pre-release | the suffix has a pre-release word: `alpha`, `beta`, `rc`, `preview`, `pre`, `dev`, `snapshot`, `nightly` or `canary`, optionally followed by digits (`2.0.0-rc1`, `10.6.0-alpha.42`). A pre-release suffix is never shared by a newer tag, so a check would always say "none newer" |
| Digest only | referenced by digest only, so there is no tag to compare |
| Registry denied / not allowed | excluded by the registry lists in the settings |

A distro or variant suffix is **not** a pre-release (`8.3.17-noble`, `v7.15.6-alpine`). A bare number suffix (`0.2.1-10`) is a build revision: it is still checked, against tags with the same revision only, so it mostly shows "none newer".

Skipped images are shown (dimmed, or hidden by **Hide skipped**) or counted (widget coverage line), but cause no registry call.

## The "latest" problem

If an image is **not pinned by digest** (`nginx:latest`, not `nginx:latest@sha256:...`), Trivy pulls the **tag** when it scans. If the tag moved since the pod started, the report describes the registry's newest image, not the one the workload runs, so the report's digest and findings drift away from what is running.

So for a floating tag, check A compares the registry with **the report**, not necessarily with the pod. The dashboard cannot tell whether an image was pinned by digest (Trivy fills the tag and digest the same way in both cases) and it does not read pod specs. For this reason floating tags only get check A (no newer-tag comparison), they carry the **Floating** pill, and you should read their result together with their rebuild history (see "The page" below).

> **Version tags can move too.** An image rebuilt for its base OS often keeps its version tag. **Unchanged** means "the tag still points to the digest Trivy scanned", not "this is the newest version". Check B is not affected.

## Requirements

- Vulnerability reports enabled and watched, with the **default context and no file repository**. Otherwise the feature is off (`isImageUpdatesEnabled: false` in `/api/backend-settings`).
- **Outbound HTTPS** from the dashboard to the registries and their token services (for example `auth.docker.io`).
- A trust store with the registries' CAs: an internal registry with a private CA needs its CA in the image or mounted into it. Plain-HTTP registries are not supported.
- Nothing in the cluster: no RBAC and no secret read. The dashboard never reads workloads' `imagePullSecrets`.

## Settings

Helm values under `imageUpdates` (environment variables `IMAGEUPDATES__<NAME>`):

| Value | Default | Description |
|---|---|---|
| `enabled` | `true` | turns the feature on |
| `processingIntervalInSeconds` | `60` | how often the background job runs |
| `tagDigestTtlInMinutes` | `360` | how long a tag check is kept (about ±10% jitter so checks spread out) |
| `floatingTagDigestTtlInMinutes` | `60` | how long a tag check of a floating tag (`latest`, `main`...) is kept; shorter, because they move |
| `tagListTtlInMinutes` | `1440` | how long a tag list result is kept |
| `errorTtlInMinutes` | `30` | when a failed call is retried (unless the registry sent `Retry-After`) |
| `requestTimeoutInSeconds` | `30` | per request; each page of a tag list is a request |
| `maxConcurrentRequests` | `4` | registry requests at the same time |
| `maxConcurrentRequestsPerRegistry` | `2` | per API host |
| `maxTagsPerRepository` | `10000` | tags read per repository; past it the list is "truncated" |
| `maxRequestsPerTick` | `200` | requests started per run; the rest waits. Tag checks go first, then indexes, then tag lists |
| `subjectGraceInMinutes` | `120` | how long data of an image no longer in the reports is kept |
| `registryAllowList` | empty | registries that are checked: exact (`myregistry.io`) or a leading wildcard (`*.azurecr.io`). Empty: all |
| `registryDenyList` | empty | not checked; wins over the allow list |
| `credentialsSecretName` | `regcred` | an existing `kubernetes.io/dockerconfigjson` secret mounted at `credentialsPath`; not mounted when empty, and the pod starts without it |
| `registryMappings`, `repositoryMappings` | `{}` | see below |

These lists are **separate** from the scan-on-demand ones: scan on demand says what may be *pulled*; this says what the dashboard may *call*.

A rate-limited registry (`429`) is skipped until its `Retry-After`. Failures are logged once per registry per run.

## Credentials

Anonymous by default. For private registries, create a docker config secret and name it in `credentialsSecretName`:

```sh
kubectl -n trivy-operator-dashboard create secret docker-registry regcred \
  --docker-server=myregistry.azurecr.io --docker-username=<user> --docker-password=<password>
```

- Every file in the mounted folder is read as a docker config (`{"auths": {...}}`).
- The folder is re-read every 60 seconds, so a rotated secret is picked up. A file that cannot be parsed keeps its previous entries (a warning is logged once).
- Matching follows the kubelet's rules: the most specific key wins; `index.docker.io` and `registry-1.docker.io` mean `docker.io`; `*` per label is allowed (`*.azurecr.io`).
- Credentials are never logged (the logs show `file:key` only).
- **Several secrets**: Kubernetes cannot mount two secrets in one folder. Use a projected volume with distinct file paths, and **do not use `subPath`**, because Kubernetes never updates a `subPath` mount.
- **AWS ECR** tokens expire after 12 hours: keep the secret fresh with something outside the dashboard (for example a CronJob running `aws ecr get-login-password`).

## Registry mappings

If your nodes pull through a mirror or proxy (containerd mirrors, a Harbor proxy cache), pods say `docker.io` but the dashboard may not reach Docker Hub. A **registry mapping** sends a registry's calls elsewhere:

```yaml
imageUpdates:
  registryMappings:
    docker.io: harbor.local/v2/dockerhub-proxy
    ghcr.io: mirror.local
```

The target is `host[/path prefix]`; an empty target disables a mapping. The chart renders the mappings into a ConfigMap that is reloaded on change.

> **Proxy caches** may list only the tags they have cached: check A works but check B misses newer tags. Use a repository mapping to the upstream.

## Repository mappings

A **repository mapping** sends the calls of *some repositories* to another registry and repository. It is for pull-through caches (ACR artifact cache, Harbor proxy cache) and for vendors that publish the same images elsewhere.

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
- A built-in default, `elastic`, maps `docker.elastic.co/*/*` to `docker.io/elastic/{2}`. A repository Elastic does not publish on Docker Hub ends in a "not found" error: turn the entry off or override it for that one.

> **The digests must be the same.** Check A compares the running digest with the target's. A mirror that copies manifests as they are works. A mirror that re-pushes images (`docker pull` + `docker push`, often one platform) has other digests, and check A shows **Rebuilt upstream** for every tag: do not map such a repository.

## Docker Hub limits

- **Pulls**: anonymous, 100 per hour **per source IP** (per account with credentials). A pull is a `GET` of a manifest; a `HEAD` does not count.
- **API calls** (tag lists): 1500 per minute, separately.

The dashboard's check A is a `HEAD` (free). The index is fetched (one pull) only when digests differ, and cached. In steady state it uses about no pulls.

It still matters because the limit is per IP: in a cluster the dashboard usually goes out through the same NAT as the nodes, so it shares the 100 pulls per hour with the kubelets. Putting a `docker.io` entry in the credentials moves the dashboard to an account's limit.

## Registries tested

Tested anonymously: Docker Hub, GitHub Container Registry (signature tags such as `.sig`, `.att`, `.sbom` are skipped), Quay (100 tags per page), Microsoft Container Registry, Google mirror (`mirror.gcr.io`), `registry.k8s.io`, Elastic (`docker.elastic.co`, mapped to Docker Hub by default) and NVIDIA (`nvcr.io`, public images through a repository mapping).

Tested with credentials: Azure Container Registry. An ACR **artifact cache** keeps the upstream digests, so with repository mappings its repositories show "Unchanged" and the newer tags are found upstream.

## Slow and big registries

`docker.elastic.co` takes about 14 seconds per page of 1000 tags and has more than 10000 tags (mostly SNAPSHOT builds), so a run can take minutes. The timeout is per page, so a slow list still ends, and the list is cut at `maxTagsPerRepository`: the result is **Incomplete**, not "None". Docker Hub's `elastic/elasticsearch` has the same images without SNAPSHOT tags, which is why the default `elastic` repository mapping exists.

## The page

**Tools → Image Updates** has a summary box at the top and one table below.

The **top box**:

- the summary line: images, checked, skipped, failed, pending. It always counts every image, whatever the toggles show.
- **Hide skipped** (on by default) hides images skipped by design; failed and pending stay. When off, skipped images are dimmed.
- **Updates only** (off by default) shows only images with a newer patch, minor or major tag, or a tag rebuilt upstream.
- **Check all again** re-checks every image in the next runs, after a confirmation.

The toggles are remembered in your browser.

The **table** shows image and digest, namespaces, workloads, the tag digest state, the newer tags (patch, minor, major), checked-at, and a message. With scan on demand on, **Scan newer** scans the newest newer tag (vulnerabilities only) and opens the Scan on Demand page in a new tab, which answers "does the newer tag fix anything?".

Selecting a row shows the **history of its tag** below the table: what the tag pointed to over the retained range of digest history, drawn as a runway (the same drawing as the Rebuilds widget on the Home page), with a table of the builds in which the selected image's build is marked. It is how you judge a floating tag: a tag that is "Unchanged" today may have been rebuilt many times this month. Images referenced by digest only have no tag, so no history.

The page lists only images that are in the current reports; an image kept only for its grace period is not shown.

The page can be opened for **one image**, filtered on its digest, from the Home widgets and the [Image Overview](Image-Overview). A chip in the top box shows the short digest and **Show all** removes the filter.

## The Home widget

**Image updates** lists the running images with a newer patch or minor tag, ranked by the number of **published fixes** first. A *published fix* means a fixed version is listed for the vulnerability; it does not prove the newer tag carries the fix. Scan the newer tag from the page to know.

It shows counts (newer patch, of them with a published fix, newer minor, rebuilt upstream) and a **coverage line** (checked X of Y, skipped, failed, pending), so that a zero cannot be mistaken for "not checked". The namespace and severity filters apply. See [Home Page Widgets](Home-Page-Widgets) for the widget's layout.

## API

| Endpoint | What |
|---|---|
| `GET /api/image-updates` | every image of the current context with its result |
| `GET /api/image-updates/digest/{digest}` | the images (tags) of one digest |
| `POST /api/image-updates/rebuild` | check every image again (returns 202) |
| `GET /api/home/image-updates?severities=&namespaces=&limit=` | the Home widget data |
