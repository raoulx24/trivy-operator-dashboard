# Image Updates Internals

> **Applies to 2.0.** The feature is new in 2.0; this page follows the code of that release.

> **TL;DR** A background job wakes up every minute and works through five steps: list the active images, exclude what should not be called, call the registries for what is **due** (check A, then check B), turn the answers into one result per image, and throw away what nothing uses any more. It is **polite by design**: a request budget per run, a limit of parallel calls (also per registry), a TTL with jitter, and a back-off when a registry says 429. Everything is kept **in memory**. The user side is in [Image Updates](Image-Updates).

## One run of the job

```mermaid
flowchart TD
    A[Active images from the<br/>namespaced vulnerability reports] --> B[Exclusions: lists,<br/>digest only, pre-release]
    B --> C[Check A: HEAD of the due tags]
    C --> D[Index of a tag whose digest<br/>is not the running one]
    D --> E[Check B: tag lists of the<br/>due repositories]
    E --> F[One result per image]
    F --> G[Results, digest lifetimes,<br/>metrics; clean up]
```

The job runs every `processingIntervalInSeconds` (60). A click on **Check all again** does not call the registries itself: it makes every tag digest and tag list **due**, and the next run starts on it at once instead of waiting for the interval.

1. **Subjects.** An image (a *subject*) is a tag of a running digest, taken from the namespaced vulnerability reports of every context. A subject that disappears is kept for `subjectGraceInMinutes` (120): a report can be gone for a while during a rescan, and the results should not flicker.
2. **Exclusions.** The allow and deny lists, images referenced by digest only, and pre-releases are excluded: they are shown, but cause **no** registry call. The lists apply to the **source** registry (the one in the report); for a repository matched by a repository mapping they apply to the **target** one, so a cache you denied can still be checked upstream.
3. **Check A.** A `HEAD` of the due tags; then, once per index, the index of a tag whose digest differs from the running one.
4. **Check B.** The tag list of each due repository, only for repositories that have a tag which is a version. The newest newer tags are selected for every tag of the repository, and **the list is dropped** (only the result is kept).
5. **Results.** One result per subject goes to the processors: the in-memory results that the API reads, the digest lifetimes (they record the builds of a tag, see [History Internals](History-Internals#related-timelines)) and the metrics. Registry data that no subject uses any more is removed from every cache.

## Check A: what the answer means

The registry is asked for the manifest of the tag with `HEAD`, accepting OCI and Docker manifests and indexes. The answer's `Docker-Content-Digest` header is the digest the tag points to. A registry that does not send it on `HEAD` is asked with `GET`, and the digest is the SHA-256 of the manifest bytes.

| Situation | Result |
|---|---|
| No answer yet | **Pending** |
| Never fetched successfully | **Error** |
| The tag's digest is the running digest | **Current** (shown *Unchanged*) |
| The tag points to a single manifest, and it is not the running digest | **Moved** (*Rebuilt upstream*) |
| The tag points to an **index** (multi-arch) | The index is fetched once (and cached). The running digest is one of its platform manifests: **Current**. Otherwise **Moved**. While the index is not fetched: **Pending** |
| A refetch fails | The previous digest is **kept** and the error is added, so the result may be stale; its *checked at* is not updated |

Two details worth knowing:

- Trivy reports the **index** digest for multi-arch images (checked during the design on `nginx:latest` and `rabbitmq:latest` scanned on demand, not re-checked now), so the common case is the first row and the index is only a fallback.
- The attestation manifests inside an index (the `attestation-manifest` entries and the `unknown` platform) are not counted as platform children.

### Floating tags

A tag **that is not a version** goes through check A only, every `floatingTagDigestTtlInMinutes` (60), and never through check B. The reasoning is in the [user page](Image-Updates#the-latest-problem): the report may describe the registry's image, not the running one.

## Check B: tags, shapes and levels

### What a version is

A tag is split into an optional `v` prefix, a numeric core and a literal suffix:

| Tag | Prefix | Core | Suffix |
|---|---|---|---|
| `1.29-alpine3.22-perl` | | 1.29 | `-alpine3.22-perl` |
| `v2.0.1` | `v` | 2.0.1 | |
| `8.3.3-noble` | | 8.3.3 | `-noble` |

Not versions: tags without a leading number (`latest`, `sha-abc`, `sha256-<hex>.sig`), tags whose **suffix contains "latest"** (`2019-latest`: it moves like `latest` does), tags with more than 8 numeric parts, and tags with a number too big for a 64-bit integer (a timestamp with nanoseconds). The core is greedy, so it takes **all** the leading numbers.

Two tags are comparable only with the **same shape**: same prefix, same number of numeric parts, same suffix. Within the same shape, the comparison is by the numbers, left to right.

### Levels

For each tag of the same shape that is newer than the running one, the **newest** of each level is kept:

| Level | Condition |
|---|---|
| **major** | The first number is greater |
| **minor** | The first number is the same, the second is greater (needs 2+ numbers) |
| **patch** | The first two numbers are the same, a later one is greater (needs 3+ numbers) |

So a tag with two numbers (`1.29`) can have a minor and a major, never a patch, and a one-number tag only a major.

### Pre-release and revision suffixes

The suffix is split on `- . _ +`. If any segment is one of `alpha, beta, rc, preview, pre, dev, snapshot, nightly, canary` (any case, optionally followed by digits), the tag is a **pre-release** and the image is excluded. Examples from the code comments: `10.6.0-alpha.42`, `10.5.0-beta.1-21`, `8.0.0-e2ce6361-SNAPSHOT`. A bare number (`0.2.1-10`) and a distro (`8.3.17-noble`, `1.29-alpine`) are not pre-releases.

### The tag list

Tags are read with `GET /v2/<repo>/tags/list?n=1000`, following the `Link: rel="next"` header (a next page on **another host** is not followed). The timeout is **per page**. Reading stops at `maxTagsPerRepository` and the list is marked **truncated**: if nothing newer was found in the part read, the state is **Incomplete**, not "none", because registries list tags in lexical order and newer ones may lie past the cut. If a refetch fails, the previous newer tags are kept and the error is added.

## Pacing

Every cached answer has a **next fetch** time: the TTL after a success, **with ±10 % jitter**, so the answers do not all expire together. After a failure it is `errorTtlInMinutes` (30), or the registry's `Retry-After` when it sent one.

| Value | Default | What it limits |
|---|---|---|
| `processingIntervalInSeconds` | 60 | How often the job wakes up |
| `tagDigestTtlInMinutes` | 360 | Life of a check A answer |
| `floatingTagDigestTtlInMinutes` | 60 | The same, for tags that are not versions |
| `tagListTtlInMinutes` | 1440 | Life of a tag list (check B) |
| `errorTtlInMinutes` | 30 | When a failed call is tried again |
| `requestTimeoutInSeconds` | 30 | One request; each page of a tag list is one |
| `maxConcurrentRequests` | 4 | Requests in parallel |
| `maxConcurrentRequestsPerRegistry` | 2 | Requests in parallel to one API host |
| `maxTagsPerRepository` | 10000 | Tags read per repository |
| `maxRequestsPerTick` | 200 | Requests **started** per run. Tag checks go first, then indexes, then tag lists. A tag list counts its pages; token requests are not counted |
| `subjectGraceInMinutes` | 120 | How long an image no longer in the reports is kept |

Consequences:

- When the budget runs out, what is left stays **due** and goes in the next run, **oldest first**. Calls already in flight may overshoot the budget a little.
- A host that answers 429 is skipped until its `Retry-After` (or the error TTL).
- Failures are logged **once per host per run**, with a sample message.
- After a restart nothing is cached, so every image is *Pending* and the first minutes are spent on the budget. With a lot of images, the table fills in over several runs: 200 requests per minute is the ceiling.
- **A change of the mappings** (the ConfigMap is reloaded on change) drops all registry data, because it came from other endpoints; the images are checked again within the budget.

## Talking to registries

- **HTTPS only**, and the certificate must be trusted by the dashboard's trust store. The HTTP connection is renewed every 15 minutes (DNS changes).
- **Authentication.** A request goes out with a cached bearer token if there is one. On a `401` the `WWW-Authenticate` challenge is answered **once**: *Bearer* gets a token from the realm (anonymous, or with the credential's username and password, or with an identity token through a refresh-token `POST`; the realm must be `https`); *Basic* uses the credential. Then the request is retried. A registry token from the credentials is used as is.
- **Endpoints.** A repository mapping comes first (the most specific matching entry; a mapped repository is not mapped again), then a registry mapping (exact registry name, case insensitive, `index.docker.io` read as `docker.io`). Docker Hub is served by `registry-1.docker.io`.
- Credentials and tokens are never logged.

## Registries tested

Anonymously: Docker Hub, GitHub Container Registry (signature tags such as `.sig`, `.att`, `.sbom` are skipped), Quay (100 tags per page), Microsoft Container Registry, Google mirror (`mirror.gcr.io`), `registry.k8s.io`, Elastic (`docker.elastic.co`, mapped to Docker Hub by default) and NVIDIA (`nvcr.io`, public images through a repository mapping).

With credentials: Azure Container Registry. An ACR **artifact cache** keeps the upstream digests, so with repository mappings its repositories show *Unchanged* and the newer tags are found upstream.

Registries not on this list may work; they were not tried.

## Slow and big registries

`docker.elastic.co` takes about 14 seconds per page of 1000 tags and has more than 10000 tags (mostly SNAPSHOT builds), so one run on it can take minutes, and the list is cut at the cap. The result is **Incomplete**, not "none". Docker Hub's `elastic/elasticsearch` has the same images without the SNAPSHOT tags, which is why the default `elastic` repository mapping exists. The timeout is per page, so a slow list still ends.

## API and metrics

| Endpoint | What |
|---|---|
| `GET /api/image-updates` | Every image of the current context with its result |
| `GET /api/image-updates/digest/{digest}` | The images (tags) of one digest |
| `GET /api/image-updates/tag-builds?registry=&repository=&tag=` | The builds of one tag (the history under the table; needs the digest lifetimes) |
| `POST /api/image-updates/rebuild` | Check every image again (returns 202) |
| `GET /api/home/image-updates?severities=&namespaces=&limit=` | The Home widget data |

The query joins the results with the **current** reports: an image kept only for its grace period is not returned.

Two counters, recorded when a result changes between runs:

- **rebuilds**: a tag whose upstream digest changed (label `registry`);
- **newer tags**: a newer tag appeared for a running tag (labels `registry` and `kind` = `patch`, `minor` or `major`).

The code names them `image_updates.rebuilds.count` and `image_updates.newer_tags.count` (unit *tags*). The exported Prometheus names follow the same pattern as the history counter (prefix, underscores, `_total`); I did not look at them on a running `/metrics`. See [Observability](Observability).

## What this design does not do

- **No history.** Results are not stored, so there is no "outdated since"; the *Rebuilds* columns come from the digest lifetimes, which are a separate store.
- **No pod reads.** The dashboard cannot tell a pinned image from an unpinned one, and never reads workloads' pull secrets.
- **No signature or provenance checks.** Only digests and tag names.
- **Nothing for tags that are not versions beyond check A.**

## See also

- [Image Updates](Image-Updates): the page, the settings, the mappings.
- [History Internals](History-Internals#related-timelines): the digest lifetimes behind *Rebuilds*.
- [Scan on Demand](Scan-On-Demand): *Scan newer*.
- [Observability](Observability).

*Read in the 2.0 code: the job's steps and their order, the budget, concurrency, jitter and back-off rules, the resolver's table for check A, the tag parser, the level rules, the registry client (HEAD with GET fallback, challenge handling, paging), the endpoint resolution, the API routes and the counters. Taken over from the earlier page, not re-checked: the registries tested and the Elastic figures. Not run: a tick against a real registry, and the exported metric names.*
