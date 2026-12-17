import { InjectionToken } from '@angular/core';

// the credit line under a Public record, per source. The regular app has none: it shows the record as fetched, with a
// link to its source; the demo build (src/demo/app.variant-providers.demo.ts) serves recorded copies, so it credits
// the sources and their terms
export interface PublicRecordAttribution {
  readonly text: string;
  // the source's terms or licences
  readonly linkText: string;
  readonly linkUrl: string;
}

export interface PublicRecordAttributions {
  // the CVE details (CVE.org)
  readonly cve: PublicRecordAttribution | null;
  // the advisory details (OSV.dev)
  readonly advisory: PublicRecordAttribution | null;
}

export const PUBLIC_RECORD_ATTRIBUTIONS = new InjectionToken<PublicRecordAttributions>('PUBLIC_RECORD_ATTRIBUTIONS', {
  providedIn: 'root',
  factory: () => ({ cve: null, advisory: null }),
});
