import { OnDemandScanDto } from '@api/models/on-demand-scan-dto';
import { TagListItem, TrivyTableColumn } from '@shared/ui/trivy-table/trivy-table.types';
import { SemaphoreStatusUtils } from '@shared/utils/semaphore-status.utils';

// the report types, as the backend names them (ScanReportType), and how the page shows them
export const SCAN_REPORT_TYPE_LABELS: Record<string, string> = {
  VulnerabilityReport: 'Vulnerabilities',
  ExposedSecretReport: 'Exposed secrets',
  SbomReport: 'SBOM',
};

const SCAN_REPORT_TYPE_SHORT: Record<string, string> = {
  VulnerabilityReport: 'VR',
  ExposedSecretReport: 'ES',
  SbomReport: 'SBOM',
};

export const FINAL_SCAN_STATES: ReadonlySet<string> = new Set(['Completed', 'Failed', 'TimedOut', 'Cancelled']);

export const SCAN_POLL_INTERVAL_MS = 5000;

// the choices of the submit form (what to scan, what to collect) survive a reload; nothing else of the page does
export const SUBMIT_FORM_STORAGE_KEY = 'scanOnDemand.submitForm';

// a scan to submit: the image and the report types to collect
export interface ScanSubmitRequest {
  image: string;
  types: string[];
}

// a scan as a row of the scans table: the dto plus the derived columns and the fields of the action buttons
export interface OnDemandScanRow extends OnDemandScanDto {
  // the previous scan of the same image reference resolved another digest (see previousDigests)
  previousDigest?: string;
  // the tags before the message ('digest changed')
  messageTags: TagListItem[];
  // "image|digest" for the image column (the digest line is empty until the scan resolved one)
  imageAndDigest: string;
  duration: string;
  reports: TagListItem[];
  inspect: string;
  rescan: string;
  cancel: string;
  delete: string;
  // the disabled state of the action buttons, by the state of the scan
  isInspectDisabled: boolean;
  isRescanDisabled: boolean;
  isCancelDisabled: boolean;
  isDeleteDisabled: boolean;
}

export const INSPECT_FIELD = 'inspect';
export const RESCAN_FIELD = 'rescan';
export const CANCEL_FIELD = 'cancel';
export const DELETE_FIELD = 'delete';

export const isFinalScanState = (state: string | undefined): boolean => !!state && FINAL_SCAN_STATES.has(state);

export const reportTypeLabel = (type: string): string => SCAN_REPORT_TYPE_LABELS[type] ?? type;

// the color of the rail dot, the same as the state tag of the table
export const scanStateColor = (state: string): string =>
  SemaphoreStatusUtils.getCssColorByName(
    { Running: 'Neutral', Completed: 'Green', Failed: 'Red', TimedOut: 'Yellow' }[state] ?? 'Unknown',
  );

// e.g. docker.io/library/nginx:latest -> nginx:latest
export const shortImageName = (image: string): string => image.split('/').pop() ?? image;

// from the start of the scan (or its creation, while pending) to its end (or now, while not final)
export const scanDuration = (scan: OnDemandScanDto, now: number = Date.now()): string => {
  if (scan.state === 'Pending') {
    return '–';
  }

  const start = Date.parse(scan.startedAt ?? scan.createdAt);
  const end = scan.finishedAt ? Date.parse(scan.finishedAt) : now;
  const seconds = Math.max(0, Math.round((end - start) / 1000));

  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
};

// requested types; the ones requested but not produced (completed scans only) are marked with a '-'
export const scanReports = (scan: OnDemandScanDto): string =>
  scan.requestedReportTypes
    .map((x) =>
      scan.state === 'Completed' && !scan.producedReportTypes.includes(x)
        ? `-${SCAN_REPORT_TYPE_SHORT[x] ?? x}`
        : (SCAN_REPORT_TYPE_SHORT[x] ?? x),
    )
    .join(' ');

// a completed scan can miss requested reports: the backend completes it a grace period after the first report, whatever
// the others did (they were slow or failed; the backend does not record which)
export const missingReportTypes = (scan: OnDemandScanDto): string[] =>
  scan.state === 'Completed' ? scan.requestedReportTypes.filter((x) => !scan.producedReportTypes.includes(x)) : [];

// requested types as tags (a type that was not requested has none): primary when the scan produced it, secondary otherwise
// (not done yet, or not produced: the message of the row says which)
export const scanReportTags = (scan: OnDemandScanDto): TagListItem[] => {
  const missing = missingReportTypes(scan);

  return scan.requestedReportTypes.map((x) => ({
    label: SCAN_REPORT_TYPE_SHORT[x] ?? x,
    isPrimary: scan.state === 'Completed' && !missing.includes(x),
    tooltip: reportTypeLabel(x),
  }));
};

// e.g. sha256:1a2b3c4d5e6f... -> sha256:1a2b3c4
export const shortDigest = (digest: string): string => {
  const [algorithm, hex] = digest.includes(':') ? digest.split(':', 2) : ['', digest];
  return algorithm ? `${algorithm}:${hex.slice(0, 7)}` : hex.slice(0, 7);
};

// scan id -> the digest of the previous completed scan of the same image reference, only where it differs (a mutable tag
// that now points to another image); a reference by digest never changes; "previous" is among the scans still listed
export const previousDigests = (scans: OnDemandScanDto[]): Map<string, string> => {
  const result = new Map<string, string>();
  const lastDigestByImage = new Map<string, string>();

  const completed = scans
    .filter((x) => x.state === 'Completed' && !!x.imageDigest)
    .sort((a, b) => Date.parse(a.createdAt) - Date.parse(b.createdAt));

  for (const scan of completed) {
    const digest = scan.imageDigest as string;
    const previous = lastDigestByImage.get(scan.image);
    if (previous && previous !== digest) {
      result.set(scan.id, previous);
    }
    lastDigestByImage.set(scan.image, digest);
  }

  return result;
};

// the message of the row: the failure, or what a completed scan did not produce, and whether its digest changed
export const scanMessage = (scan: OnDemandScanDto, previousDigest?: string): string | null | undefined => {
  if (scan.failureMessage) {
    return scan.failureMessage;
  }

  const missing = missingReportTypes(scan);
  const messages = [
    // the tag says it ('digest changed'); the text says from what
    previousDigest ? `was ${shortDigest(previousDigest)}...` : undefined,
    missing.length > 0
      ? `${missing.map(reportTypeLabel).join(', ')} requested but not produced (not ready in time, or the report failed)`
      : undefined,
  ].filter((x): x is string => !!x);

  return messages.length > 0 ? messages.join('; ') : undefined;
};

// canChange: false greys out re-scan, cancel and delete (SCAN_ON_DEMAND_WRITE_POLICY)
export const toScanRow = (scan: OnDemandScanDto, previousDigest?: string, canChange = true): OnDemandScanRow => {
  const isFinal = isFinalScanState(scan.state);
  return {
    ...scan,
    imageAndDigest: `${scan.image}|${scan.imageDigest ?? ''}`,
    previousDigest,
    duration: scanDuration(scan),
    reports: scanReportTags(scan),
    failureMessage: scanMessage(scan, previousDigest),
    messageTags: previousDigest
      ? [
          {
            label: 'digest changed',
            isPrimary: false,
            severity: 'warn',
            tooltip: `The previous scan of this image resolved ${previousDigest}`,
          },
        ]
      : [],
    inspect: '',
    rescan: '',
    cancel: '',
    delete: '',
    isInspectDisabled: scan.state !== 'Completed' || !scan.imageDigest,
    isRescanDisabled: !canChange || !isFinal,
    isCancelDisabled: !canChange || isFinal,
    isDeleteDisabled: !canChange || !isFinal,
  };
};

export const onDemandScanColumns: readonly TrivyTableColumn[] = [
  {
    field: INSPECT_FIELD,
    header: 'Inspect',
    isFilterable: false,
    isSortable: false,
    actionIcon: 'pi pi-arrow-up-right-and-arrow-down-left-from-center',
    isActionRounded: true,
    actionDisabledField: 'isInspectDisabled',
    style: 'width: 5.5rem; max-width: 5.5rem; text-align: center;',
    renderType: 'action',
  },
  {
    field: 'imageAndDigest',
    header: 'Image',
    isFilterable: true,
    isSortable: true,
    style: 'white-space: nowrap; text-overflow: ellipsis; overflow: hidden; min-width: 16rem;',
    renderType: 'imageFullAndDigest',
  },
  {
    field: 'state',
    header: 'State',
    isFilterable: true,
    isSortable: true,
    tagSet: 'scanState',
    style: 'width: 8rem; max-width: 8rem;',
    renderType: 'tag',
  },
  {
    field: 'createdAt',
    header: 'Created',
    isFilterable: false,
    isSortable: true,
    style: 'width: 140px; max-width: 140px;',
    renderType: 'dateTime',
  },
  {
    field: 'duration',
    header: 'Took',
    isFilterable: false,
    isSortable: false,
    style: 'width: 5rem; max-width: 5rem;',
    renderType: 'standard',
  },
  {
    field: 'reports',
    header: 'Reports',
    isFilterable: false,
    isSortable: false,
    style: 'width: 12rem; max-width: 12rem;',
    renderType: 'tagList',
  },
  {
    field: 'failureMessage',
    header: 'Message',
    isFilterable: true,
    isSortable: false,
    style: 'white-space: nowrap; text-overflow: ellipsis; overflow: hidden; min-width: 12rem;',
    renderType: 'tagsAndText',
    extraFields: ['messageTags'],
  },
  {
    field: RESCAN_FIELD,
    header: 'Re-scan',
    isFilterable: false,
    isSortable: false,
    actionIcon: 'pi pi-refresh',
    isActionRounded: true,
    actionDisabledField: 'isRescanDisabled',
    style: 'width: 5.5rem; max-width: 5.5rem; text-align: center;',
    renderType: 'action',
  },
  {
    // a pending or running scan (the backend refuses a finished one)
    field: CANCEL_FIELD,
    header: 'Cancel',
    isFilterable: false,
    isSortable: false,
    actionIcon: 'pi pi-times',
    isActionRounded: true,
    actionDisabledField: 'isCancelDisabled',
    style: 'width: 5.5rem; max-width: 5.5rem; text-align: center;',
    renderType: 'action',
  },
  {
    // the scan record and its result; a finished scan (the backend refuses a pending or running one)
    field: DELETE_FIELD,
    header: 'Delete',
    isFilterable: false,
    isSortable: false,
    actionIcon: 'pi pi-trash',
    isActionRounded: true,
    actionDisabledField: 'isDeleteDisabled',
    style: 'width: 5.5rem; max-width: 5.5rem; text-align: center;',
    renderType: 'action',
  },
];
