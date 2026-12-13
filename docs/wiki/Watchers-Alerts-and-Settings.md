# Watchers, Alerts and Settings

> **TL;DR** Three small pages that keep the dashboard honest. **Watcher Status** shows the Kubernetes watchers that feed it (one per report kind), green, yellow or red, with the reason and what to do. **Alerts** (the bell in the top bar) appears only when something needs you, today a watcher that failed. **Settings** holds what your browser remembers: table layouts, CSV file names, which report kinds you see and how severity counts look. If a table looks odd, the fix is in Settings.

## Watcher Status

The backend does not poll the cluster. For each Trivy report kind it keeps a **watcher**: a long-lived Kubernetes *list and watch* that loads everything once, then receives changes as they happen. This page lists them.

![The Watcher Status page, all green](images/watcher-status-page.png)

*The demo's watchers; the layout is the real one.*

| Column | What it says |
|---|---|
| **k8s Object** | The report kind this watcher follows |
| **NS** | The namespace, when the watcher is per namespace. Empty for a cluster-wide one |
| **Status** | **Green**, **Yellow** or **Red** (below) |
| **Mitigation** | A plain sentence: what it is doing, or what to check |
| **Last Exception** | The error text of the last failure, when there is one |
| **Last Event** | When Kubernetes last told the watcher something (UTC, then your local time) |
| **Items** | How many objects of this kind the dashboard holds now |
| **Manage** | **Recreate Watcher** |

The search box looks in the object, the mitigation and the last exception. By default, watchers that have **never had any activity** and are green are hidden (`watchers.filterWatchersWithNoActivity`, default `true`), so a report kind you do not use does not clutter the list.

### The three colours

| Colour | Meaning | Mitigation text |
|---|---|---|
| **Green** | Loaded and following changes | *All ok* |
| **Yellow** | Not failed, but not steady either | *Throttled* (waiting for a free slot to do the first load; at most `watchers.maxConcurrentInitialLists`, default 2, run at once), *Listing* (the first load is in progress), or *Recovering* (a failure, being retried; the data is **kept** meanwhile) |
| **Red** | Failed, and the failure is not going away by itself | One of the three below |

A watcher is yellow right after start and after every re-creation, until its first load ends. On a big cluster, many yellow rows at start-up are normal, not a problem.

When it turns red, the mitigation names the HTTP status Kubernetes answered:

| Kubernetes answered | Mitigation shown | What to do |
|---|---|---|
| **401** Unauthorized | The kube config does not provide a proper token | In cluster, the service account token is rejected; with a custom kubeconfig, renew its credentials |
| **403** Forbidden | The user is not allowed to perform the watch. Check RBAC | The service account needs `get`, `list`, `watch` on the report kinds (and on namespaces, unless you set `kubernetes.namespaceList`) |
| **404** Not Found | The resource type does not exist in the cluster (is Trivy installed?) | Install Trivy Operator, or switch the report kind off in `enabledTrivyReports` |
| anything else | *Unknown mitigation* | Read **Last Exception** and the pod log |

### When does a watcher turn red?

Failures are retried with a growing delay (from 1 s, doubling, up to 60 s, with jitter, and never sooner than the server's own `Retry-After`). Then:

- **403 and 404 are red at once.** They will not fix themselves in seconds, so they are retried every 5 minutes (`permanentFailureRetrySeconds`).
- **Anything else** (network, 5xx, timeouts) turns red after **5 failures in a row**, or after failing for **5 minutes**, whichever comes first (`redAfterConsecutiveFailures`, `redAfterSeconds`).
- **A 410 Gone is not a failure.** It means Kubernetes dropped the history the watcher was following; the watcher simply lists again. A re-list that keeps hitting 410 backs off.
- **Throttling** (429) is the server asking to slow down; it is yellow, never red.

The first successful event turns the watcher green again by itself. A single skipped malformed object does not change the colour: that is a data problem, not a watcher problem.

### Recreate Watcher

**Recreate Watcher** stops the watcher and starts a new one, which lists everything again (it passes through yellow). Use it as a last resort, for example after you fixed RBAC and do not want to wait for the next retry. The dialog asks for confirmation. The action is logged as a warning in the pod log.

### The watchdog

You do not have to babysit a silent watcher. A background **watchdog** checks every minute, and recreates a green watcher that has had no event for about 12 minutes (with the chart's default watch timeout of 600 s). [Watchers and Cache](Watchers-and-Cache#the-watchdog-and-the-probes) has the rules and the health probes.

## Alerts

The **bell** in the top bar appears **only while there is at least one alert**, with a count. Click it to open the Alerts page.

Today there is **one alert source: a watcher that turned red**. Its alert reads *Watcher for <kind>, context <name> and <namespace> failed (<reason>)*, with the category *Watcher Failed* and severity **Error**. The alert **disappears by itself** as soon as that watcher has a healthy event again. A yellow, recovering watcher does not raise an alert, and does not clear an existing one.

The page is a **tree**: severity, then the issuer, then the levels below it. Every line has a count. The toolbar picks how deep the tree is unfolded. A collapsed line shows its children and their counts in one stacked view; a leaf shows the message and its category.

- The alerts are in the **memory of the pod**. A restart starts empty, and a watcher that is still red raises its alert again.
- They are pushed to the browser live (SignalR on `/alerts-hub`); no refresh is needed. Behind a proxy, the same WebSocket rules as for [Scan On Demand](Scan-On-Demand) apply.
- When [authentication](Authentication) is on, the alerts hub is protected like the rest.

> The demo has no alerts, so there is no picture of the page here.

## Settings

Settings is a page of four panels. **Everything here is stored in your browser**, per browser and per address; nothing is saved on the server. Another browser, or a private window, starts with the defaults.

![The Settings page](images/settings-page.png)

### Table States

Every table of the app remembers its **sort, filters, column widths and column order**. This panel lists the tables that have a saved state (a table appears after you have used it), with a checkbox per aspect and **Clear Selected** / **Clear All**.

> **If a table looks odd** (very narrow columns, a column in a strange place, filters you do not remember setting), clear its state here. This is also the first thing to do after an [upgrade](Upgrading), which changed a number of columns.

### CSV File Names

The Detailed pages export to CSV. The first time you export from a page, the file name is stored; here you can change it. The list is empty until you have exported something.

### Trivy Reports States

One row per report kind, with two columns:

- **Backend**: read only. Unchecked if the report kind is switched off in the chart (`enabledTrivyReports`). Nothing for it is loaded, and there is no watcher.
- **Frontend**: yours. Uncheck a kind you never use (Config Audit, for example) and its menu entries disappear from **your** browser. Press **Save**.

### Display Settings

How the **severity counts** (the coloured round tags) are drawn, with a live sample:

| Option | Effect |
|---|---|
| **All** | Every count is shown in full colour |
| **Non Null** | Counts of 0 and above are shown; missing ones are faint |
| **Non Zero** *(default)* | Counts above 0 are shown; zeros are faint |
| **Only Non Zero** | Counts above 0 are shown; zeros are hidden |

The light/dark switch is the round button at the top right of every page; it follows your system until you pick one, then remembers it.

## Log Messages and About

Two more pages in the menu:

- **Log Messages** is **the browser's own log**: errors and warnings of the frontend (a failed request, a SignalR hiccup), newest first, the last **500** only, with level, source, code and message; expanding a row shows the error, HTTP status, stack and data. **It is not the pod log**, and it is lost when you reload the page. Clear Log empties it. For the backend, read the pod log (`kubectl logs`); raise `logging.level` to `Debug` temporarily if needed.
- **About** shows the installed **version** next to the latest release on GitHub (so you can see whether an update is available), the main settings of the backend, the release notes and the credits. The latest release is checked by the **backend** every 6 hours (`gitHub.serverCheckForUpdates`, `checkForUpdatesIntervalInMinutes`). In an [air-gapped cluster](Air-Gapped-Clusters) switch it off; the version still shows, the comparison does not.

## When something is off

| Symptom | Likely cause |
|---|---|
| Home is empty, a watcher is red | See the colour table above; start with **Mitigation** |
| Everything yellow for a long time | A big cluster is still doing its first load; watch **Items** grow. If it never ends, check the pod log for the failure |
| A report kind is missing from the menu | It is off in the chart (Backend column) or hidden by you (Frontend column) |
| Odd column sizes or hidden columns | Clear that table's state in **Settings** |
| The bell shows, but a watcher looks green | The alert clears on that watcher's next healthy event; refresh the page |
| **Log Messages** is empty, but the pod has errors | It shows the browser's log only |

## See also

- [Installation](Installation): the RBAC the watchers need.
- [Browsing Reports](Browsing-Reports): the pages the watchers feed.
- [Troubleshooting](Troubleshooting).
- [Configuration Reference](Configuration-Reference): the `watchers` values.

*Read in the 2.0 code and seen on the demo: the page's columns and colours, the mitigation texts, the retry and red rules and their defaults, the recreate action, the alert's text, category and removal rule, the Settings panels and display options, the Log Messages store (500 entries, in memory) and the version check. Not run: a real failing watcher, and the alerts page with data (the demo has none). The Alerts toolbar levels and the exact wording of the tree are from the template only. Not checked: the exact set of report kinds hidden by the "no activity" filter on a live cluster.*
