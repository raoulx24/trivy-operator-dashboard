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

// a row of the Where it runs table (flat, for the severityMultiTags render type of the trivy table)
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
  isOpenDisabled: boolean;
}

// one severity of a history delta (the zero ones are left out)
export interface ImageOverviewDelta {
  severityId: number;
  label: string;
  delta: number;
}

// the pages the overview opens (the open-trivy-rep pages)
export type ImageOverviewPage =
  | 'vulnerability-reports'
  | 'exposed-secret-reports'
  | 'sbom-reports'
  | 'vulnerability-reports-history'
  | 'image-updates';
