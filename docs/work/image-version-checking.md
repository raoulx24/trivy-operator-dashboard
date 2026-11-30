# Image Updates (image version checking)

Compare the images running in the cluster with their registry: is the tag still on the image that runs, and are there newer tags of the same kind? The dashboard asks the registries itself (OCI distribution API), in the background, and shows the result on the **Image Updates** page (Tools) and in the **Image updates** widget of the Home page.

## How it works

The images come from the **namespaced vulnerability reports** (the "active images"): one subject per tag of a running digest, normalized (`index.docker.io` is `docker.io`, `nginx` is `library/nginx`). Cluster vulnerability reports are ignored (they carry no digest). Old ReplicaSet revisions keep their SBOM reports but not their vulnerability reports, so they are not active images.

Two checks, per image:

1. **Tag check (check A)**: a `HEAD` of the tag's manifest gives the digest the tag points to now.
   - the running digest is that digest, or one of the platform manifests of that index (multi-arch images): **Current**
   - otherwise: **Rebuilt upstream** (the tag now points to another image; a redeploy picks it up)
   - Trivy stores the **index digest** in its reports (checked live with Docker Hub), so one `HEAD` per tag is enough; the index is fetched (`GET`, cached by digest) only when the digests differ.
2. **Newer tags (check B)**: the tag list of the repository, parsed. A tag is a **version** when it starts with an optional `v` and numbers (`1.29`, `v2.0.1`, `8.3.3-noble`); the rest is a literal suffix. Only the tags of the **same shape** count: same prefix, same number of numeric parts, same suffix (`1.29-alpine3.22-perl` compares only with `x.y-alpine3.22-perl`). The newest one is kept per level:
   - **patch**: same first two parts (only for tags with 3 or more parts)
   - **minor**: same first part, greater second
   - **major**: greater first part
   The tag list is used once and dropped; only the result is kept.

Everything is **in memory**: after a restart the registries are asked again (spread by the request budget). Nothing is persisted, so there is no "outdated since": the page and the widget show "checked at".

### States

| Tag (check A) | Meaning |
|---|---|
| Current | the tag still points to the scanned digest (see [the "latest" problem](#the-latest-problem)) |
| Rebuilt upstream | the tag points to another digest now |
| Pending | not checked yet (the request budget, or the first run) |
| Error | the registry refused or failed (401, 404, timeout, ...); the message says which |
| Not checked | see the exclusion reasons below |

| Newer tags (check B) | Meaning |
|---|---|
| Available | a newer patch, minor and/or major tag |
| None | no newer tag of the same shape |
| Incomplete | the tag list was cut at `MaxTagsPerRepository` and nothing newer was found in the part read: the registries list tags in **lexical order**, so the newer ones may be past the cut (see [slow and big registries](#slow-and-big-registries)) |
| Pending / Error | as above |

| Not checked (exclusion reason) | Meaning |
|---|---|
| Floating tag | a tag that is not a version (`latest`, `main`, `stable`, `alpine-3.23`, `2019-latest`) |
| Digest only | referenced by digest only: there is no tag to compare with |
| Registry denied / not allowed | the registry lists of the settings |

Excluded images are **shown** (page) or **counted** (widget, coverage line), but cause no registry call.

## The "latest" problem

When an image is **not pinned by digest** (`nginx:latest`, not `nginx:latest@sha256:...`), Trivy pulls the **tag** from the registry when it scans. If the tag moved since the pod started, the report describes the registry's newest image (sha_2), not the digest the workload runs (sha_1): the report's digest and vulnerabilities drift away from what is running.

So a comparison of a floating tag with the registry would compare it with **the report**, not with the pod. That is why the floating tags (every tag that is not a version, also the ones with `latest` in the suffix) are **not checked**.

The exception would be an image pinned by digest (the report is then the running image). The reports do not say whether an image was pinned (Trivy fills the tag and the digest the same way in both cases), and the dashboard does not read the pod specs, so for now no floating tag is checked.

> **Note: version tags can move too**  
> An image rebuilt for its base OS often keeps its version tag (official Docker images do it for patch tags). The same drift applies, only less often: **Current** means "the tag still points to the digest Trivy scanned", which is the running one unless Trivy re-pulled a moved tag. Check B (newer tags) is not affected.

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
| `RegistryAllowList` | empty | registries that are checked, comma delimited: exact (`myregistry.io`, `localhost:5000`) or a leading wildcard (`*.azurecr.io`). Empty: all. Docker Hub is `docker.io`. Applied to the registry **in the reports** (before the mappings) |
| `RegistryDenyList` | empty | registries that are not checked; wins over the allow list |
| `CredentialsFolder` | empty | a folder of docker config files (see [Credentials](#credentials)); empty: anonymous only |
| `RegistryMappingsFile` | empty | a json file with an `ImageUpdates:RegistryMappings` section, reloaded on change (see [Registry mappings](#registry-mappings)) |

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

The target is `host[/path prefix]`; the prefix goes before the repository (`library/nginx` → `harbor.local/v2/dockerhub-proxy/library/nginx/...`). An empty target disables a mapping. The file of `RegistryMappingsFile` is reloaded on change (in Kubernetes: `DOTNET_USE_POLLING_FILE_WATCHER=true`, and no `subPath` mount).

> **Note: proxy caches**  
> A pull-through cache may list only the tags it has cached: check A works, but check B can miss newer tags. Not fixable from the dashboard.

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
| Elastic (`docker.elastic.co`) | slow, see below |

Azure Container Registry was tried only anonymously (401, as expected without credentials). Registries with credentials (the folder above) are implemented, not tested live yet.

## Slow and big registries

`docker.elastic.co` (Elasticsearch, Kibana) needs about **14 seconds per page** of 1000 tags, and has more than 10000 tags (mostly SNAPSHOT builds). A run that reads such lists takes minutes (one took about 2.5 minutes), and:

- the timeout is **per page**, so a slow list still ends;
- the list is cut at `MaxTagsPerRepository`; the tags come in lexical order, so the newest 8.x / 9.x tags are past the cut, and the result is **Incomplete**, not "None";
- raising `MaxTagsPerRepository` reads more pages (more time, more of the request budget; on Quay, 100 tags per page, 10000 tags is already 100 requests).

## The page

**Tools → Image Updates** (only when the feature is on): a box at the top (as the scan on demand form) with a summary line (images, checked, not checked, failed, pending: the numbers in the text color, the words muted) and **Check all again** (asks every image to be checked again in the next runs, after a confirmation), and one table filling the page:

- image and digest, namespaces, workloads, the tag check (or why it is not checked), the newer tags (patch, minor, major; `incomplete`, `error`), checked at, the message;
- **Scan newer** (when scan on demand is on): scans the newest newer tag (patch, else minor, else major) on demand, vulnerabilities only, and opens the scan on demand page in a new tab. It answers "does the newer tag fix anything?".

The page is an inner join with the current reports: an image kept only for its grace period is not listed.

**Opened for one image**: `/open-trivy-rep?page=image-updates&digest=<digest>` opens the page filtered on that digest (all its tags, it is the same image); a chip in the top box, next to the summary, shows the short digest (the full one on hover) and the number of images shown, and **Show all** removes the filter (the table's own "reset filters" does not: it is not a column filter). The summary still counts every image. The rows are filtered, not copied. The Image updates widget (each image) and the Oldest running images widget (the selected image) open it this way, in a new tab.

## The Home widget

**Image updates**: the running images with a newer patch or minor tag, the ones with the most **published fixes** first. It is the first widget of the row with Oldest running images, Fix waiting time and Package hotspots (four widgets).

- an image is **a tag of a running digest**; workloads and namespaces are the digest's (as for the other image widgets);
- **published fix**: a fixed version is listed for the vulnerability (selected severities). It does not say that the newer tag carries the fix: scan the newer tag from the page to know;
- the counts: images with a newer patch, of them with a published fix, with a newer minor, rebuilt upstream;
- the **coverage line** (checked X of Y, not checked, failed, pending): without it a zero could mean "not checked";
- the namespaces and severities filters apply; the floating tags are only counted;
- each image has a button that opens the Image Updates page, **in a new tab**.

**Collapsed**: the counts, then the images with a newer patch or minor tag (up to three seen, the others scrolled to): the newer patch and minor tags, the published fixes per severity, namespaces and workloads.

**Expanded** (three columns wide, as tall as the three widgets stacked beside it):

- the counts, then a search box (image, registry, namespace);
- a table of the images with a newer patch or minor tag, or rebuilt upstream: image and registry, tag check, patch, minor, **major**, published fixes, reach (workloads / namespaces);
- the table takes the height left: a long one scrolls inside its border (the header stays), a short one has a network drawing under its border;
- at the bottom, **Show Patch / Minor / Rebuilt** (the kinds of images listed); the search and the toggles are not persisted.

**Empty states** (with an icon): "Every checked image is on its newest patch and minor tag" (the list is empty), and "No image could be checked yet" (nothing checked at all, e.g. only floating tags or denied registries): the two are not the same thing.

**Help**: besides the usual sections, its **Tricky bits** explain [the "latest" problem](#the-latest-problem) (why floating tags are not checked, and what "Current" really means).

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
- Not done (yet): the "pinned by digest" exception for floating tags (needs the pod specs), persistence and "outdated since" (a `FixedVersionHistory`-like store could be added; the data is keyed by registry, repository and tag already), insecure (HTTP) registries.
