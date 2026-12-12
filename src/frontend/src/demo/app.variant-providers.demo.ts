import { HttpInterceptorFn } from '@angular/common/http';
import { EnvironmentProviders, Provider } from '@angular/core';
import { RouterFeatures, withHashLocation } from '@angular/router';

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
];

// last, so the app's own interceptors run first, as they would against a real backend
export const variantInterceptors: HttpInterceptorFn[] = [demoBackendInterceptor];

// '#/...' urls: a plain static host (CDN) only ever serves index.html, so deep links and new tabs work
export const variantRouterFeatures: RouterFeatures[] = [withHashLocation()];
