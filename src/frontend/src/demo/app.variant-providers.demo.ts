import { HttpInterceptorFn } from '@angular/common/http';
import { EnvironmentProviders, Provider } from '@angular/core';
import { RouterFeatures, withHashLocation } from '@angular/router';

import { demoBackendInterceptor } from './http/demo-backend.interceptor';
import { provideDemoBackend } from './provide-demo-backend';

// the demo build's replacement for src/app/app.variant-providers.ts (angular.json, configuration "demo")

export const variantProviders: (Provider | EnvironmentProviders)[] = [provideDemoBackend()];

// last, so the app's own interceptors run first, as they would against a real backend
export const variantInterceptors: HttpInterceptorFn[] = [demoBackendInterceptor];

// '#/...' urls: a plain static host (CDN) only ever serves index.html, so deep links and new tabs work
export const variantRouterFeatures: RouterFeatures[] = [withHashLocation()];
