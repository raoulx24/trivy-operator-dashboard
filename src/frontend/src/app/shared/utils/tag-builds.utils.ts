import { TagBuildDto } from '@api/models/tag-build-dto';
import {
  SpanTimelineLegendItem,
  SpanTimelineMarker,
  SpanTimelineSegment,
} from '@shared/ui/span-timeline/span-timeline.types';

// the builds of a tag (TagBuildDto, oldest first) drawn on a span timeline (ages in days back from now), and their texts;
// shared by the Rebuilds widget and the history of the image updates page

export const DAY_MS = 86_400_000;

interface BuildSpan {
  start: number;
  end: number;
  color: string;
}

// days from the moment to now (0 for none)
export const ageInDays = (iso: string | null | undefined, nowMs: number): number =>
  iso ? Math.max(0, (nowMs - Date.parse(iso)) / DAY_MS) : 0;

export const shortDigest = (digest: string): string => digest.replace(/^sha256:/, '').substring(0, 12);

// how long after the registry the cluster first showed the build (hours); null unless the registry saw it first and both
// moments are known
export const registryLeadHours = (build: TagBuildDto): number | null =>
  build.foundBy === 'Registry' && build.registryFirstSeenAt && build.clusterFirstSeenAt
    ? Math.max(0, (Date.parse(build.clusterFirstSeenAt) - Date.parse(build.registryFirstSeenAt)) / 3_600_000)
    : null;

export const hoursText = (hours: number | null): string => {
  if (hours === null) {
    return '';
  }
  if (hours < 1) {
    return '< 1h';
  }
  return hours < 48 ? `${Math.round(hours)}h` : `${Math.round(hours / 24)}d`;
};

// the pieces of one row: what the tag pointed to, each build from when it was first found to when the next one was (the
// newest to today); light and dark blue in turn, orange for a build that never ran here. An older build that a report
// after the rebuild still showed (it runs on, or ran on for a while) goes on past it, until that report (to today when it
// runs), and there the bar is split in stripes; not when the next build holds its digests (an index rebuilt for another
// platform), and not when it awaits a rescan (its reports are older than the rebuild)
export const tagBuildSegments = (builds: TagBuildDto[], nowMs: number): SpanTimelineSegment[] => {
  let blue = 0;
  const spans = builds.map((b, i): BuildSpan => {
    const next = builds[i + 1];
    const nextAt = next ? ageInDays(next.firstSeenAt, nowMs) : 0;
    const handedOver = !!next && b.clusterDigests.every((d) => next.clusterDigests.includes(d));
    const ranUntil = handedOver
      ? nextAt
      : b.isRunning && !b.awaitingRescan
        ? 0
        : b.clusterLastSeenAt
          ? ageInDays(b.clusterLastSeenAt, nowMs)
          : nextAt;
    return {
      start: ageInDays(b.firstSeenAt, nowMs),
      // ages: the smaller one is the later moment
      end: Math.min(nextAt, ranUntil),
      color: !b.clusterFirstSeenAt
        ? 'var(--tod-rebuild-registry)'
        : blue++ % 2 === 0
          ? 'var(--tod-rebuild-segment)'
          : 'var(--tod-rebuild-segment-alt)',
    };
  });
  return stackedSegments(spans);
};

// the markers of one row: a tick at each rebuild the registry found first (any rebuild already shows as a change of the
// color of the bar)
export const tagBuildMarkers = (builds: TagBuildDto[], nowMs: number): SpanTimelineMarker[] =>
  builds
    .filter((b) => b.isDrift && b.foundBy === 'Registry')
    .map((b) => ({
      at: ageInDays(b.firstSeenAt, nowMs),
      kind: 'tick' as const,
      label: `Rebuilt: ${shortDigest(b.digest)}, the registry saw it first${b.clusterFirstSeenAt ? '' : ' (not in the cluster)'}`,
    }));

// an age on the axis of the runway and in its popovers: whole days (the ages of the builds have fractions)
export const tagBuildAgeText = (days: number): string => (days < 1 ? '< 1d' : `${Math.floor(days)}d`);

// the builds listed in the popover of a row
const MAX_TIP_BUILDS = 6;

// one line per build for the popover of a row, newest first: the day it was first found, its digest, what is special
export const tagBuildTipLines = (builds: TagBuildDto[]): string[] => {
  const lines = builds
    .slice(-MAX_TIP_BUILDS)
    .reverse()
    .map((b) =>
      [
        b.firstSeenAt.substring(0, 10),
        shortDigest(b.digest),
        ...(b.isRunning ? ['running'] : []),
        ...(!b.clusterFirstSeenAt ? ['not run here'] : b.foundBy === 'Registry' ? ['registry first'] : []),
      ].join(' · '),
    );
  const older = builds.length - lines.length;
  return older > 0 ? [...lines, `and ${older} older`] : lines;
};

export const TAG_BUILDS_LEGEND: SpanTimelineLegendItem[] = [
  {
    kind: 'bar',
    label: 'build',
    color: 'var(--tod-rebuild-segment)',
    description:
      'The build the tag pointed to, from when it was first found to the next rebuild (the newest to today). A change of color is a rebuild.',
  },
  {
    kind: 'bar',
    label: 'next build',
    color: 'var(--tod-rebuild-segment-alt)',
    description:
      'The build after it, in the other blue: the color changes at each rebuild. Where an older build still ran after the rebuild (a later report showed it), the bar is split in stripes, one per build.',
  },
  {
    kind: 'bar',
    label: 'not run here',
    color: 'var(--tod-rebuild-registry)',
    description: 'A build only the registry saw: it never ran here.',
  },
  {
    kind: 'tick',
    label: 'registry first',
    description: 'A rebuild the registry saw before any report showed it.',
  },
];

// where only one build was there it takes the whole height; where several overlap the bar is split in as many stripes,
// one per build, in the order of the builds (the oldest on top); adjacent pieces of the same build in the same stripe are
// joined
const stackedSegments = (spans: BuildSpan[]): SpanTimelineSegment[] => {
  // the moments where the set of builds changes, oldest first (ages: larger is older)
  const cuts = [...new Set(spans.flatMap((s) => [s.start, s.end]))].sort((a, b) => b - a);
  const pieces: (SpanTimelineSegment & { owner: number })[] = [];

  for (let c = 0; c < cuts.length - 1; c++) {
    const [from, to] = [cuts[c], cuts[c + 1]];
    const middle = (from + to) / 2;
    const covering = spans.map((s, i) => ({ s, i })).filter((x) => x.s.start >= middle && x.s.end <= middle);

    covering.forEach(({ s, i }, band) => {
      const bands = covering.length;
      const last = [...pieces].reverse().find((p) => p.owner === i);
      if (last && last.end === from && last.band === band && last.bands === bands) {
        last.end = to;
      } else {
        pieces.push({ owner: i, start: from, end: to, color: s.color, band, bands });
      }
    });
  }

  return pieces.map(({ owner: _owner, ...piece }) => piece);
};
