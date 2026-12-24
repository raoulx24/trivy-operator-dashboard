# To be tested

What is still pending, as far as the wiki work knows. Not a promise that the rest is perfect: several items were tried at different points in time, not thoroughly. The wiki page that carries the matching note is in brackets.

## Never tested
- **ADFS** sign-in guide, written blind; especially `allatclaims` (Recipes, Authentication).
- **Entra CLI scripts, bash version** (the PowerShell version was run) (Recipes).
- **Candidate Valkey ACL for 2.0**, derived from the code; run it against a restricted user and watch for `NOPERM` (Configuration Reference, History Internals).
- **Serilog file sink** through `extraEnvValues` with a mounted volume (Observability).
- **A narrower RBAC role** than the group wildcard: expected to work (Security Model).
- **Network policy and penetration test** (Security Model).
- **Entra groups overage** with the groups claim on; not applicable while it is off (OIDC and Sessions).
- **Helm install on a cluster**: only `helm lint` and `helm template` were run (Configuration Reference).

## Tried, but not thoroughly
- **Egress denied, a mirror for an external source, an outbound proxy** (`HTTPS_PROXY` / `NO_PROXY`); expected to work in theory (Air-Gapped Clusters).
- **A failing watcher** and the **Alerts page with data** (Watchers, Alerts and Settings).
- **Quiet cluster keeps watchers green** through bookmark and reconnect events (Watchers and Cache).
- **Scan On Demand pod templates** (OpenShift, mesh, dedicated nodes, mounting): partially tested (Recipes). **A dashboard restart in the middle of a scan** (Scan On Demand).
- **Result sizes** for large images: only an Elasticsearch image (721 packages, SBOM about 28 KB stored) was measured (Scan On Demand Internals).
- **Multi-context and file repository models**: both work; end of life is inferred from the code to have no subjects there, not checked (Architecture).

## Open question about behaviour
- **History CVE-changes counter**: fixed in code (new snapshots are counted, labels per image), not run. Rescan an image, same digest, after a vulnerability DB change, and compare `/metrics` before and after; a new tag does not test it (first snapshot of a digest).

## Known from code or theory only
- The names of the counters that have not been emitted yet (`image_updates` rebuilds and newer tags, `history.cve_changes`), derived from the naming rule seen on a live `/metrics`.
- Docker Hub limits (published numbers, not measured).
- What a Valkey flush does to history, fix tracking, digest lifetimes and scan results (read from the code).
- That the page's severity and namespace filter reaches Compare (read from the code).

## Product follow-ups the wiki exposed
See section 3 of `docs/work/wiki-review.md` (P1 to P13).

## Screenshots
All screenshots are placeholders; they are taken together at the end, at 1920x1080.
