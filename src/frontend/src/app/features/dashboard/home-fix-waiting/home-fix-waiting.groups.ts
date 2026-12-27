import { HomeActiveVulnerabilityDto } from '@api/models/home-active-vulnerability-dto';

// the entries of the fix waiting widget, made of the rows of the server

export type GroupBy = 'id' | 'package' | 'image';
export type SortBy = 'wait' | 'reach';

// one entry of the list: an id, a package or an image, with the rows (id, package) it is made of
export interface WaitGroup {
  // unique among the entries, the id of the timeline row: 'id:cve-2024-1', 'package:openssl', 'image:nginx:1.25'
  key: string;
  name: string;
  // the longest wait of its rows in whole days (from the oldest fix date), null when no row has a date
  days: number | null;
  oldestFixSince: string | undefined;
  ids: Set<string>;
  packages: Set<string>;
  images: Set<string>;
  namespaces: Set<string>;
  rows: HomeActiveVulnerabilityDto[];
}

// the waiting buckets, for the colors of the bars, in days: [from, to)
export interface WaitBucket {
  label: string;
  from: number;
  to: number;
  color: string;
}

const BUCKETS: WaitBucket[] = [
  {
    label: '< 7d',
    from: 0,
    to: 7,
    color: 'var(--tod-fix-waiting-age-1)',
  },
  {
    label: '7–30d',
    from: 7,
    to: 30,
    color: 'var(--tod-fix-waiting-age-2)',
  },
  {
    label: '30–90d',
    from: 30,
    to: 90,
    color: 'var(--tod-fix-waiting-age-3)',
  },
  {
    label: '≥ 90d',
    from: 90,
    to: Infinity,
    color: 'var(--tod-fix-waiting-age-4)',
  },
];

// the entries of the rows, grouped by id, package or image; todayMs: the end of the waits
export function toWaitGroups(rows: HomeActiveVulnerabilityDto[], by: GroupBy, todayMs: number): WaitGroup[] {
  const byKey = new Map<string, WaitGroup>();
  for (const row of rows) {
    const names = by === 'id' ? [row.vulnerabilityId] : by === 'package' ? [row.packageName] : row.imageNames;
    for (const name of names) {
      const key = `${by}:${name.toLowerCase()}`;
      let group = byKey.get(key);
      if (!group) {
        group = {
          key,
          name,
          days: null,
          oldestFixSince: undefined,
          ids: new Set(),
          packages: new Set(),
          images: new Set(),
          namespaces: new Set(),
          rows: [],
        };
        byKey.set(key, group);
      }

      group.rows.push(row);
      group.ids.add(row.vulnerabilityId);
      group.packages.add(row.packageName);
      row.imageNames.forEach((x) => group.images.add(x));
      row.namespaceNames.forEach((x) => group.namespaces.add(x));
      if (row.fixSince && (!group.oldestFixSince || row.fixSince < group.oldestFixSince)) {
        group.oldestFixSince = row.fixSince;
      }
    }
  }

  const groups = [...byKey.values()];
  groups.forEach((g) => (g.days = daysSince(g.oldestFixSince, todayMs)));
  return groups;
}

// wait: the longest first, the ones without a date last, then by reach; reach: the most images first, then by wait
export function sortWaitGroups(groups: WaitGroup[], by: SortBy): WaitGroup[] {
  const wait = (a: WaitGroup, b: WaitGroup) => (b.days ?? -1) - (a.days ?? -1);
  const reach = (a: WaitGroup, b: WaitGroup) => b.images.size - a.images.size;
  return [...groups].sort((a, b) => (by === 'wait' ? wait(a, b) || reach(a, b) : reach(a, b) || wait(a, b)));
}

// the lines of the popover of a bar
export function waitGroupDetails(g: WaitGroup): string[] {
  const lines: string[] = [];
  if (g.key.startsWith('id:')) {
    // a package with the version that fixes it (the same package can be in several rows: one line each)
    const fixes = [...new Set(g.rows.map((x) => `${x.packageName} → ${x.fixedVersion ?? '?'}`))];
    lines.push(...fixes.slice(0, 5));
    if (fixes.length > 5) {
      lines.push(`+${fixes.length - 5} more packages`);
    }
  } else {
    lines.push(
      `${g.ids.size} ${g.ids.size === 1 ? 'id' : 'ids'}, ${g.packages.size} ${g.packages.size === 1 ? 'package' : 'packages'}`,
    );
  }
  if (g.key.startsWith('image:')) {
    lines.push(g.name);
  }
  lines.push(`${g.images.size} ${g.images.size === 1 ? 'image' : 'images'} · ${g.namespaces.size} ns`);
  lines.push(g.oldestFixSince ? `fix known since ${g.oldestFixSince.substring(0, 10)}` : 'fix known: no date');
  return lines;
}

export function waitBucketOf(days: number): WaitBucket {
  return BUCKETS.find((b) => days >= b.from && days < b.to) ?? BUCKETS[BUCKETS.length - 1];
}

function daysSince(value: string | undefined, todayMs: number): number | null {
  return value ? Math.max(0, Math.floor((todayMs - new Date(value).getTime()) / 86_400_000)) : null;
}
