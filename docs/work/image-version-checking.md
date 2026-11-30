# Image Updates (image version checking)

Compare the images running in the cluster with their registry: is the tag still on the image that runs, and are there newer tags of the same kind? The dashboard asks the registries itself (OCI distribution API), in the background, and shows the result on the **Image Updates** page (Tools) and in the **Image updates** widget of the Home page.

## How it works

The images come from the **namespaced vulnerability reports** (the "active images"): one subject per tag of a running digest, normalized (`index.docker.io` is `docker.io`, `nginx` is `library/nginx`). Cluster vulnerability reports are ignored (they carry no digest). Old ReplicaSet revisions keep their SBOM reports but not their vulnerability reports, so they are not active images.

Two checks, per image:

1. **Tag check (check A)**: a `HEAD` of the tag's manifest gives the digest the tag points to now.
   - the running digest is that digest, or one of the platform manifests of that index (multi-arch images): **Unchanged** (`Current` in the API)
   - otherwise: **Rebuilt upstream** (the tag now points to another image; a redeploy picks it up)
   - Trivy stores the **index digest** in its reports (checked live with Docker Hub), so one `HEAD` per tag is enough; the index is fetched (`GET`, cached by digest) only when the digests differ.
2. **Newer tags (check B)**: the tag list of the repository, parsed. A tag is a **version** when it starts with an optional `v` and numbers (`1.29`, `v2.0.1`, `8.3.3-noble`); the rest is a literal suffix. Only the tags of the **same shape** count: same prefix, same number of numeric parts, same suffix (`1.29-alpine3.22-perl` compares only with `x.y-alpine3.22-perl`). The newest one is kept per level:
   - **patch**: same first two parts (only for tags with 3 or more parts)
   - **minor**: same first part, greater second
   - **major**: greater first part
   The tag list is used once and dropped; only the result is kept.

Everything is **in memory**: after a restart the registries are asked again (spread by the request budget). Nothing is persisted, so there is no "outdated since": the page and the widget show "checked at".

### States

| Tag digest (check A) | Meaning |
|---|---|
| Unchanged | the tag still points to the scanned digest (see [the "latest" problem](#the-latest-problem)) |
| Rebuilt upstream | the tag points to another digest now |
| Pending | not checked yet (the request budget, or the first run) |
| Error | the registry refused or failed (401, 404, timeout, ...); the message says which |
| Skipped | not checked by design: see the exclusion reasons below |

| Newer tags (check B) | Meaning |
|---|---|
| Available | a newer patch, minor and/or major tag |
| None | no newer tag of the same shape |
| Incomplete | the tag list was cut at `MaxTagsPerRepository` and nothing newer was found in the part read: the registries list tags in **lexical order**, so the newer ones may be past the cut (see [slow and big registries](#slow-and-big-registries)) |
| Pending / Error | as above |

| Skipped (exclusion reason) | Meaning |
|---|---|
| Floating tag | a tag that is not a version (`latest`, `main`, `stable`, `alpine-3.23`, `2019-latest`) |
| Pre-release | a version whose suffix has a pre-release segment (see below) |
| Digest only | referenced by digest only: there is no tag to compare with |
| Registry denied / not allowed | the registry lists of the settings |

Skipped images are **shown** (page: dimmed, or hidden by "Hide skipped") or **counted** (widget, coverage line), but cause no registry call. In the API they are `status: Excluded` with an `exclusionReason`.

**Pre-release**: the suffix is split on `-`, `.`, `_` and `+`; a segment that is one of `alpha`, `beta`, `rc`, `preview`, `pre`, `dev`, `snapshot`, `nightly`, `canary` (any case), optionally followed by digits (`rc1`, `beta2`), makes the tag a pre-release (a fixed list). Such a suffix is never shared by a newer tag (`10.6.0-alpha.42` only compares with `x.y.z-alpha.42`), so a check would always say "none newer": they are not checked. Pre-release tags are not compared with release tags either (semver ordering is not implemented).

| Tag | Pre-release |
|---|---|
| `10.6.0-alpha.42`, `10.5.0-beta.1-21`, `2.0.0-rc1`, `8.0.0-e2ce6361-SNAPSHOT` | yes |
| `8.3.17-noble`, `v7.15.6-alpine`, `4.2.3-4.1.3-ubuntu22.04`, `7.2.0-v18` | no (a distro or a variant) |
| `0.2.1-10`, `7.14.1-4` | no: a bare number is a build revision; still checked, against the tags with the same revision only, so it mostly shows "none newer" |

## The "latest" problem

When an image is **not pinned by digest** (`nginx:latest`, not `nginx:latest@sha256:...`), Trivy pulls the **tag** from the registry when it scans. If the tag moved since the pod started, the report describes the registry's newest image (sha_2), not the digest the workload runs (sha_1): the report's digest and vulnerabilities drift away from what is running.

So a comparison of a floating tag with the registry would compare it with **the report**, not with the pod. That is why the floating tags (every tag that is not a version, also the ones with `latest` in the suffix) are **not checked**.

The exception would be an image pinned by digest (the report is then the running image). The reports do not say whether an image was pinned (Trivy fills the tag and the digest the same way in both cases), and the dashboard does not read the pod specs, so for now no floating tag is checked.

> **Note: version tags can move too**  
> An image rebuilt for its base OS often keeps its version tag (official Docker images do it for patch tags). The same drift applies, only less often: **Unchanged** means "the tag still points to the digest Trivy scanned" (not "the version is the newest"), which is the running one unless Trivy re-pulled a moved tag. Check B (newer tags) is not affected.

## Requirements

- **Vulnerability reports enabled and watched**: the default context, no file repository (as for the CVE enrichment). Otherwise the feature is off and `/api/backend-settings` says `isImageUpdatesEnabled: false`.
- **Outbound HTTPS** from the dashboard to the registries (and to their token services, e.g. `auth.docker.io`).
- **A trust store with the registries' CAs**: internal registries with a private CA need the CA in the image or mounted into it. HTTP-only registries are not supported.
- Nothing in the cluster: no RBAC, no secret read. The dashboard never reads the workloads' `imagePullSecrets`.

## Settings

All in the `ImageUpdates` section (environment variables: `IMAGEUPDATES__<NAME>`, e.g. `IMAGEUPDATES__ENABLED`).

| Setting | Default | Description |
|---|---|---|
| `Enabled` | `true` | turns the feature on |
| `ProcessingIntervalInSeconds` | `60` | how often the background job runs |
| `TagDigestTtlInMinutes` | `360` | how long a tag check is kept (±10% jitter, so the checks spread out) |
| `TagListTtlInMinutes` | `1440` | how long a tag list result is kept (±10% jitter) |
| `ErrorTtlInMinutes` | `30` | when a failed call is retried (unless the registry sent `Retry-After`) |
| `RequestTimeoutInSeconds` | `30` | per request; each page of a tag list is a request |
| `MaxConcurrentRequests` | `4` | registry requests at the same time |
| `MaxConcurrentRequestsPerRegistry` | `2` | per API host |
| `MaxTagsPerRepository` | `10000` | tags read per repository; past it the list is "truncated" (see Incomplete) |
| `MaxRequestsPerTick` | `200` | requests started per run (a tag list counts its pages; token requests are not counted); the rest waits for the next run. Tag checks go first, then the indexes, then the tag lists |
| `SubjectGraceInMinutes` | `120` | how long the registry data of an image no longer in the reports is kept (a report can be gone for a while during a rescan) |
| `RegistryAllowList` | empty | registries that are checked, comma delimited: exact (`myregistry.io`, `localhost:5000`) or a leading wildcard (`*.azurecr.io`). Empty: all. Docker Hub is `docker.io`. Applied to the registry **in the reports** (before the mappings), except for a repository with a [repository mapping](#repository-mappings): to its target registry |
| `RegistryDenyList` | empty | registries that are not checked; wins over the allow list |
| `CredentialsFolder` | empty | a folder of docker config files (see [Credentials](#credentials)); empty: anonymous only |
| `MappingsFile` | empty | a json file with `ImageUpdates:RegistryMappings` and / or `ImageUpdates:RepositoryMappings` sections, reloaded on change (see [Registry mappings](#registry-mappings)) |
| `RepositoryMappings` | `elastic` | repositories checked at another registry (see [Repository mappings](#repository-mappings)) |

The registry lists follow the same rules as the ones of scan on demand, but they are separate settings: scan on demand says what may be **pulled**, this says what the dashboard may **call**.

A rate limited registry (429) is skipped until its `Retry-After` (or the error TTL). Failures are logged once per registry per run, with one sample message.

## Credentials

Anonymous by default. For private registries, put one or more **docker config files** in a folder and set `CredentialsFolder`:

- every top-level file of the folder is read, as `{"auths": {...}}` (`.dockerconfigjson`) or the legacy `.dockercfg` form; the entries starting with `..` (Kubernetes' `..data`) are skipped, `.dockerconfigjson` itself is read;
- the folder is read again every 60 seconds (polling: mounted secrets change by a symlink swap, which file watchers miss), so a rotated secret is picked up;
- a file that cannot be read or parsed keeps its previous entries (a warning is logged once);
- an entry has `auth` (base64 `user:password`) or `username`/`password`, `identitytoken` (OAuth refresh token) or `registrytoken` (a bearer token, used as is);
- matching follows the kubelet: the scheme and a trailing `/v1/` or `/v2/` are ignored, `index.docker.io` and `registry-1.docker.io` are `docker.io`; host exact or with `*` per label (`*.azurecr.io`), same port, and the key's path a prefix of the repository; the most specific key wins; the same key in two files: the later file (by name) wins, with a warning.

The credentials are matched on the **target** registry (after the mappings). They are never logged: the logs show `file:key` only.

**Several secrets in one folder**: Kubernetes cannot mount two secrets in the same directory; use a projected volume with distinct paths:

```yaml
volumes:
  - name: registry-credentials
    projected:
      sources:
        - secret:
            name: ghcr-pull
            items:
              - key: .dockerconfigjson
                path: ghcr.json
        - secret:
            name: acr-pull
            items:
              - key: .dockerconfigjson
                path: acr.json
```

Do not mount it with `subPath`: Kubernetes never updates a `subPath` mount, so a rotated secret would not be seen.

**AWS ECR**: its tokens expire after 12 hours. Keep the secret fresh with something outside the dashboard (e.g. a CronJob that writes `aws ecr get-login-password` into the secret); the folder polling picks up the new token.

## Registry mappings

When the nodes pull through a mirror or a proxy (containerd mirrors, a Harbor proxy cache), the pods say `docker.io` but the dashboard may not reach Docker Hub. A mapping sends the calls of a registry elsewhere:

```json
{
  "ImageUpdates": {
    "RegistryMappings": {
      "docker.io": "harbor.local/dockerhub-proxy",
      "ghcr.io": "mirror.local"
    }
  }
}
```

The target is `host[/path prefix]`; the prefix goes before the repository (`library/nginx` → `harbor.local/v2/dockerhub-proxy/library/nginx/...`). An empty target disables a mapping. The file of `MappingsFile` is reloaded on change (in Kubernetes: `DOTNET_USE_POLLING_FILE_WATCHER=true`, and no `subPath` mount).

> **Note: proxy caches**  
> A pull-through cache may list only the tags it has cached: check A works, but check B misses the newer tags. Map such repositories to their upstream with a [repository mapping](#repository-mappings).

## Repository mappings

A repository mapping sends the calls of **some repositories** to another registry and repository. It is for:

- **pull-through caches** (ACR artifact cache, Harbor proxy cache): the cache lists only the tags it has pulled, so the newer tags are never seen there. E.g. an ACR cache rule `rabbitmq` ← `docker.io/library/rabbitmq`;
- **vendors that publish the same images elsewhere**: `docker.elastic.co` also publishes on Docker Hub (`elastic/*`), with the same digests and without the SNAPSHOT tags (see [Slow and big registries](#slow-and-big-registries)).

```json
{
  "ImageUpdates": {
    "RepositoryMappings": {
      "elastic": { "Source": "docker.elastic.co/*/*", "Target": "docker.io/elastic/{2}" },
      "rabbitmq-cache": { "Source": "myregistry.azurecr.io/rabbitmq", "Target": "docker.io/library/rabbitmq" },
      "acr-mirror": { "Source": "myregistry.azurecr.io/mirror/**", "Target": "docker.io/{1}" }
    }
  }
}
```

- **Source**: `registry/path`. Each path segment is literal or `*` (exactly one segment); a last `**` matches the rest (one or more segments). The registry is literal.
- **Target**: `registry/path`; `{1}`, `{2}`... are the wildcards of the source, in order. Docker Hub is normalized as everywhere: `docker.io/rabbitmq` is `docker.io/library/rabbitmq`.
- Several entries match: the one with the **most literal segments** wins, then the longest source. A repository mapped this way is not mapped again by `RegistryMappings`.
- The entries are **named** (not a list), so a file (`MappingsFile`) can override or add one entry; an entry with an empty source and target is off (e.g. `"elastic": { "Source": "", "Target": "" }` turns the default off). An unusable entry is skipped, with a warning; the entries in use are logged at startup and on change. The `MappingsFile` itself is logged when it is loaded (or not found) at startup and when it is reloaded with another content or removed (a reload with the same content, file watchers often fire twice, is logged at debug only).
- The **registry lists** apply to the **target** registry of a mapped repository: a cached repository of a denied registry (e.g. your ACR) is checked upstream, the other repositories of that registry stay denied. The **credentials** are matched on the target too.
- When the mappings change, the registry data fetched with the old ones is dropped and fetched again (within the request budget), so nothing from the old target is kept up to its TTL.

**Default**: `elastic` (`docker.elastic.co/*/*` → `docker.io/elastic/{2}`: `elasticsearch/elasticsearch` → `elastic/elasticsearch`, `beats/filebeat` → `elastic/filebeat`). A repository Elastic does not publish on Docker Hub ends in an error (not found); turn the entry off or override it for that one.

> **The digests must be the same**  
> Check A compares the running digest with the target's. A mirror that copies the manifests as they are works: Elastic's Docker Hub images (checked live for two tags of Elasticsearch); ACR artifact cache (checked live, 24 cached images); ACR import and Harbor proxy cache should too (not checked live: "Unchanged" on a tag that did not move confirms it). A mirror that re-pushes the images (`docker pull` + `docker push`, often one platform only) has other digests, and check A shows **Rebuilt upstream** for every tag: do not map such a repository (check B alone is not supported).

## Docker Hub limits

Docker Hub has two limits (seen live in its `ratelimit-*` headers):

- **pulls**: anonymous, **100 per hour per source IP** (with credentials, per account). A pull is a `GET` of a manifest; a `HEAD` does not count (three `HEAD`s left `ratelimit-remaining` at 100), neither do blobs;
- **API calls** (tag lists): 1500 per minute, separately.

The dashboard: check A is a `HEAD` (free); the index is fetched (`GET`, one pull) only when the digests differ, and cached by digest; tag lists count only as API calls. In steady state it uses about no pulls; each image rebuilt upstream costs one pull, once.

Why it matters anyway: the limit is **per IP**. In a cluster the dashboard usually goes out through the same NAT as the nodes, so it shares the 100 pulls per hour with the kubelets pulling from Docker Hub anonymously; used up, the nodes get `toomanyrequests` and the pods `ImagePullBackOff`. A `docker.io` entry in the [credentials](#credentials) moves the dashboard to an account's limit. A 429 makes the dashboard skip Docker Hub until its `Retry-After`.

## Registries tested ("supported")

Tested live, anonymous:

| Registry | Notes |
|---|---|
| Docker Hub (`docker.io` → `registry-1.docker.io`) | 1000 tags per page; `HEAD` does not count against the anonymous pull limit (seen in the `ratelimit-remaining` header); tag lists have their own limit |
| GitHub Container Registry (`ghcr.io`) | signature tags (`sha256-<hex>.sig`, `.att`, `.sbom`) are skipped (not versions) |
| Quay (`quay.io`) | **100 tags per page**, whatever is asked |
| Microsoft Container Registry (`mcr.microsoft.com`) | |
| Google mirror (`mirror.gcr.io`) | |
| Kubernetes registry (`registry.k8s.io`) | |
| Elastic (`docker.elastic.co`) | slow, see below; mapped to Docker Hub by default |
| NVIDIA (`nvcr.io`) | public images anonymously (through a repository mapping) |

Tested live with credentials: **Azure Container Registry** (a docker config file with `username` / `password`): manifests and tag lists. An ACR **artifact cache** (cache rules) keeps the upstream digests: mapped to their upstreams (Docker Hub, Quay, `registry.k8s.io`, `nvcr.io`), its repositories show "Unchanged", and the newer tags the cache does not have are found upstream.

## Slow and big registries

`docker.elastic.co` (Elasticsearch, Kibana) needs about **14 seconds per page** of 1000 tags, and has more than 10000 tags (mostly SNAPSHOT builds). A run that reads such lists takes minutes (one took about 2.5 minutes), and:

- the timeout is **per page**, so a slow list still ends;
- the list is cut at `MaxTagsPerRepository`; the tags come in lexical order, so the newest 8.x / 9.x tags are past the cut, and the result is **Incomplete**, not "None";
- raising `MaxTagsPerRepository` reads more pages (more time, more of the request budget; on Quay, 100 tags per page, 10000 tags is already 100 requests).

Measured later: `elasticsearch/elasticsearch` has more than 15000 tags for 8.x alone (15 pages of about 16 seconds), of which 116 are releases. The registry honors `last=` (the tags after a given one), but that does not help much: the minor level needs all of 8.x, and the major level has no bound. Docker Hub's `elastic/elasticsearch` has the same images (same digests) and no SNAPSHOT tags: 1260 tags, 2 pages, 3 seconds. Hence the default `elastic` [repository mapping](#repository-mappings): with it the Elastic images are complete, not Incomplete.

## The page

**Tools → Image Updates** (only when the feature is on): a box at the top (as the scan on demand form), then one table filling the page.

The **top box**:

- the **summary line**: images, checked, skipped, failed, pending (the numbers in the text color, the words muted); it always counts every image, whatever the toggles and the digest filter show;
- two **toggles**, kept in the local storage (`imageUpdates.hideSkipped`, `imageUpdates.updatesOnly`):
  - **Hide skipped** (on by default): hides the images skipped by design (floating tags, pre-releases, digest only, the registries excluded by the settings), which can show no update; the failed and pending checks stay. When it is off, the skipped images are **dimmed** (the table's `rowDimmer`);
  - **Updates only** (off by default): only the images with something to update: a newer patch, minor or major tag, or the tag **rebuilt upstream**;
  - both are off while the page is opened for a digest (that image may be one they hide; not saved), and back to the saved values on **Show all**;
- **Check all again**: every image is checked again in the next runs (after a confirmation).

The **table**:

- image and digest, namespaces, workloads, the **tag digest** (Unchanged, Rebuilt upstream, Error, Pending, or why it is skipped), the newer tags (patch, minor, major; `incomplete`, `error`), checked at, the message;
- **Scan newer** (when scan on demand is on): scans the newest newer tag (patch, else minor, else major) on demand, vulnerabilities only, and opens the scan on demand page in a new tab. It answers "does the newer tag fix anything?".

The page is an inner join with the current reports: an image kept only for its grace period is not listed.

**Opened for one image**: `/open-trivy-rep?page=image-updates&digest=<digest>` opens the page filtered on that digest (all its tags, it is the same image); a chip in the top box, next to the summary, shows the short digest (the full one on hover) and the number of images shown, and **Show all** removes the filter (the table's own "reset filters" does not: it is not a column filter). The summary still counts every image. The rows are filtered, not copied. The Image updates widget (each image) and the Oldest running images widget (the selected image) open it this way, in a new tab.

## The Home widget

**Image updates**: the running images with a newer patch or minor tag, the ones with the most **published fixes** first. It is the first widget of the row with Oldest running images, Fix waiting time and Package hotspots (four widgets).

- an image is **a tag of a running digest**; workloads and namespaces are the digest's (as for the other image widgets);
- **published fix**: a fixed version is listed for the vulnerability (selected severities). It does not say that the newer tag carries the fix: scan the newer tag from the page to know;
- the counts: images with a newer patch, of them with a published fix, with a newer minor, rebuilt upstream;
- the **coverage line** (checked X of Y, skipped, failed, pending): without it a zero could mean "not checked";
- the namespaces and severities filters apply; the skipped images (floating tags, pre-releases, ...) are only counted;
- each image has a button that opens the Image Updates page, **in a new tab**.

**Collapsed**: the counts, then the images with a newer patch or minor tag (up to three seen, the others scrolled to): the newer patch and minor tags, the published fixes per severity, namespaces and workloads.

**Expanded** (three columns wide, as tall as the three widgets stacked beside it):

- the counts, then a search box (image, registry, namespace);
- a table of the images with a newer patch or minor tag, or rebuilt upstream: image and registry, tag digest (unchanged or rebuilt upstream), the **versions** (current, patch, minor, major: four equal columns, the current one muted), published fixes, the **reach** (namespace names, workloads count); versions and reach are grouped columns;
- the table takes the height left: a long one scrolls inside its border (the header stays), a short one has a network drawing under its border;
- at the bottom, **Show Patch / Minor / Rebuilt** (the kinds of images listed); the search and the toggles are not persisted.

**Empty states** (with an icon): "Every checked image is on its newest patch and minor tag" (the list is empty), and "No image could be checked yet" (nothing checked at all, e.g. only skipped images: floating tags, pre-releases, denied registries): the two are not the same thing.

**Help**: besides the usual sections (they also say why pre-releases are skipped), its **Tricky bits** explain [the "latest" problem](#the-latest-problem) (why floating tags are not checked, and what a tag digest "Unchanged" really means).

## API

| Endpoint | What |
|---|---|
| `GET /api/image-updates` | every image of the current context with its result (namespaces and workloads per tag) |
| `GET /api/image-updates/digest/{digest}` | the images (tags) of one digest |
| `POST /api/image-updates/rebuild` | check every image again (202) |
| `GET /api/home/image-updates?severities=&namespaces=&limit=` | the widget: counts, coverage and the ranked images, joined with the vulnerabilities |

The enums of `/api/image-updates` are numbers (as for the other endpoints); the Home endpoint uses names.

## Developer notes

- A new **required** field in `BackendSettingsDto` (here `isImageUpdatesEnabled`) breaks the frontend build until it is added to the two literals of `main-app-init.service.ts` (the initial value and the merge).
- After a backend API change: `npm run update-endpoints:local` (the backend must run the new build) and `npm run prebuild`.
- The enums of `/api/image-updates` are numbers, and the page maps them by number (`image-updates.constants.ts`): add new values **at the end** (as `ImageExclusionReason.PreRelease`, 4), never in between.
- The pre-release words are a fixed list (`TagVersion.PreReleaseRegex`); a build revision (`0.2.1-10`) is not a pre-release.
- Not done (yet): the "pinned by digest" exception for floating tags (needs the pod specs), persistence and "outdated since" (a `FixedVersionHistory`-like store could be added; the data is keyed by registry, repository and tag already), insecure (HTTP) registries, pre-release ordering (semver: `10.6.0-alpha.42` < `10.6.0`), "check B only" mappings (for mirrors that re-push the images with other digests), `last=` on tag lists (start after the running version: fewer pages, but only the patch level gains).
