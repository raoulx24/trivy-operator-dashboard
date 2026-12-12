import { InjectionToken } from '@angular/core';

// whether this build may start, cancel or delete scans on demand. The regular app always may (the server still checks
// everything); the demo build (src/demo/app.variant-providers.demo.ts) may not, and shows those actions greyed out
export interface ScanOnDemandWritePolicy {
  // false: the scan, re-scan, cancel and delete actions show greyed out
  readonly isAllowed: boolean;
  // the tooltip of the greyed-out actions
  readonly reason?: string;
  // the image shown in the (then read-only) image field of the scan on demand page
  readonly image?: string;
}

export const SCAN_ON_DEMAND_WRITE_POLICY = new InjectionToken<ScanOnDemandWritePolicy>('SCAN_ON_DEMAND_WRITE_POLICY', {
  providedIn: 'root',
  factory: () => ({ isAllowed: true }),
});
