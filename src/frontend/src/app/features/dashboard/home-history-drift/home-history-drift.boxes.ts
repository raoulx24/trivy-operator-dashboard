import { HomeHistoryDriftNormalizedDto } from '@api/models/home-history-drift-normalized-dto';
import { HomeHistoryDriftNormalizedImageDto } from '@api/models/home-history-drift-normalized-image-dto';
import { HomePivotPairDto } from '@api/models/home-pivot-pair-dto';

import { DayGroup, NamespacesFooter, groupByDay, pairKey } from '../home-pivot/home-pivot.types';

// the rows of the history drift widget, and its boxes made of them

// one image (digest): the pairs that were added to it, by day
export interface ImageBox extends NamespacesFooter {
  digest: string;
  // repository:tag
  name: string;
  repository: string;
  tag: string;
  registry: string;
  rows: ImageBoxRow[];
  // the rows by day, the most recent first
  days: DayGroup<ImageBoxRow>[];
}

export interface ImageBoxRow {
  // day and pair (the box is the digest)
  key: string;
  pairKey: string;
  day: string;
  vulnerabilityId: string;
  severityId: number;
  isKnownExploited: boolean;
  // the occurrences (package, version, target) of the pair in this digest on this day: the sum of its history entries
  count: number;
}

// one pair (vulnerability id, severity): the history entries it was added in (an image with its cves hash), by day
export interface PairBox extends NamespacesFooter {
  key: string;
  vulnerabilityId: string;
  severityId: number;
  // of the vulnerability definition
  title: string | null | undefined;
  // known exploited (KEV / EUVD)
  isKnownExploited: boolean;
  // the first moment the pair was added to any image in the range (ISO)
  firstAddedAt: string | undefined;
  rows: PairBoxRow[];
  // the rows by day, the most recent first
  days: DayGroup<PairBoxRow>[];
}

export interface PairBoxRow {
  // digest and day
  key: string;
  day: string;
  digest: string;
  // repository:tag
  name: string;
}

// an image of the normalized rows, with what the boxes need of it
export interface DriftImageRef {
  dto: HomeHistoryDriftNormalizedImageDto;
  // repository:tag
  name: string;
}

export interface PairRef {
  dto: HomePivotPairDto;
  key: string;
}

// a row of the pivot: a pair added to an image in a history entry (the occurrences of the pair in the entry)
export interface DriftItem {
  image: DriftImageRef;
  pair: PairRef;
  // UTC day of the entry, "yyyy-MM-dd"
  day: string;
  // ISO
  addedAt: string;
  count: number;
  // of the entry
  namespaceNames: string[];
}

export interface PairStat {
  // the first moment it was added to any image (ISO)
  firstAddedAt: string;
  // of the entries it was added in
  namespaces: Set<string>;
}

// the rows of the server, with the indexes replaced by what they point to
export function toDriftItems(dto: HomeHistoryDriftNormalizedDto): DriftItem[] {
  const images: DriftImageRef[] = dto.images.map((image) => ({
    dto: image,
    name: `${image.repository}:${image.tag}`,
  }));
  const pairs: PairRef[] = dto.pairs.map((p) => ({ dto: p, key: pairKey(p.vulnerabilityId, p.severityId) }));

  return dto.entries.flatMap((entry) => {
    const day = entry.addedAt.substring(0, 10);
    const namespaceNames = entry.namespaceIndexes.map((i) => dto.namespaceNames[i]);

    return entry.pairs.map((p) => ({
      image: images[entry.imageIndex],
      pair: pairs[p.pairIndex],
      day,
      addedAt: entry.addedAt,
      count: p.count,
      namespaceNames,
    }));
  });
}

// per pair, over all the rows of the range (not of the selected day): the first moment it was added to any image, and
// the namespaces of the entries it was added in
export function toPairStats(items: DriftItem[]): Map<string, PairStat> {
  const stats = new Map<string, PairStat>();
  for (const { pair, addedAt, namespaceNames } of items) {
    const stat = stats.get(pair.key) ?? { firstAddedAt: addedAt, namespaces: new Set<string>() };
    if (addedAt < stat.firstAddedAt) stat.firstAddedAt = addedAt;
    namespaceNames.forEach((x) => stat.namespaces.add(x));
    stats.set(pair.key, stat);
  }

  return stats;
}

// the pivot: the same rows, once per image and once per pair
export function toDriftBoxes(
  items: DriftItem[],
  stats: Map<string, PairStat>,
): { imageBoxes: ImageBox[]; pairBoxes: PairBox[] } {
  const images = new Map<string, ImageBox>();
  // the namespaces of an image: the union of the ones of its history entries
  const imageNamespaces = new Map<string, Set<string>>();
  const pairs = new Map<string, PairBox>();
  // the rows of the boxes by (digest, day, pair): the items are per history entry (digest + cves hash)
  const imageRows = new Map<string, ImageBoxRow>();
  const pairRows = new Set<string>();

  for (const { image, pair, day, count, namespaceNames } of items) {
    const digest = image.dto.digest;

    let imageBox = images.get(digest);
    if (!imageBox) {
      imageBox = {
        digest,
        name: image.name,
        repository: image.dto.repository,
        tag: image.dto.tag,
        registry: image.dto.registry,
        namespaces: 0,
        namespaceNames: [],
        rows: [],
        days: [],
      };
      images.set(digest, imageBox);
      imageNamespaces.set(digest, new Set());
    }
    namespaceNames.forEach((x) => imageNamespaces.get(digest)!.add(x));
    // the entries of a digest that added the same pair on the same day are one row, with their counts summed
    const imageRowKey = `${digest}|${day}|${pair.key}`;
    const imageRow = imageRows.get(imageRowKey);
    if (imageRow) {
      imageRow.count += count;
    } else {
      const row: ImageBoxRow = {
        key: `${day}|${pair.key}`,
        pairKey: pair.key,
        day,
        vulnerabilityId: pair.dto.vulnerabilityId,
        severityId: pair.dto.severityId,
        isKnownExploited: pair.dto.isKnownExploited,
        count,
      };
      imageRows.set(imageRowKey, row);
      imageBox.rows.push(row);
    }

    let pairBox = pairs.get(pair.key);
    if (!pairBox) {
      const stat = stats.get(pair.key);
      const names = [...(stat?.namespaces ?? [])].sort();
      pairBox = {
        key: pair.key,
        vulnerabilityId: pair.dto.vulnerabilityId,
        severityId: pair.dto.severityId,
        title: pair.dto.title,
        isKnownExploited: pair.dto.isKnownExploited,
        firstAddedAt: stat?.firstAddedAt,
        namespaces: names.length,
        namespaceNames: names,
        rows: [],
        days: [],
      };
      pairs.set(pair.key, pairBox);
    }
    // one row per digest and day
    const pairRowKey = `${pair.key}|${digest}|${day}`;
    if (!pairRows.has(pairRowKey)) {
      pairRows.add(pairRowKey);
      pairBox.rows.push({ key: `${digest}|${day}`, day, digest, name: image.name });
    }
  }

  const imageBoxes = [...images.values()];
  for (const box of imageBoxes) {
    box.namespaceNames = [...(imageNamespaces.get(box.digest) ?? [])].sort();
    box.namespaces = box.namespaceNames.length;
    // the most recent day first, then by severity (the worst first) and id
    box.rows.sort(
      (a, b) =>
        b.day.localeCompare(a.day) || a.severityId - b.severityId || a.vulnerabilityId.localeCompare(b.vulnerabilityId),
    );
    box.days = groupByDay(box.rows);
  }
  // the images with the most pairs first
  imageBoxes.sort((a, b) => b.rows.length - a.rows.length || a.name.localeCompare(b.name));

  const pairBoxes = [...pairs.values()];
  for (const box of pairBoxes) {
    box.rows.sort((a, b) => b.day.localeCompare(a.day) || a.name.localeCompare(b.name));
    box.days = groupByDay(box.rows);
  }
  // the pairs with the most rows first, then the worst severity
  pairBoxes.sort(
    (a, b) =>
      b.rows.length - a.rows.length ||
      a.severityId - b.severityId ||
      a.vulnerabilityId.localeCompare(b.vulnerabilityId),
  );

  return { imageBoxes, pairBoxes };
}
