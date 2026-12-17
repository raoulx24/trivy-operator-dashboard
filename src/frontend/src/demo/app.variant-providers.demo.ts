import { HttpInterceptorFn } from '@angular/common/http';
import { EnvironmentProviders, Provider } from '@angular/core';
import { RouterFeatures, withHashLocation } from '@angular/router';

import { PUBLIC_RECORD_ATTRIBUTIONS } from '@core/services/public-record-attribution';
import { SCAN_ON_DEMAND_WRITE_POLICY } from '@core/services/scan-on-demand-write-policy';

import { demoBackendInterceptor } from './http/demo-backend.interceptor';
import { provideDemoBackend } from './provide-demo-backend';

// the demo build's replacement for src/app/app.variant-providers.ts (angular.json, configuration "demo")

export const variantProviders: (Provider | EnvironmentProviders)[] = [
  provideDemoBackend(),
  // the recorded scans can be looked at; nothing is scanned, cancelled or deleted (the routes refuse it too)
  {
    provide: SCAN_ON_DEMAND_WRITE_POLICY,
    useValue: {
      isAllowed: false,
      reason: 'Scanning images is not available in the demo',
      image: 'docker.io/valkey/valkey:latest',
    },
  },
  // the public records are recorded copies (build/demo/record.mjs): their sources are credited under them
  {
    provide: PUBLIC_RECORD_ATTRIBUTIONS,
    useValue: {
      cve: {
        text:
          'A copy of the CVE® Record from CVE.org, recorded for this demo. CVE® is a registered trademark of ' +
          'The MITRE Corporation.',
        linkText: 'CVE Terms of Use',
        linkUrl: 'https://www.cve.org/Legal/TermsOfUse',
      },
      advisory: {
        text:
          'A copy of the record from OSV.dev, recorded for this demo. Each record is under the licence of its source ' +
          '(e.g. CC BY 4.0 for GitHub, Go and PyPI, CC BY-SA 4.0 for Ubuntu, CC0 for RustSec).',
        linkText: 'OSV.dev data sources and licences',
        linkUrl: 'https://google.github.io/osv.dev/data/',
      },
    },
  },
];

// last, so the app's own interceptors run first, as they would against a real backend
export const variantInterceptors: HttpInterceptorFn[] = [demoBackendInterceptor];

// '#/...' urls: a plain static host (CDN) only ever serves index.html, so deep links and new tabs work
export const variantRouterFeatures: RouterFeatures[] = [withHashLocation()];
