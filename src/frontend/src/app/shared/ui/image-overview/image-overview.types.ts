import { MiniBarChartDataDto } from '@shared/ui/mini-bar-chart/mini-bar-chart.types';

// a tag of the image box
export interface ImageOverviewTag {
  // "EOL · expired 2026-06-30 (5 months ago)", "KEV/EUVD · 3", "Update", "Running ≥ 94 days"
  label: string;
  // any css color (the end of life states, the severities, ...)
  color: string;
  // Trivy and the end of life data disagree: the tag gets a warning mark, the user judges
  isDisagreement: boolean;
  // the popover of the tag
  tip?: string;
  // absent: the tag opens nothing (a label); present: an outlined pill that opens it (in a new tab)
  open?: () => void;
}

// a row of the Referring workloads table (flat, for the severityMultiTags render type of the trivy table)
export interface ImageOverviewWorkloadRow {
  namespaceName: string;
  kind: string;
  name: string;
  // null: the workload has no config audit report
  critical: number | null;
  high: number | null;
  medium: number | null;
  low: number | null;
  configAuditUid: string | null;
  // the reports that do not refer to the workload: their buttons are disabled
  isVulnerabilityReportDisabled: boolean;
  isExposedSecretReportDisabled: boolean;
  isSbomReportDisabled: boolean;
  isConfigAuditDisabled: boolean;
}

// the pages the overview opens (the open-trivy-rep pages)
export type ImageOverviewPage =
  | 'vulnerability-reports'
  | 'exposed-secret-reports'
  | 'sbom-reports'
  | 'vulnerability-reports-history'
  | 'image-updates';

// findings added and dropped, indexed by severity id (counts of Trivy findings)
export interface ImageOverviewDrift {
  added: number[];
  dropped: number[];
}

// the vulnerability history, inferred from its snapshots (a drift is a snapshot that added or dropped findings)
export interface ImageOverviewHistory {
  entries: number;
  // the first seen moment of the first snapshot
  firstSeenAt: string;
  // null: no snapshot changed anything
  lastDrift: { moment: string; drift: ImageOverviewDrift } | null;
  drifts: number;
  // what all the drifts added and dropped together
  allDrifts: ImageOverviewDrift;
  // the snapshots, for the mini bar chart
  chart: MiniBarChartDataDto[];
}
