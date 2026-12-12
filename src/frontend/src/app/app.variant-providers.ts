import { HttpInterceptorFn } from '@angular/common/http';
import { EnvironmentProviders, Provider } from '@angular/core';
import { RouterFeatures } from '@angular/router';

// what a build variant adds to the app; this is the regular app, so nothing. The demo build replaces this file
// (angular.json, configuration "demo") with src/demo/app.variant-providers.demo.ts, so no demo code reaches this bundle.

export const variantProviders: (Provider | EnvironmentProviders)[] = [];

// appended after the app's own interceptors, so they still run first
export const variantInterceptors: HttpInterceptorFn[] = [];

export const variantRouterFeatures: RouterFeatures[] = [];
