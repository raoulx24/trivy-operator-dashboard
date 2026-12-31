# History Internals

> **Applies to 2.0.** The stored format changed in 2.0 (a one-time migration runs at the first start). Some of what the 1.9 documents said about snapshots and Redis keys is no longer true; this page follows the 2.0 code.

> **TL;DR** The dashboard watches every vulnerability report. For each image digest it keeps a **timeline of snapshots**. A snapshot is identified by the **set of (CVE id, severity) pairs** the image has, not by the full report. A scan that brings a new set makes a new snapshot; one that brings a set seen before **moves that old snapshot to the end of the timeline**; one that changes nothing only moves "last seen". Every snapshot stores what it added and dropped against its predecessor. A retention job trims the timeline. This page explains each of those steps and what they imply. The user-facing side is in [History](History).

## When history exists at all

History runs only when **all** of these hold:

- `history.enabled` is true,
- the vulnerability report kind is enabled (`enabledTrivyReports.vulnerabilityReport`),
- the dashboard uses the **default Kubernetes context**, and **not** a file repository.

Otherwise it is composed as *disabled*, with no store and no widgets. The store is a Valkey or Redis ([History](History#turning-it-on)).

## Two hashes, two meanings

Each incoming report is turned into a snapshot with two fingerprints:

| Hash | Built from | Decides |
|---|---|---|
| **CvesHash** (the snapshot's identity) | SHA-256 of the list of `CVE id\|severity`, sorted by id | *Is this a new state?* |
| **VulnerabilitiesHash** | SHA-256 of fixed version, package name, modified date and score of every finding | *Did anything else about the same state change?* |

A snapshot's key is `(image digest, CvesHash)`.

Consequences, read from the code:

- **A new snapshot needs a different set of (CVE, severity) pairs.** A CVE appearing, disappearing, or changing severity qualifies. A changed fixed version, score or modified date does not: it **updates** the snapshot that is already there.
- **The installed version is not part of either hash.** A package update that leaves the CVE ids and severities as they were is not seen as a change by itself.
- **Duplicates are not removed.** Every finding entry counts: the same CVE in two packages is two entries, and the deltas count **occurrences** of a (CVE, severity) pair (the same unit as the report pages and Trivy's own counters). The only change made to repeats of one package vulnerability is that they all get the **highest score** of the repeats, so the hash does not depend on their order or on their scores.
- **The image is keyed by digest alone.** The namespaces that run the digest are recorded **on the snapshot** (merged as they appear), so the same image in three namespaces has one history, not three. (The 1.9 layout was per namespace; see *Migration*.)

## What happens when a report arrives

Reports are processed on every *added* and *modified* event of the vulnerability report watcher (including the first listing at start-up).

```mermaid
flowchart TD
    A[Report arrives] --> B{Any snapshot<br/>for this digest?}
    B -->|no| C[Store it<br/>first snapshot, deltas 0]
    B -->|yes| D{Same CvesHash and<br/>same VulnerabilitiesHash<br/>as the latest?}
    D -->|yes| E[Only last seen and<br/>namespaces move]
    D -->|no| F{CvesHash already<br/>in the timeline?}
    F -->|no| G[New snapshot<br/>inserted by time,<br/>next one recomputed]
    F -->|yes, same place| H[Update in place,<br/>deltas recomputed]
    F -->|yes, other place| I[Moved to the end:<br/>neighbours recomputed]
```

The timeline is ordered by **last seen**, not by creation. That has a surprising and useful effect:

> **A state that comes back is not stored twice.** If an image goes A → B → A (a vulnerability disappears, then Trivy DB brings it back), the second A is the *same* snapshot as the first. It is **moved** after B, and rewritten with first seen = last seen = the new moment. The timeline reads `B, A`, not `A, B, A`.

This is by design (the comment in the code says so), and it is why the **Count** column can be smaller than the number of scans you remember.

### Deltas

When a snapshot is created, moved or updated, its **delta** is computed against its predecessor in the timeline:

- The comparison key is **(CVE id, severity, package name, installed version, target)**, with the number of times each key occurs.
- **Added** = keys only in the new snapshot. **Dropped** = keys only in the old one. Both are counted per severity, and also kept as a sorted list of (CVE, severity) with counts.
- A **severity change** is one dropped and one added, because severity is in the key.
- The **first** snapshot of a timeline has no predecessor: all its deltas are 0. A stored snapshot that **becomes** the first one (because its predecessor was deleted or moved) has its deltas reset the same way.
- The per-severity counters on the page ("+3 High, −1 Medium") are these deltas.

### Neighbours: keeping the chain consistent

Deltas describe the step *between two neighbours*, so a change in the middle of the chain changes the neighbours' deltas too.

| Event | What is recomputed |
|---|---|
| New snapshot inserted | The new one against its predecessor; its **successor** against the new one |
| Same CvesHash, same place, other content | The snapshot against its predecessor |
| Existing snapshot moved | The **old successor** against the old predecessor; the moved snapshot against its **new** predecessor; the **new successor** against the moved snapshot |

Neighbours are updated **first** and the moved snapshot **last**, so a failure halfway leaves the snapshot where it was and the retry computes everything again. A failed write is retried until it succeeds, with a growing pause (1 to 30 seconds): a report is never skipped, so a lasting store failure holds back the vulnerability reports behind it (see [Troubleshooting](Troubleshooting#when-redisvalkey-is-down)). A neighbour that cannot be read (deleted meanwhile, or corrupt) is logged and left out, and the snapshots are compared with the nearest readable one.

Examples (letters are snapshots, in order):

| Before → after | Meaning |
|---|---|
| `A B C` → `A B C D` | D is new and goes last. Only D's deltas are computed, against C. The normal case |
| `A B C D` → `A B C E D` | E is new, with an earlier last seen than D (a late report). E against C, and D against E |
| `A B C D E F` → `A C D E B F` | B reappears later, so it moves between E and F. C is recomputed against A, B against E, F against B. Rare: for example Trivy's DB rolled back |

## Metrics

A snapshot that brings a CVE change is published to a metrics processor that increments a counter:

`trivyoperatordashboard_history_cve_changes_count_cves_total`

| Label | Values |
|---|---|
| `change_type` | `added` or **`dropped`** (1.9 documents say `removed`) |
| `severity` | `critical`, `high`, `medium`, `low`, `unknown`, `none` (a vulnerability without severity) |
| `registry`, `repository`, `tag` | the image, as named by the report that brought the change |
| `resource_kind` | the kind of report, `VulnerabilityReport` |

Only values greater than 0 are recorded. See [History](History#alerting-on-new-cves) for an alert rule and [Observability](Observability) for the rest.

| Case | Counted |
|---|---|
| New snapshot (at the end, or inserted) | Yes, with its own deltas |
| Earlier CVE state that becomes the latest again | Yes |
| Neighbours whose deltas are recomputed | No |
| First snapshot of a digest | No: there is nothing to compare it with |
| Rescan without a CVE change | No |

There is no namespace label: the history is kept per image digest, so a change is counted once, wherever the image runs.

## Retention

A timed job runs every `history.retention.runIntervalInMinutes` (360 by default). **The first run is one interval after start**, not at start. Its state (last result, next run) is shown in **Data health** on Home.

```mermaid
flowchart TD
    S[Per digest] --> T{Stale and last seen<br/>older than<br/>deleteStaleImagesAfterDays?}
    T -->|yes| X[Delete the whole history]
    T -->|no| U{Snapshots newer than<br/>keepDays >= keepLast?}
    U -->|yes| V[Delete the older ones]
    U -->|no| W[Keep the newest older ones<br/>up to keepLast, delete the rest]
```

- **Per digest.** (1.9 applied retention per digest within each namespace.)
- A **stale** digest is one with no vulnerability report. It is only judged stale when **every vulnerability report watcher is green**: while one is listing or recovering, the cache may be incomplete and running images would look stale, so no stale deletion happens in that cycle.
- `keepLast` is the floor: a digest is never emptied by the age rule. It must be at least 2, so a diff is always possible. `keepDays` must be at least 1. A lower value of either stops the app at startup.
- `deleteStaleImagesAfterDays` is clamped to 0…`keepDays`. With `0`, a digest whose report is deleted and recreated by a rescan can be caught in between.
- Up to four digests are processed in parallel. When a digest ends up empty, it is removed from the digest set.
- Deleted snapshots are gone; they no longer show in charts or tables.

## Storage

All of it is in Valkey or Redis. Payloads are compressed (Brotli), and writes use transactions.

| What | Key |
|---|---|
| A snapshot | `vr:{<digest>}:<cves-hash>`, a hash with the fields `snapshot`, `metadata`, `firstSeenAt`, `lastSeenAt`, `vulnsHash`, `codec` and `cvesDeltas` (the digest's `:` becomes `_`) |
| The set of digests with history | `vr:digests` |

The braces make the digest the hash tag, so all snapshots of one digest live in one slot on a Redis/Valkey cluster.

**About the ACL.** The 1.9 documents listed a minimal ACL built on `vr:{*}:*:*`, `vr-unprocessed:{*}:*:*` and `vr:namespaces`. Those keys are not the 2.0 layout, and the 2.0 code also uses sets, sorted sets, strings, transactions and key deletion, for history and for other features that share the store. A **candidate** ACL for 2.0, derived from the code and **not tested**, is in the [Configuration Reference](Configuration-Reference#history). Until you have tried it, the safe choice is the sidecar (reachable only from inside the pod), or a Valkey dedicated to the dashboard.

> **If the store is flushed.** History, the fix tracking, the digest lifetimes and the scan results all live under their own keys in the same store, so a flush empties all of them. History then starts again from the next report, and the migration marker (`persistence:migrations`) is gone too, so the migration steps run again, on an empty store. (Not tested.)

## Migration (1.9 → 2.0)

On the first start with history enabled, a **persistence migration** (`VulnerabilityReportsHistoryV2Migration`) runs before anything else touches the store:

1. It lists the per-namespace snapshots of the old layout (`vr:namespaces` and its keys).
2. It merges them **by digest** into the new layout (`vr:{digest}:…` and `vr:digests`), without reading more than it needs. A digest already in `vr:digests` is skipped, and the output of a previous incomplete run is cleaned first, so an interrupted migration can be re-run.
3. It **keeps** the old keys and the `vr:namespaces` index, for a rollback to 1.9. 2.0 does not read or update them after this. A later release will remove them. An old snapshot that cannot be read is not migrated: the log has an error with its key, and the set `vr:migration:unreadable` lists all of them.
4. Its status (started, finished, error) is recorded, and a finished migration is never run again.

**Rolling back to 1.9** finds the history as it was before the upgrade. A second upgrade does not run the migration again, so what 1.9 recorded in between is not copied (see [Upgrading](Upgrading#rolling-back)).

### Removing the 1.9 entries

They take about as much memory as the 1.9 history did. If you are sure that you will not go back to 1.9, you can remove them by hand, once the log says that the migration completed:

```bash
valkey-cli --scan --pattern 'vr:{*}:*:*' | xargs -r valkey-cli unlink
valkey-cli unlink vr:namespaces vr:migration:unreadable
```

The 2.0 snapshots have one part less in their key (`vr:{<digest>}:<cves-hash>`), so the pattern does not match them. On a cluster, run it on every primary.

## Related timelines

Two other timelines live in the same store and feed other widgets. They are separate from snapshots:

- **Fixed version history** records, per (CVE, package), the first fixed version seen (the baseline) and every later change. A report only counts if it was modified after the last entry, so an older scan from another image, with an older Trivy DB, cannot undo a newer one. It powers *Fixes now available* and *Fix waiting time*. A housekeeping job removes pairs that no stored report references and nobody touched for 72 hours (the default grace). It waits while the vulnerability report watchers are not all green, so a pair in use is not taken for an unused one.
- **Digest lifetimes** (`digestLifetimes.retentionInDays`, 60 by default) record when each digest was first and last seen. They power *Rebuilds*, *Oldest running images* and the "Running N days" tag. The digests of the current vulnerability reports are never removed, and nothing is removed while the vulnerability report watchers are not all green.

## See also

- [History](History): the page and the settings.
- [Watchers and Cache](Watchers-and-Cache): where the events come from.
- [Upgrading](Upgrading): the 1.9 → 2.0 steps.
- [Observability](Observability): the metrics.

