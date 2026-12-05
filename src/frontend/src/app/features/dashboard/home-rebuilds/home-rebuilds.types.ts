import { TagBuildDto } from '@api/models/tag-build-dto';

// one lane (tag) of the Rebuilds widget, from HomeTagDriftLaneDto, with what is computed of it
export interface RebuildLaneView {
  // registry/repository:tag: the selection identity
  key: string;
  // repository:tag (the registry is in the title)
  label: string;
  registry: string;
  isFloating: boolean;
  upstreamAhead: boolean;
  upstreamDigest: string | null;
  mixedRunning: boolean;
  // one of its builds runs as far as the reports know, but they are older than a later build (the next scan tells)
  awaitingRescan: boolean;
  // the rebuilds in the range, the ones the registry saw first
  rebuilds: number;
  foundByRegistry: number;
  lastRebuildAt: string | null;
  // the UTC days ("yyyy-MM-dd") of its rebuilds in the range (the day filter)
  days: string[];
  // oldest first
  builds: TagBuildDto[];
  // a running digest, to open its pages
  runningDigest: string | null;
  workloads: number;
  namespaces: number;
  namespaceNames: string[];
}

